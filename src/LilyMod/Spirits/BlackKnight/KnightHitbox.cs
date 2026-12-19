using System;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 // Replaces the "nail fan x1.5" hitbox with the swept shape of the greatsword
 // that is actually drawn. Native NailSlash still owns damage, nail upgrades,
 // charms, pogo bounce and the enabled/disabled window; only the polygon path
 // of its PolygonCollider2D is driven from the knight's rendered blade.
 // If blade geometry is unavailable we return false so AttackPatch keeps the
 // original range multiplier as a safe fallback.
 public static class KnightHitbox {
  sealed class State {
   public PolygonCollider2D Poly;
   public Vector2[][] OriginalPaths;
   public readonly List<KnightHitboxGeometry.BladeSample> Samples=new List<KnightHitboxGeometry.BladeSample>();
   public BladeVec LastBase,LastTip;
   public bool HasLast;
  }
  static readonly Dictionary<Component,State> states=new Dictionary<Component,State>();
  static BladeVec V(Vector2 p){return new BladeVec(p.x,p.y);}
  static BladeVec V(Vector3 p){return new BladeVec(p.x,p.y);}
  static float HalfWidth(KnightActor k) {
   // Greatsword visual band is a fraction of blade length; clamp so a
   // degenerate or unusually large mesh can never create a giant hitbox.
   return Mathf.Clamp(k.SwordLength*.12f,.18f,.55f);
  }
  static bool Sample(KnightActor k,out KnightHitboxGeometry.BladeSample s) {
   s=default(KnightHitboxGeometry.BladeSample);
   if(k==null||!k.SwordValid)return false;
   var a=V(k.SwordBase);var b=V(k.SwordTip);
   if(!KnightHitboxGeometry.Valid(a,b))return false;
   s.Base=a;s.Tip=b;s.HalfWidth=HalfWidth(k);return true;
  }
  public static bool Begin(Component slash,PolygonCollider2D poly,KnightActor knight) {
   End(slash);
   if(slash==null||poly==null||knight==null||poly.pathCount==0)return false;
   KnightHitboxGeometry.BladeSample first;
   if(!Sample(knight,out first))return false;
   var st=new State{Poly=poly,OriginalPaths=new Vector2[poly.pathCount][]};
   for(int i=0;i<st.OriginalPaths.Length;i++)st.OriginalPaths[i]=(Vector2[])poly.GetPath(i).Clone();
   states[slash]=st;
   Add(st,first);
   var hull=KnightHitboxGeometry.Sweep(st.Samples);
   if(hull.Length<3){End(slash);return false;}
   Apply(st,hull);
   float minX=float.MaxValue,maxX=float.MinValue,minY=float.MaxValue,maxY=float.MinValue;
   foreach(var p in hull){minX=Mathf.Min(minX,p.X);maxX=Mathf.Max(maxX,p.X);minY=Mathf.Min(minY,p.Y);maxY=Mathf.Max(maxY,p.Y);}
   ModLog.Info("Knight blade hitbox: x="+minX.ToString("0.00")+".."+maxX.ToString("0.00")+
    " y="+minY.ToString("0.00")+".."+maxY.ToString("0.00")+" verts="+hull.Length+
    " area="+KnightHitboxGeometry.Area(hull).ToString("0.00")+" paths="+poly.pathCount+
    " scale="+poly.transform.localScale+" origin="+poly.transform.position);
   return true;
  }
  static void Add(State st,KnightHitboxGeometry.BladeSample s) {
   if(st.HasLast && s.Base.Sub(st.LastBase).SqrMagnitude<1e-8f && s.Tip.Sub(st.LastTip).SqrMagnitude<1e-8f)return;
   st.Samples.Add(s);st.LastBase=s.Base;st.LastTip=s.Tip;st.HasLast=true;
   if(st.Samples.Count>KnightHitboxGeometry.MaximumSamples)
    st.Samples.RemoveRange(0,st.Samples.Count-KnightHitboxGeometry.MaximumSamples);
  }
  public static void Tick(Component slash,KnightActor knight) {
   State st;if(slash==null||!states.TryGetValue(slash,out st)||st.Poly==null)return;
   KnightHitboxGeometry.BladeSample s;
   if(!Sample(knight,out s))return;
   Add(st,s);
   var hull=KnightHitboxGeometry.Sweep(st.Samples);
   if(hull.Length>=3)Apply(st,hull);
  }
  static void Apply(State st,BladeVec[] hull) {
   var poly=st.Poly;if(poly==null)return;
   var t=poly.transform;
   // PolygonCollider2D points are relative to the collider offset as well as
   // its transform (which may be mirrored/rotated for the slash direction).
   Vector2 off=poly.offset;
   var local=new Vector2[hull.Length];
   for(int i=0;i<hull.Length;i++){
    Vector3 p=t.InverseTransformPoint(new Vector3(hull[i].X,hull[i].Y,t.position.z));
    local[i]=new Vector2(p.x-off.x,p.y-off.y);
   }
   poly.points=local;
  }
  public static void End(Component slash) {
   State st;if(slash==null||!states.TryGetValue(slash,out st))return;
   states.Remove(slash);
   if(st.Poly!=null&&st.OriginalPaths!=null&&st.OriginalPaths.Length>0){
    st.Poly.pathCount=st.OriginalPaths.Length;
    for(int i=0;i<st.OriginalPaths.Length;i++)st.Poly.SetPath(i,st.OriginalPaths[i]);
   }
  }
 }
}
