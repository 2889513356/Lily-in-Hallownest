using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 internal sealed class SpiritAudio : MonoBehaviour {
  static SpiritAudio instance;
  readonly Dictionary<string,AudioClip> clips=new Dictionary<string,AudioClip>();
  readonly List<AudioSource> voices=new List<AudioSource>();
  bool paused;
  static readonly SpiritAudioTracker tracker=new SpiritAudioTracker();
  static float lastVoiceWarn=-100f;
  // `previous` stays in the signature for the three call sites. Session state
  // uses absolute animation time, so a summon whose animation starts at 0.1s
  // (the no-warp executioner) still fires every EL notify cue at its own time.
  public static void Tick(string role,string animation,float previous,float now){
   foreach(var file in tracker.Advance(role,animation,now))Play(file);
  }
  static void Play(string file){
   try {
    if(instance==null){var go=new GameObject("LilySpiritAudio");DontDestroyOnLoad(go);instance=go.AddComponent<SpiritAudio>();}
    instance.Emit(file);
   }catch(Exception e){ModLog.Warn("Spirit audio: "+e.Message);}
  }
  void Emit(string file){
   if(!clips.TryGetValue(file,out var clip)){
    using(var r=new BinaryReader(File.OpenRead(Path.Combine(Path.GetDirectoryName(typeof(SpiritAudio).Assembly.Location),"skin","audio",file)))){
     if(new string(r.ReadChars(4))!="RIFF")throw new Exception("Invalid WAV");r.ReadInt32();r.ReadChars(4);
     int channels=0,rate=0,bits=0,format=0;byte[] data=null;
     while(r.BaseStream.Position+8<=r.BaseStream.Length){string id=new string(r.ReadChars(4));int size=r.ReadInt32();long end=r.BaseStream.Position+size;
      if(id=="fmt "){format=r.ReadInt16();channels=r.ReadInt16();rate=r.ReadInt32();r.ReadInt32();r.ReadInt16();bits=r.ReadInt16();}
      if(id=="data")data=r.ReadBytes(size);
      r.BaseStream.Position=end+(size%2);
     }
     if(format!=1 || bits!=16 || channels<1 || rate<1 || data==null)throw new Exception("Unsupported WAV");
     var samples=new float[data.Length/2];for(int i=0;i<samples.Length;i++)samples[i]=(short)(data[i*2]|data[i*2+1]<<8)/32768f;
     clip=AudioClip.Create(file,samples.Length/channels,channels,rate,false);typeof(AudioClip).GetMethod("SetData",new[]{typeof(float[]),typeof(int)}).Invoke(clip,new object[]{samples,0});clips[file]=clip;
    }
   }
   AudioSource voice=null;foreach(var v in voices)if(!v.isPlaying){voice=v;break;}
   if(voice==null){
    if(voices.Count>=16){
     // Never drop a cue silently: long clips (up to 5s) can overlap casts.
     voice=voices[0];foreach(var v in voices)if(v.time>voice.time)voice=v;
     voice.Stop();
     if(Time.unscaledTime-lastVoiceWarn>2f){lastVoiceWarn=Time.unscaledTime;ModLog.Warn("Spirit audio: all voices busy, recycling one");}
    }else{voice=gameObject.AddComponent<AudioSource>();voice.playOnAwake=false;voice.spatialBlend=0;voices.Add(voice);}
   }
   voice.volume=.65f;voice.clip=clip;voice.Play();
  }
  void Update(){bool p=Time.timeScale<=0;if(p==paused)return;paused=p;foreach(var v in voices){if(p)v.Pause();else v.UnPause();}}
  void OnDestroy(){foreach(var c in clips.Values)Destroy(c);clips.Clear();if(instance==this)instance=null;}
 }
}
