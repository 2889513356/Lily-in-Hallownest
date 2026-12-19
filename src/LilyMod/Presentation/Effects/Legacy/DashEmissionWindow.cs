using System;
namespace LilyMod {
 // Host dash ends earlier than the source emitter's delayed finite window.
 // Stop NEW stars at that boundary; never kill already-born particles.
 internal sealed class DashEmissionWindow {
  internal float EndTime { get; private set; } = float.PositiveInfinity;
  internal void End(float elapsed) { EndTime=Math.Min(EndTime,Math.Max(0,elapsed)); }
  internal float ClipAge(float age,float delay) { return Math.Min(age,Math.Max(0,EndTime-delay)); }
 }
}
