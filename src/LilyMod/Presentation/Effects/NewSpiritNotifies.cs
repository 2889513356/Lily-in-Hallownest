using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 internal sealed class NewSpiritNotifies {
  sealed class Cue{internal float time;internal string system,sound,shake,layer,bone,customBone;internal Vector3 offset,scale;internal Quaternion rotation;internal bool attach,followRotation;}
  sealed class Effect{internal NewSpiritCascade fx;internal Cue cue;internal CrowFxPose frozenPose;internal float born;}
  readonly Dictionary<string,Cue[]> clips=new Dictionary<string,Cue[]>();readonly List<Effect> effects=new List<Effect>();Cue[] cues;SourceSpiritActor actor;int next,face;float start,unit;bool ground;
  internal int EffectCues{get;private set;}internal int SoundCues{get;private set;}
  static Vector3 V(JToken j,Vector3 d)=>j==null?d:new Vector3((float?)j["X"]??d.x,(float?)j["Y"]??d.y,(float?)j["Z"]??d.z);
  readonly Func<string,CrowFxPose,int,int,float,NewSpiritCascade> create; internal NewSpiritNotifies(string path,Func<string,CrowFxPose,int,int,float,NewSpiritCascade> create=null){this.create=create;foreach(var clip in JObject.Parse(File.ReadAllText(path)).Properties())clips[clip.Name]=clip.Value.Select(n=>{var p=n["properties"];var r=p["RotationOffset"];return new Cue{time=(float)n["time"],bone=(string)p["Bone"],customBone=(string)p["CustomBone"],followRotation=(bool?)p["bFollowBoneRotation"]??false,system=((string)p["PSTemplate"]?["ObjectName"])?.Split((char)39)[1],sound=((string)p["SoundEvent"]?["ObjectPath"])?.Split('/').Last().Split('.')[0],shake=(string)p["CameraShake"]?["ObjectName"],layer=(string)p["TranslucencyLayer"],offset=V(p["LocationOffset"],Vector3.zero),scale=V(p["Scale"],Vector3.one),attach=(bool?)p["bAttachToBone"]??false,rotation=CrowFxPose.Rotator((float?)r?["Pitch"]??0,(float?)r?["Yaw"]??0,(float?)r?["Roll"]??0)};}).OrderBy(c=>c.time).ToArray();}
  internal void Begin(SourceSpiritActor actor,int face,float unit){Cancel(true);this.actor=actor;this.face=face;this.unit=unit;EffectCues=SoundCues=0;}
  internal void Select(string clip,float from,bool onGround){clips.TryGetValue(clip,out cues);next=0;start=from;ground=onGround;}
  string Bone(Cue c){if(!string.IsNullOrEmpty(c.customBone)&&c.customBone!="None")return c.customBone;
   string key=c.bone?.Split(new[]{"::"},StringSplitOptions.None).Last();
   return key=="HandRight"?"Hand_R":key=="HandLeft"?"Hand_L":key=="Head"?"Head":key=="Hip"?"Hip":"root";
  }
  CrowFxPose Pose(Cue c){var r=CrowFxPose.Rotator(0,face*90,0);var anchor=actor.Feet;
   string key=Bone(c);if(!actor.TryBoneWorld(key,out anchor))anchor=actor.Feet;
   if(c.followRotation&&actor.TrySourceBoneRotation(key,out var boneRotation))r=boneRotation;
   var p=r*c.offset;return new CrowFxPose(anchor+new Vector3(p.y,p.z,p.x)*unit,r*c.rotation,c.scale,unit);
  }
  internal void Tick(float clipTime){if(actor==null)return;while(cues!=null&&next<cues.Length&&cues[next].time<=clipTime){var c=cues[next++];if(c.time<start)continue;float late=Mathf.Max(0,clipTime-c.time);
   if(c.sound!=null&&NewSpiritAudio.Play(c.sound,late))SoundCues++;
   if(c.shake!=null)GerrodCameraShake.Play(c.shake.Contains("Heavy"),unit,late);
   if(c.system!=null&&LilyPlugin.AttackFx){var pose=Pose(c);int layer=actor.BodyRenderer.sortingLayerID,order=actor.BodyRenderer.sortingOrder+(c.layer!=null&&c.layer.EndsWith("AbovePlayer")?1:0);var fx=create!=null?create(c.system,pose,layer,order,late):NewSpiritCascade.Create(c.system,pose,null,layer,order,late,false);fx.ClipGround(actor.Feet,unit);effects.Add(new Effect{fx=fx,cue=c,frozenPose=pose,born=Time.time-late});EffectCues++;}
  }foreach(var e in effects)if(e.fx!=null)e.fx.Advance(Math.Max(e.fx.Elapsed,Time.time-e.born),e.cue.attach?Pose(e.cue):e.frozenPose);effects.RemoveAll(e=>e.fx==null);}
  internal void Cancel(bool immediate){foreach(var e in effects)if(e.fx!=null){if(immediate)e.fx.Stop(true);else e.fx.ReleaseToCompletion();}effects.Clear();cues=null;actor=null;}
 }
}
