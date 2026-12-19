using System;using System.IO;using System.IO.Compression;using System.Collections.Generic;using System.Reflection;
using Newtonsoft.Json;using UnityEngine;using UnityEngine.SceneManagement;
namespace LilyMod {
 // Archer's source AE_PlaySE is Iron/Stab. Keep this event bank separate from
 // the older spirits' accepted Iron/Cut receiver mapping and authored gains.
 internal sealed class ArcherImpactAudio:MonoBehaviour {
  static ArcherImpactAudio current;
  static readonly MethodInfo SetSamples=typeof(AudioClip).GetMethod("SetData",new[]{typeof(float[]),typeof(int)});
  readonly Dictionary<string,AudioClip[]> clips=new Dictionary<string,AudioClip[]>();
  readonly List<AudioSource> voices=new List<AudioSource>();bool paused;
  internal static int PlayedCount {get;private set;}
  internal static string LastKey {get;private set;}
  internal static string TargetKey(HealthManager target){
   string key=GerrodImpactAudio.TargetKey(target);
   return key=="iron-cut-meat"?"iron-stab-meat":key=="iron-cut-iron"?"iron-stab-iron":null;
  }
  static byte[] Read(string name){
   using(var input=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.ArcherImpactAssets."+name+".gz")){
    if(input==null)throw new FileNotFoundException(name);
    using(var gz=new GZipStream(input,CompressionMode.Decompress))using(var output=new MemoryStream()){gz.CopyTo(output);return output.ToArray();}
   }
  }
  internal static void Warm(){
   if(current!=null)return;var go=new GameObject("Lily.ArcherImpact.Audio");DontDestroyOnLoad(go);var p=go.AddComponent<ArcherImpactAudio>();
   try{var counts=JsonConvert.DeserializeObject<Dictionary<string,int>>(System.Text.Encoding.UTF8.GetString(Read("counts.json")));
    foreach(var item in counts){var variants=new AudioClip[item.Value];p.clips.Add(item.Key,variants);for(int i=0;i<variants.Length;i++)variants[i]=Decode(item.Key+"-"+i,Read(item.Key+"-"+i+".wav"));}
    current=p;
   }catch{Destroy(go);throw;}
  }
  static AudioClip Decode(string name,byte[] wav){
   using(var r=new BinaryReader(new MemoryStream(wav))){
    if(r.ReadUInt32()!=0x46464952)throw new InvalidDataException("Archer PCM RIFF");r.ReadUInt32();if(r.ReadUInt32()!=0x45564157)throw new InvalidDataException("Archer PCM WAVE");
    int channels=0,rate=0,bits=0,format=0;byte[] pcm=null;
    while(r.BaseStream.Position+8<=r.BaseStream.Length){uint id=r.ReadUInt32(),size=r.ReadUInt32();long end=r.BaseStream.Position+size;if(end>r.BaseStream.Length)throw new InvalidDataException("Archer PCM chunk");
     if(id==0x20746d66&&size>=16){format=r.ReadUInt16();channels=r.ReadUInt16();rate=r.ReadInt32();r.ReadUInt32();r.ReadUInt16();bits=r.ReadUInt16();}
     if(id==0x61746164)pcm=r.ReadBytes(checked((int)size));r.BaseStream.Position=end+(size&1);
    }
    if(format!=1||channels!=2||rate!=48000||bits!=16||pcm==null||pcm.Length%4!=0)throw new InvalidDataException("Archer impact stereo PCM format");
    var values=new float[pcm.Length/2];for(int i=0;i<values.Length;i++)values[i]=(short)(pcm[i*2]|pcm[i*2+1]<<8)/32768f;
    var clip=AudioClip.Create("ArcherImpact/"+name,values.Length/channels,channels,rate,false);
    try{if(!(bool)SetSamples.Invoke(clip,new object[]{values,0}))throw new InvalidOperationException("Archer impact PCM upload");return clip;}catch{Destroy(clip);throw;}
   }
  }
  internal static bool Play(string key){
   if(key==null)return false;Warm();var p=current;if(!p.clips.TryGetValue(key,out var variants))return false;
   p.RefreshPause();bool pause=p.paused;AudioSource voice=null;
   if(!pause&&!p.paused)foreach(var v in p.voices)if(!v.isPlaying){voice=v;break;}
   if(voice==null){voice=p.gameObject.AddComponent<AudioSource>();voice.playOnAwake=false;p.voices.Add(voice);}
   ImportedAudioMix.Configure(voice,false);voice.clip=variants[UnityEngine.Random.Range(0,variants.Length)];voice.timeSamples=0;voice.Play();if(pause)voice.Pause();p.paused=pause;
   PlayedCount++;LastKey=key;return true;
  }
  void OnEnable(){UnityEngine.SceneManagement.SceneManager.activeSceneChanged+=SceneChanged;}
  void SceneChanged(Scene a,Scene b){foreach(var v in voices)if(v!=null)v.Stop();}
  void RefreshPause(){bool now=Time.timeScale<=0||(GameManager.UnsafeInstance!=null&&GameManager.UnsafeInstance.isPaused);if(now==paused)return;paused=now;foreach(var v in voices){if(paused)v.Pause();else v.UnPause();}}
  void Update()=>RefreshPause();
  void OnDisable(){UnityEngine.SceneManagement.SceneManager.activeSceneChanged-=SceneChanged;foreach(var v in voices)if(v!=null)v.Stop();}
  void OnDestroy(){foreach(var list in clips.Values)foreach(var c in list)if(c!=null)Destroy(c);clips.Clear();if(current==this)current=null;}
  internal static void Release(){if(current!=null){var p=current;current=null;foreach(var v in p.voices)if(v!=null)v.Stop();Destroy(p.gameObject);}}
 }
}
