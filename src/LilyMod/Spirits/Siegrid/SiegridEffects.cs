using System;using System.IO;using System.Collections.Generic;using System.Linq;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 internal sealed class SiegridEffects {
  sealed class Cue {internal float Time;internal string System,Sound,Layer;internal Vector3 Offset,Scale;internal Quaternion Rotation;internal bool Attach;}
  sealed class Active {internal SiegridCascade Fx;internal Cue Cue;internal Vector3 Anchor;internal float Born;}
  static Dictionary<string,Cue[]> clips;
  readonly List<Active> active=new List<Active>();Cue[] cues;int next,face;float unit,start;SiegridActor actor;
  internal int SoundCues{get;private set;}internal int EffectCues{get;private set;}
  static Vector3 V(JToken j,Vector3 fallback)=>j==null?fallback:new Vector3((float?)j["X"]??fallback.x,(float?)j["Y"]??fallback.y,(float?)j["Z"]??fallback.z);
  internal static void Warm(){if(clips!=null)return;var parsed=new Dictionary<string,Cue[]>();
   foreach(var clip in JObject.Parse(File.ReadAllText(Path.Combine(SiegridMaterial.Root,"notifies.json"))).Properties()){
    parsed[clip.Name]=clip.Value.Select(n=>{var p=n["properties"];var r=p["RotationOffset"];var c=new Cue{Time=(float)n["time"],Sound=(string)p["SoundEvent"]?["ObjectPath"],Layer=(string)p["TranslucencyLayer"],Offset=V(p["LocationOffset"],Vector3.zero),Scale=V(p["Scale"],Vector3.one),Attach=(bool?)p["bAttachToBone"]??false,Rotation=CrowFxPose.Rotator((float?)r?["Pitch"]??0,(float?)r?["Yaw"]??0,(float?)r?["Roll"]??0)};var name=(string)p["PSTemplate"]?["ObjectName"];if(name!=null)c.System=name.Split((char)39)[1];return c;}).OrderBy(c=>c.Time).ToArray();
   }SiegridCascade.Warm();SiegridCascade.MaterialResolver=SiegridMaterial.Get;SiegridCascade.WarmRenderResources();clips=parsed;
  }
  internal void Begin(SiegridActor a,int facing,float units){Detach(true);actor=a;face=facing;unit=units;SoundCues=EffectCues=0;}
  internal void Select(string clip,float from){clips.TryGetValue(clip,out cues);next=0;start=from;}
  CrowFxPose Pose(Cue c,Vector3 anchor){var r=CrowFxPose.Rotator(0,face*90,0);var o=r*c.Offset;return new CrowFxPose(anchor+new Vector3(o.y,o.z,o.x)*unit,r*c.Rotation,c.Scale,unit);}
  internal void Tick(float clipTime){if(actor==null)return;
   while(cues!=null&&next<cues.Length&&cues[next].Time<=clipTime){var c=cues[next++];if(c.Time<start)continue;
    if(c.Sound!=null){string name=c.Sound.Split('/').Last().Split('.')[0];if(SiegridAudio.Play(name,Mathf.Max(0,clipTime-c.Time)))SoundCues++;}
    if(c.System!=null&&LilyPlugin.AttackFx){var anchor=actor.Feet;float first=Mathf.Max(0,Time.deltaTime);var fx=SiegridCascade.CreateOnNotify(c.System,Pose(c,anchor),actor.BodyRenderer.sortingLayerID,actor.BodyRenderer.sortingOrder+(c.Layer!=null&&c.Layer.EndsWith("AbovePlayer")?1:0),first);active.Add(new Active{Fx=fx,Cue=c,Anchor=anchor,Born=Time.time-first});EffectCues++;}
   }
   foreach(var x in active)if(x.Fx!=null)x.Fx.Advance(Math.Max(x.Fx.Elapsed,Time.time-x.Born),Pose(x.Cue,x.Cue.Attach?actor.Feet:x.Anchor));active.RemoveAll(x=>x.Fx==null);
  }
  internal void Detach(bool immediate){
   foreach(var x in active)if(x.Fx!=null){if(immediate)x.Fx.Stop(true);else x.Fx.ReleaseToCompletion();}
   if(immediate)active.Clear();else active.RemoveAll(x=>x.Fx==null);
   cues=null;actor=null;
  }
 }
}
