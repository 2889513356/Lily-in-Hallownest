using System;using System.Collections.Generic;using LilyMod;
class KnightHitboxTests {
 static int checks;static void Check(bool v,string m){checks++;if(!v)throw new Exception(m);}
 static BladeVec P(float x,float y)=>new BladeVec(x,y);
 static KnightHitboxGeometry.BladeSample S(float x0,float y0,float x1,float y1,float w=.3f){
  return new KnightHitboxGeometry.BladeSample{Base=P(x0,y0),Tip=P(x1,y1),HalfWidth=w};}
 static bool Convex(BladeVec[] p){
  if(p.Length<3)return false;
  float sign=0;
  for(int i=0;i<p.Length;i++){
   float c=p[i].Sub(p[(i+1)%p.Length]).Cross(p[(i+2)%p.Length].Sub(p[(i+1)%p.Length]));
   if(Math.Abs(c)<1e-5f)continue;
   if(sign==0)sign=Math.Sign(c);else if(Math.Sign(c)!=sign)return false;
  }
  return true;
 }
 static void Main(){
  Check(!KnightHitboxGeometry.Valid(P(1,1),P(1,1)),"zero blade rejected");
  Check(!KnightHitboxGeometry.Valid(P(0,0),P(.01f,0)),"degenerate blade rejected");
  Check(KnightHitboxGeometry.Valid(P(0,0),P(2,0)),"normal blade accepted");
  Check(KnightHitboxGeometry.Hull(null).Length==0,"null hull empty");
  Check(KnightHitboxGeometry.Hull(new[]{P(0,0),P(1,0)}).Length==2,"short hull passthrough");
  Check(KnightHitboxGeometry.Sweep(null).Length==0,"null sweep empty");
  Check(KnightHitboxGeometry.Area(null)==0,"null area zero");

  var square=new[]{P(0,0),P(2,0),P(2,2),P(0,2)};
  Check(Math.Abs(KnightHitboxGeometry.Area(square)-4f)<1e-5f,"square area");
  Check(KnightHitboxGeometry.Contains(square,P(1,1)),"square contains centre");
  Check(!KnightHitboxGeometry.Contains(square,P(3,1)),"square rejects outside");

  var cloud=new List<BladeVec>{P(0,0),P(4,0),P(4,4),P(0,4),P(1,1),P(2,2),P(3,1),P(2,3),P(1,1)};
  var hull=KnightHitboxGeometry.Hull(cloud);
  Check(hull.Length==4,"hull keeps only outer corners, got "+hull.Length);
  Check(Convex(hull),"hull is convex");
  Check(Math.Abs(KnightHitboxGeometry.Area(hull)-16f)<1e-4f,"hull area matches bounding square");
  foreach(var p in cloud)Check(KnightHitboxGeometry.Contains(hull,p),"hull contains every input point");
  Check(KnightHitboxGeometry.Hull(new[]{P(float.NaN,1),P(0,0),P(1,0),P(0,1)}).Length==3,"NaN filtered");

  var one=new List<KnightHitboxGeometry.BladeSample>{S(0,0,3,0,.25f)};
  var h1=KnightHitboxGeometry.Sweep(one);
  Check(h1.Length==4,"single blade segment produces a quad, got "+h1.Length);
  Check(Convex(h1),"single segment hull convex");
  Check(Math.Abs(KnightHitboxGeometry.Area(h1)-3f*.5f)<1e-4f,"single segment area = length * 2 * halfWidth");
  Check(KnightHitboxGeometry.Contains(h1,P(1.5f,0)),"blade centre covered");
  Check(!KnightHitboxGeometry.Contains(h1,P(1.5f,1)),"space outside band excluded");

  var sweep=new List<KnightHitboxGeometry.BladeSample>();
  float area=0;var random=new Random(716);
  for(int i=0;i<40;i++){
   float x=(float)(random.NextDouble()*4-2),y=(float)(random.NextDouble()*4-2);
   sweep.Add(S(x,y,x+1.5f,y+.5f,.3f));
   var h=KnightHitboxGeometry.Sweep(sweep);
   Check(h.Length>=3,"sweep hull valid at frame "+i);
   Check(Convex(h),"sweep hull convex at frame "+i);
   float a=KnightHitboxGeometry.Area(h);
   Check(a>=area-1e-4f,"swept area never shrinks at frame "+i);
   area=a;
   foreach(var s in sweep)Check(KnightHitboxGeometry.Contains(h,s.Base)&&KnightHitboxGeometry.Contains(h,s.Tip),"every sampled blade stays inside at frame "+i);
  }
  Check(KnightHitboxGeometry.Area(KnightHitboxGeometry.Sweep(sweep))>KnightHitboxGeometry.Area(h1),"multi-frame sweep wider than one blade");

  var tiny=new List<KnightHitboxGeometry.BladeSample>{S(0,0,2,0,0f)};
  var ht=KnightHitboxGeometry.Sweep(tiny);
  Check(Math.Abs(KnightHitboxGeometry.Area(ht)-2f*.24f)<1e-4f,"minimum half width enforced");

  var mixed=new List<KnightHitboxGeometry.BladeSample>{S(0,0,0,0,.3f),S(1,1,3,1,.3f)};
  var hm=KnightHitboxGeometry.Sweep(mixed);
  Check(hm.Length==4&&Convex(hm),"invalid sample skipped");

  var many=new List<KnightHitboxGeometry.BladeSample>();
  for(int i=0;i<200;i++)many.Add(S(i,0,i+1,0,.3f));
  var last=KnightHitboxGeometry.Sweep(many);
  float minX=float.MaxValue;foreach(var p in last)minX=Math.Min(minX,p.X);
  Check(minX>=200-KnightHitboxGeometry.MaximumSamples-1.01f,"sweep keeps only the recent window, minX="+minX);
  Check(KnightHitboxGeometry.Contains(last,P(199.5f,0)),"recent blade covered");
  Check(!KnightHitboxGeometry.Contains(last,P(1.5f,0)),"expired blade excluded");

  Console.WriteLine("KNIGHT HITBOX PASS: "+checks+" checks; pure blade-sweep geometry, no live Unity collider.");
 }
}
