using System.Collections.Generic;
using UnityEngine;

namespace LilyMod {
 // GroundB source particles intentionally extend below the floor. Recover that
 // coverage from host terrain, which does not always write usable sprite depth.
 // Clip render geometry only: particle positions, lifetime and UVs stay intact.
 internal sealed class NewSpiritGroundFxMask {
  struct Span {internal float left,right,slope,intercept;internal Collider2D collider;}
  struct Vertex {internal Vector3 p;internal Color color;internal Vector2 uv,next,clock;internal Vector4 parameters,basis;}
  readonly List<Span> spans=new List<Span>();
  readonly RaycastHit2D[] hits=new RaycastHit2D[16];
  readonly Vertex[] poly=new Vertex[8],scratch=new Vertex[8];
  readonly List<Vector3> points=new List<Vector3>();
  readonly List<Color> colors=new List<Color>();
  readonly List<Vector2> uv=new List<Vector2>(),next=new List<Vector2>(),clocks=new List<Vector2>();
  readonly List<Vector4> parameters=new List<Vector4>(),bases=new List<Vector4>();
  readonly List<int> indices=new List<int>();
  readonly Vector3 reference;readonly float unit;
  int frame=-1;float cachedLeft,cachedRight;
  internal bool Bypass;
  internal NewSpiritGroundFxMask(Vector3 foot,float sourceUnit){reference=foot;unit=sourceUnit;}
  void Sample(float left,float right){
   if(frame==Time.frameCount&&left>=cachedLeft&&right<=cachedRight)return;
   if(frame==Time.frameCount){left=Mathf.Min(left,cachedLeft);right=Mathf.Max(right,cachedRight);}
   frame=Time.frameCount;cachedLeft=left;cachedRight=right;spans.Clear();
   int count=Mathf.Clamp(Mathf.CeilToInt((right-left)/.25f),1,256);
   var filter=new ContactFilter2D();filter.SetLayerMask(1<<8);filter.useTriggers=false;
   float top=reference.y+20*unit,distance=340*unit;
   for(int i=0;i<count;i++){
    float a=Mathf.Lerp(left,right,i/(float)count),b=Mathf.Lerp(left,right,(i+1)/(float)count);
    SampleInterval(a,b,top,distance,filter,0);
   }
  }
  void SampleInterval(float left,float right,float top,float distance,ContactFilter2D filter,int depth){
   if(right-left<.00001f||depth>8)return;
   int n=Physics2D.Raycast(new Vector2((left+right)*.5f,top),Vector2.down,filter,hits,distance);
   int selected=-1;float nearest=float.PositiveInfinity;
   for(int k=0;k<n;k++)if(hits[k].collider!=null&&hits[k].normal.y>.35f&&hits[k].distance<nearest){selected=k;nearest=hits[k].distance;}
   if(selected<0)return;var h=hits[selected];
   float slope=-h.normal.x/h.normal.y,intercept=h.point.y-slope*h.point.x;
   var bounds=h.collider.bounds;float a=Mathf.Max(left,bounds.min.x),b=Mathf.Min(right,bounds.max.x);if(b<=a)return;
   // A cell can cross two terrain chunks. Re-sample the portion outside the
   // midpoint collider instead of leaving a false opening at their seam.
   // A real ledge still has no hit in that portion and remains unclipped.
   if(a>left+.00001f)SampleInterval(left,a,top,distance,filter,depth+1);
   bool merged=false;
   if(spans.Count>0){var last=spans[spans.Count-1];
    if(last.collider==h.collider&&Mathf.Abs(last.right-a)<.0001f&&Mathf.Abs(last.slope-slope)<.0001f&&Mathf.Abs(last.intercept-intercept)<.001f){last.right=b;spans[spans.Count-1]=last;merged=true;}
   }
   if(!merged)spans.Add(new Span{left=a,right=b,slope=slope,intercept=intercept,collider=h.collider});
   if(b<right-.00001f)SampleInterval(b,right,top,distance,filter,depth+1);
  }
  static Vertex Lerp(Vertex a,Vertex b,float t){return new Vertex{p=Vector3.LerpUnclamped(a.p,b.p,t),color=Color.LerpUnclamped(a.color,b.color,t),uv=Vector2.LerpUnclamped(a.uv,b.uv,t),next=Vector2.LerpUnclamped(a.next,b.next,t),clock=Vector2.LerpUnclamped(a.clock,b.clock,t),parameters=Vector4.LerpUnclamped(a.parameters,b.parameters,t),basis=Vector4.LerpUnclamped(a.basis,b.basis,t)};}
  int Clip(int count,float x,float y,float constant){
   if(count==0)return 0;int size=0;var a=poly[count-1];float da=x*a.p.x+y*a.p.y+constant;
   for(int i=0;i<count;i++){var b=poly[i];float db=x*b.p.x+y*b.p.y+constant;
    if((da>=0)!=(db>=0))scratch[size++]=Lerp(a,b,da/(da-db));
    if(db>=0)scratch[size++]=b;a=b;da=db;
   }
   for(int i=0;i<size;i++)poly[i]=scratch[i];return size;
  }
  void Emit(Vertex a,Vertex b,Vertex c,float left,float right,Span? floor){
   poly[0]=a;poly[1]=b;poly[2]=c;int count=3;
   if(!float.IsNegativeInfinity(left))count=Clip(count,1,0,-left);
   if(!float.IsPositiveInfinity(right))count=Clip(count,-1,0,right);
   if(floor.HasValue){var f=floor.Value;count=Clip(count,-f.slope,1,-f.intercept);}
   if(count<3)return;int start=points.Count;
   for(int i=0;i<count;i++){var v=poly[i];points.Add(v.p);colors.Add(v.color);uv.Add(v.uv);next.Add(v.next);clocks.Add(v.clock);parameters.Add(v.parameters);bases.Add(v.basis);}
   for(int i=1;i<count-1;i++){indices.Add(start);indices.Add(start+i);indices.Add(start+i+1);}
  }
  internal void Apply(List<Vector3> p,List<Color> c,List<Vector2> u,List<Vector2> v,List<Vector4> d,List<Vector2> t,List<int> triangles,List<Vector4> basis){
   if(Bypass||p.Count==0||unit<=0)return;float left=p[0].x,right=left,bottom=p[0].y;
   foreach(var q in p){left=Mathf.Min(left,q.x);right=Mathf.Max(right,q.x);bottom=Mathf.Min(bottom,q.y);}
   if(right-left<.00001f)return;Sample(left,right);if(spans.Count==0)return;
   float highest=float.NegativeInfinity;foreach(var s in spans)highest=Mathf.Max(highest,s.slope*(s.slope>=0?s.right:s.left)+s.intercept);
   if(bottom>=highest)return;points.Clear();colors.Clear();uv.Clear();next.Clear();parameters.Clear();bases.Clear();clocks.Clear();indices.Clear();
   for(int i=0;i<triangles.Count;i+=3){
    int ia=triangles[i],ib=triangles[i+1],ic=triangles[i+2];
    var a=new Vertex{p=p[ia],color=c[ia],uv=u[ia],next=v[ia],parameters=d[ia],clock=t[ia],basis=basis.Count==p.Count?basis[ia]:Vector4.zero};
    var b=new Vertex{p=p[ib],color=c[ib],uv=u[ib],next=v[ib],parameters=d[ib],clock=t[ib],basis=basis.Count==p.Count?basis[ib]:Vector4.zero};
    var z=new Vertex{p=p[ic],color=c[ic],uv=u[ic],next=v[ic],parameters=d[ic],clock=t[ic],basis=basis.Count==p.Count?basis[ic]:Vector4.zero};
    float min=Mathf.Min(a.p.x,b.p.x,z.p.x),max=Mathf.Max(a.p.x,b.p.x,z.p.x),cursor=float.NegativeInfinity;
    foreach(var s in spans){if(s.right<=min||s.left>=max)continue;
     if(s.left>cursor)Emit(a,b,z,cursor,s.left,null);Emit(a,b,z,s.left,s.right,s);cursor=s.right;
    }
    Emit(a,b,z,cursor,float.PositiveInfinity,null);
   }
   p.Clear();p.AddRange(points);c.Clear();c.AddRange(colors);u.Clear();u.AddRange(uv);v.Clear();v.AddRange(next);d.Clear();d.AddRange(parameters);t.Clear();t.AddRange(clocks);triangles.Clear();triangles.AddRange(indices);basis.Clear();basis.AddRange(bases);
  }
 }
}
