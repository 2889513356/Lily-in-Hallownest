using System;
using System.Collections.Generic;
namespace LilyMod {
 // Host-independent geometry for the knight's damage area. The blade samples
 // are WORLD-SPACE endpoints of the rendered greatsword (KnightActor.SwordBase
 // / SwordTip), so the hitbox follows the actual EL blade instead of Hollow
 // Knight's nail fan. No Unity types here: offline harnesses can verify the
 // convex hull, sweep accumulation and fallback conditions directly.
 public struct BladeVec {
  public float X,Y;
  public BladeVec(float x,float y){X=x;Y=y;}
  public BladeVec Add(BladeVec o){return new BladeVec(X+o.X,Y+o.Y);}
  public BladeVec Sub(BladeVec o){return new BladeVec(X-o.X,Y-o.Y);}
  public BladeVec Mul(float s){return new BladeVec(X*s,Y*s);}
  public float Dot(BladeVec o){return X*o.X+Y*o.Y;}
  public float Cross(BladeVec o){return X*o.Y-Y*o.X;}
  public float SqrMagnitude{get{return X*X+Y*Y;}}
  public float Magnitude{get{return (float)Math.Sqrt(SqrMagnitude);}}
  public BladeVec Normalized{get{float m=Magnitude;return m>1e-6f?Mul(1f/m):new BladeVec(0,0);}}
 }
 public static class KnightHitboxGeometry {
  public const float MinimumBladeLength=0.05f;
  public const float MinimumHalfWidth=0.12f;
  public const int MaximumSamples=64;
  public struct BladeSample {
   public BladeVec Base,Tip;
   public float HalfWidth;
  }
  public static bool Valid(BladeVec a,BladeVec b) {
   return b.Sub(a).SqrMagnitude>=MinimumBladeLength*MinimumBladeLength;
  }
  // Andrew's monotone chain. Returns a CCW, simple, convex polygon with no
  // duplicate vertices; PolygonCollider2D requires a non-self-intersecting path.
  public static BladeVec[] Hull(IReadOnlyList<BladeVec> input) {
   if(input==null||input.Count==0)return Array.Empty<BladeVec>();
   var pts=new List<BladeVec>(input.Count);
   foreach(var p in input)if(!float.IsNaN(p.X)&&!float.IsNaN(p.Y))pts.Add(p);
   if(pts.Count<3)return pts.ToArray();
   pts.Sort((a,b)=>a.X!=b.X?a.X.CompareTo(b.X):a.Y.CompareTo(b.Y));
   var unique=new List<BladeVec>(pts.Count);
   foreach(var p in pts)if(unique.Count==0||Math.Abs(p.X-unique[unique.Count-1].X)>1e-7f||Math.Abs(p.Y-unique[unique.Count-1].Y)>1e-7f)unique.Add(p);
   if(unique.Count<3)return unique.ToArray();
   var lower=new List<BladeVec>();
   foreach(var p in unique) {
    while(lower.Count>=2 && lower[lower.Count-1].Sub(lower[lower.Count-2]).Cross(p.Sub(lower[lower.Count-2]))<=1e-9f)lower.RemoveAt(lower.Count-1);
    lower.Add(p);
   }
   var upper=new List<BladeVec>();
   for(int i=unique.Count-1;i>=0;i--){
    var p=unique[i];
    while(upper.Count>=2 && upper[upper.Count-1].Sub(upper[upper.Count-2]).Cross(p.Sub(upper[upper.Count-2]))<=1e-9f)upper.RemoveAt(upper.Count-1);
    upper.Add(p);
   }
   lower.RemoveAt(lower.Count-1);upper.RemoveAt(upper.Count-1);
   lower.AddRange(upper);
   return lower.Count>=3?lower.ToArray():Array.Empty<BladeVec>();
  }
  // Convex hull of every blade segment (with its thickness) seen during the
  // current damage window: a hit anywhere along the visible arc is valid, and
  // no empty space outside the swept blade is added.
  public static BladeVec[] Sweep(IReadOnlyList<BladeSample> samples) {
   if(samples==null||samples.Count==0)return Array.Empty<BladeVec>();
   int first=Math.Max(0,samples.Count-MaximumSamples);
   var points=new List<BladeVec>((samples.Count-first)*4);
   for(int i=first;i<samples.Count;i++) {
    var s=samples[i];
    if(!Valid(s.Base,s.Tip))continue;
    var axis=s.Tip.Sub(s.Base);
    var n=new BladeVec(-axis.Y,axis.X).Normalized.Mul(Math.Max(MinimumHalfWidth,s.HalfWidth));
    points.Add(s.Base.Add(n));points.Add(s.Base.Sub(n));
    points.Add(s.Tip.Add(n));points.Add(s.Tip.Sub(n));
   }
   return Hull(points);
  }
  public static float Area(BladeVec[] polygon) {
   if(polygon==null||polygon.Length<3)return 0f;
   float sum=0f;
   for(int i=0;i<polygon.Length;i++)sum+=polygon[i].Cross(polygon[(i+1)%polygon.Length]);
   return Math.Abs(sum)*.5f;
  }
  // Winding-agnostic convex containment (test helper / geometry validation).
  public static bool Contains(BladeVec[] polygon,BladeVec q) {
   if(polygon==null||polygon.Length<3)return false;
   bool pos=false,neg=false;
   for(int i=0;i<polygon.Length;i++){
    float c=polygon[i].Sub(q).Cross(polygon[(i+1)%polygon.Length].Sub(q));
    if(c>1e-6f)pos=true;
    if(c< -1e-6f)neg=true;
    if(pos&&neg)return false;
   }
   return true;
  }
 }
}
