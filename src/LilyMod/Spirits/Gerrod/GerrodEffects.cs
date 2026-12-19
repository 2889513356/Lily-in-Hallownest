using System;using System.Collections.Generic;using System.IO;using System.Linq;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 // Source notifications for color and distortion. GerrodDistortion retains
 // independent ownership and explicitly scoped host projection/depth adaptation.
 internal sealed class GerrodEffects {
  sealed class Cue {internal float Time;internal string System,Layer;internal Vector3 Offset,Scale;internal Quaternion Rotation;internal bool Attach;}
  sealed class ShakeCue {internal float Time;internal bool Heavy;}
  sealed class Active {internal GerrodCascade Fx;internal Cue Cue;internal Vector3 Anchor;internal int Face;internal float Unit,Born;}
  static Dictionary<string,Cue[]> clips;
  static Dictionary<string,ShakeCue[]> shakeClips;
  readonly List<Active> active=new List<Active>();
  Cue[] cues;int next;GerrodActor actor;float unit;int face;
  ShakeCue[] shakes;int nextShake;
  internal int ShakeCues {get;private set;}
  internal int EffectCues {get;private set;}
  internal int OmittedDistortionEmitters {get;private set;}
  static Vector3 Vec(JToken j,Vector3 fallback){return j==null?fallback:new Vector3((float?)j["X"]??fallback.x,(float?)j["Y"]??fallback.y,(float?)j["Z"]??fallback.z);}
  internal static void Warm(){
   if(clips!=null)return;
   var json=JObject.Parse(File.ReadAllText(Path.Combine(GerrodMaterial.Root,"notifies.json")));
   var parsed=new Dictionary<string,Cue[]>();
   var parsedShakes=new Dictionary<string,ShakeCue[]>();
   foreach(var clip in json.Properties()){
    if(!GerrodData.Attacks.Any(attack=>attack.SpiritClip==clip.Name))continue;
    var list=new List<Cue>();
    var shakeList=new List<ShakeCue>();
    foreach(var item in clip.Value){
     var p=item["properties"];string shake=(string)p?["CameraShake"]?["ObjectName"];
     if(shake!=null){if(!shake.Contains("BP_CameraShakeLight")&&!shake.Contains("BP_CameraShakeHeavy"))throw new InvalidDataException("Unknown Gerrod camera shake "+shake);shakeList.Add(new ShakeCue{Time=(float)item["time"],Heavy=shake.Contains("Heavy")});}
     var name=(string)p?["PSTemplate"]?["ObjectName"];if(name==null)continue;
     var r=p["RotationOffset"];list.Add(new Cue{Time=(float)item["time"],System=name.Split((char)39)[1],Layer=(string)p["TranslucencyLayer"],
      Offset=Vec(p["LocationOffset"],Vector3.zero),Scale=Vec(p["Scale"],Vector3.one),Attach=(bool?)p["bAttachToBone"]??false,
      Rotation=CrowFxPose.Rotator((float?)r?["Pitch"]??0,(float?)r?["Yaw"]??0,(float?)r?["Roll"]??0)});
    }
    parsed.Add(clip.Name,list.OrderBy(x=>x.Time).ToArray());
    parsedShakes.Add(clip.Name,shakeList.OrderBy(x=>x.Time).ToArray());
   }
   GerrodCascade.Warm();GerrodCascade.MaterialResolver=GerrodMaterial.Get;clips=parsed;shakeClips=parsedShakes;
  }
  internal void Begin(GerrodAttack attack,GerrodActor body,int facing,float units){
   Warm();Detach(false);actor=body;face=facing;unit=units;next=0;EffectCues=0;OmittedDistortionEmitters=0;
   clips.TryGetValue(attack.SpiritClip,out cues);
   shakeClips.TryGetValue(attack.SpiritClip,out shakes);nextShake=0;ShakeCues=0;
  }
  static CrowFxPose Pose(Cue cue,Vector3 anchor,int face,float unit){
   var rotation=CrowFxPose.Rotator(0,face*90,0);
   Vector3 offset=rotation*cue.Offset;
   return new CrowFxPose(anchor+new Vector3(offset.y,offset.z,offset.x)*unit,rotation*cue.Rotation,cue.Scale,unit);
  }
  internal void Tick(GerrodAttack attack,float actionAge){
   if(actor==null||cues==null||!LilyPlugin.AttackFx)return;
   float at=attack.SampleTime(actionAge);
   while(shakes!=null&&nextShake<shakes.Length&&shakes[nextShake].Time<=at){var s=shakes[nextShake++];if(s.Time<attack.Start||s.Time>attack.End)continue;GerrodCameraShake.Play(s.Heavy,unit,Mathf.Max(0,actionAge-(s.Time-attack.Start)));ShakeCues++;}
   while(next<cues.Length&&cues[next].Time<=at){
    var c=cues[next++];if(c.Time<attack.Start||c.Time>attack.End)continue;
    Vector3 anchor=actor.Feet;var pose=Pose(c,anchor,face,unit);
    int order=actor.BodyRenderer.sortingOrder;
    // Source layer ordering retained as relative bands; host occlusion is separate.
    if(c.Layer!=null&&c.Layer.EndsWith("SpiritFront"))order++;
    float firstFrame=Mathf.Max(0,Time.deltaTime);
    var fx=GerrodCascade.CreateOnNotify(c.System,pose,actor.BodyRenderer.sortingLayerID,order,firstFrame);
    if(attack==GerrodData.GroundB&&(c.System=="PS_S5050_poundIntro"||c.System=="PS_S5050_pound01"))fx.ClipGround(anchor,unit);
    active.Add(new Active{Fx=fx,Cue=c,Anchor=anchor,Face=face,Unit=unit,Born=Time.time-firstFrame});
    EffectCues++;OmittedDistortionEmitters+=fx.OmittedDistortionEmitters;
    ModLog.Info("Gerrod source FX "+c.System+" clip="+at+" attach="+c.Attach+" omittedDistortion="+fx.OmittedDistortionEmitters);
   }
   foreach(var x in active)if(x.Fx!=null){
    Vector3 anchor=x.Cue.Attach?actor.Feet:x.Anchor;
    // Advance on the same scaled clock; paused clocks never age notifications.
    float age=Time.time-x.Born;
    x.Fx.Advance(Math.Max(x.Fx.Elapsed,age),Pose(x.Cue,anchor,x.Face,x.Unit));
   }
   active.RemoveAll(x=>x.Fx==null);
  }
  internal void Detach(bool immediate){foreach(var x in active)if(x.Fx!=null)x.Fx.Stop(immediate);active.Clear();cues=null;shakes=null;actor=null;}
 }
}
