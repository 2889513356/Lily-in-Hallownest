using System;
namespace LilyMod {
 // Per-spirit clock: original HitStop pauses spirit animation and its command,
 // while summoner, existing particles and the rest of the scene keep ticking.
 internal sealed class GerrodActionClock {
  double start,lost,holdFrom,holdUntil;
  internal void Reset(double now){start=now;lost=0;holdFrom=holdUntil=now;}
  internal double Age(double now)=>Math.Max(0,now-start-lost-Math.Max(0,Math.Min(now,holdUntil)-holdFrom));
  internal bool Stopped(double now)=>now<holdUntil;
  internal void Hold(double now,double seconds){
   if(seconds<=0||double.IsNaN(seconds)||double.IsInfinity(seconds))return;
   lost+=Math.Max(0,Math.Min(now,holdUntil)-holdFrom);
   holdFrom=now;holdUntil=Math.Max(holdUntil,now+seconds);
  }
 }
}
