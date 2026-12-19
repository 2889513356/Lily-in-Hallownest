using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 // Per-FxActor material/texture ownership; shader bundle shared until plugin unload.
 internal sealed class KnightLiveMaterial : IDisposable {
  static AssetBundle bundle;
  readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  readonly Material[,] materials=new Material[5,3];
  static readonly int Particle=Shader.PropertyToID("_ParticleColor"),Dynamic=Shader.PropertyToID("_Dynamic"),Clock=Shader.PropertyToID("_SharedTime");
  readonly string root;
  internal KnightLiveMaterial(string fxDir) {
   root=fxDir;
   try {
    if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(typeof(KnightLiveMaterial).Assembly.Location),"elknightblade"));
    if(bundle==null)throw new IOException("elknightblade bundle missing");
    var shader=bundle.LoadAsset<Shader>("Assets/Effects/ELKnightBlade.shader");
    if(shader==null||!shader.isSupported)throw new InvalidOperationException("ELKnightBlade shader unsupported");
    for(int s=0;s<5;s++)for(int l=0;l<3;l++){
     var data=KnightLiveData.All[s][l];
     var m=new Material(shader){name="ELKnightLive_"+s+"_"+l,renderQueue=3000}; materials[s,l]=m;
     m.mainTexture=Texture(Path.Combine(root,data.Mask+".png"));
     m.SetTexture("_NoiseTex",Texture(Path.Combine(root,"../shadow",data.Noise+".png")));
     Apply(m,s,l,0f);
    }
    ModLog.Info("EL knight live material active: 15 source layers; shared-time GPU dissolve; host display fit; UE bloom/depth not reconstructed");
   } catch { Dispose(); throw; }
  }
  Texture2D Texture(string path){
   path=Path.GetFullPath(path);if(textures.TryGetValue(path,out var t))return t;
   t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
   try {if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(path)))throw new IOException("Cannot decode "+path);}
   catch {UnityEngine.Object.Destroy(t);throw;}
   t.name=Path.GetFileNameWithoutExtension(path);t.wrapMode=TextureWrapMode.Repeat;t.filterMode=FilterMode.Bilinear;
   textures.Add(path,t);return t;
  }
  internal static Material CreateDustMaterial(Texture texture){
   if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(typeof(KnightLiveMaterial).Assembly.Location),"elknightblade"));
   var shader=bundle!=null?bundle.LoadAsset<Shader>("Assets/Effects/ELKnightDust.shader"):null;
   if(shader==null||!shader.isSupported)throw new InvalidOperationException("ELKnightDust shader unavailable");
   var m=new Material(shader){name="KnightDustCookedHDRSoft",mainTexture=texture};
   m.SetFloat("_Exposure",LilyPlugin.KnightDustExposure);m.SetFloat("_Halo",LilyPlugin.KnightDustHalo);
   ModLog.Info("Knight Dust cooked GPU + soft HDR active; density="+LilyPlugin.KnightDustDensity+" exposure="+LilyPlugin.KnightDustExposure+" halo="+LilyPlugin.KnightDustHalo);
   return m;
  }
  internal static Material CreateGroundMaterial(Texture texture){
   if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(typeof(KnightLiveMaterial).Assembly.Location),"elknightblade"));
   var shader=bundle!=null?bundle.LoadAsset<Shader>("Assets/Effects/ELKnightGround.shader"):null;
   if(shader==null||!shader.isSupported)throw new InvalidOperationException("ELKnightGround shader unavailable");
   return new Material(shader){name="KnightGroundPremultipliedFrameBlend",mainTexture=texture};
  }
  internal Material Get(int segment,int layer){return materials[segment,layer];}
  internal static void Apply(Material m,int segment,int layer,float time){
   var d=KnightLiveData.All[segment][layer];time=Mathf.Clamp01(time);
   m.SetVector(Particle,new Vector4(d.Color.At(time,.5f,0),d.Color.At(time,.5f,1),d.Color.At(time,.5f,2),d.Alpha.At(time)));
   m.SetVector(Dynamic,new Vector4(d.Dissolve.At(time),d.Edge.At(time),d.SpeedX.At(time),d.SpeedY.At(time)));
   m.SetFloat(Clock,Time.time); // Host mapping: scene clock, not particle age.
  }
  public void Dispose(){foreach(var m in materials)if(m!=null)UnityEngine.Object.Destroy(m);foreach(var t in textures.Values)if(t!=null)UnityEngine.Object.Destroy(t);textures.Clear();}
  internal static void ReleaseBundle(){if(bundle!=null)bundle.Unload(false);bundle=null;}
 }
}
