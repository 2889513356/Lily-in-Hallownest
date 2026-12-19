using System.Collections.Generic;
namespace LilyMod {
 internal sealed class GerrodSoundCue {
  internal readonly float Time;internal readonly string Key;
  internal GerrodSoundCue(float time,string key){Time=time;Key=key;}
 }
 internal static class GerrodSoundTimeline {
  // Original notify time is absolute in the FULL clip. Earlier events in a skipped
  // introduction must not fire as a burst at the beginning of a truncated attack.
  internal static readonly Dictionary<string,GerrodSoundCue[]> Clips=new Dictionary<string,GerrodSoundCue[]> {
            {"attack_A",new GerrodSoundCue[]{new GerrodSoundCue(0.7308737f,"hammer-swing-heavy"),new GerrodSoundCue(0.7703243f,"hammer-swing-01")}},
            {"attack_air_A",new GerrodSoundCue[]{new GerrodSoundCue(0.76513344f,"hammer-swing-heavy"),new GerrodSoundCue(0.7860699f,"hammer-swing-02")}},
            {"attack_B",new GerrodSoundCue[]{new GerrodSoundCue(0.39971825f,"hammer-slam-heavy"),new GerrodSoundCue(0.8013399f,"hammer-slam-heavy"),new GerrodSoundCue(0.90602803f,"magic-ball-down-01"),new GerrodSoundCue(0.9383862f,"impact-01")}},
            {"attack_air_B",new GerrodSoundCue[]{new GerrodSoundCue(0.6437799f,"hammer-swing-heavy"),new GerrodSoundCue(0.67057854f,"hammer-slam-heavy")}}
  };
 }
}
