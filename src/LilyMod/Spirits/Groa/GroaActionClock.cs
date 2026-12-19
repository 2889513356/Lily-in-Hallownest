using System;
namespace LilyMod {
 // HitStop belongs to the summoned actor; Lily and spawned particles keep time.
 internal sealed class GroaActionClock {
  double start,lost,holdFrom,holdUntil;
  internal void Reset(double now){start=now;lost=0;holdFrom=holdUntil=now;}
  internal double Age(double now)=>Math.Max(0,now-start-lost-Math.Max(0,Math.Min(now,holdUntil)-holdFrom));
  internal bool Stopped(double now)=>now<holdUntil;
  internal void Hold(double now,double seconds){
   if(seconds<=0||double.IsNaN(seconds)||double.IsInfinity(seconds))return;
   lost+=Math.Max(0,Math.Min(now,holdUntil)-holdFrom);
   holdFrom=now;holdUntil=Math.Max(holdUntil,now+seconds);
  }
  internal void HoldAt(double now,double sampledAge,double seconds){
   // Contact can be found before this render frame's last bounded substep.
   // Discard its unconsumed action time so the next update cannot catch up
   // through a hold that has already started at the contact pose.
   lost+=Math.Max(0,Age(now)-sampledAge);
   Hold(now,seconds);
  }
 }
}
