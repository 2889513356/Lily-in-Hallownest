using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Newtonsoft.Json.Linq;

namespace LilyMod {
 // Dedicated heal data/material ownership; shared source simulation preserves
 // the GPU orbit, all three position axes and high dynamic range particle color.
 internal sealed class LilyHealParticles:MonoBehaviour {
  static GerrodCascade.Library library;
  static AssetBundle colorLightBundle;
  internal const float ColorLightEnvelope=3.2f,ColorLightHalo=.65f;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  LilyActor owner;GerrodCascade fx;bool execute,stopped;float started;int scene,face;
  internal GerrodCascade Cascade=>fx;
  internal static LilyHealParticles Create(LilyActor lily,MeshRenderer sorting,bool execute){
   if(library==null){
    var data=JObject.Parse(HealParticleData.Read());
    foreach(var system in data["systems"])if((string)system["name"]=="PS_Play")
     foreach(var emitter in system["emitters"])if((string)emitter["name"]=="ColorLight01"||(string)emitter["name"]=="ColorLight02")
      emitter["required"]["material"]="MI_HealColorLight";
    library=new GerrodCascade.Library(data.ToString(Newtonsoft.Json.Formatting.None));
   }
   var go=new GameObject(execute?"LilyHeal-Execute":"LilyHeal-Charge");
   var component=go.AddComponent<LilyHealParticles>();component.owner=lily;component.execute=execute;
   component.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   component.face=HeroController.instance.cState.facingRight?1:-1;
   try{
    // Original charge PSC yaw=0; execute PSC yaw=facing*90. Both start
    // at the renderer's source origin, not capsule center or hand/head bounds.
    var pose=component.Pose();
    // HK sprites lack EL's per-pixel depth fade: keep charge haze behind Lily
    // so its broad HDR core does not wash out her body.
    component.fx=library.Create(execute?"PS_Play_End":"PS_Play",pose,sorting.sortingLayerID,sorting.sortingOrder+(execute?0:-1),Material);
    if(!execute){component.fx.SetSpriteDisplayScale("ColorLight01",ColorLightEnvelope);component.fx.SetSpriteDisplayScale("ColorLight02",ColorLightEnvelope);}
    component.fx.ClipGround(lily.transform.position,pose.units);
    component.started=Time.time-(float)component.fx.Elapsed;
    return component;
   }catch{Destroy(go);throw;}
  }
  CrowFxPose Pose(){
   return new CrowFxPose(owner.SpiritSkeletonOrigin,CrowFxPose.Rotator(0,execute?face*90:0,0),Vector3.one,owner.SpiritSkeletonUnit/(.2f*1.196f));
  }
  void LateUpdate(){
   if(fx==null){Destroy(gameObject);return;}
   if(owner==null||!owner.isActiveAndEnabled||owner.SpiritSummonSuspended||owner.SpiritSummonDead||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){Stop(true);return;}
   if(!stopped)fx.Advance(Math.Max(fx.Elapsed,Time.time-started),Pose());
  }
  internal void Stop(bool immediate=false){
   if(fx!=null&&(!stopped||immediate))fx.Stop(immediate);stopped=true;
   if(immediate)Destroy(gameObject);
  }
  void OnDestroy(){if(fx!=null)fx.Stop(true);}
  static Material Material(string key){
   if(materials.TryGetValue(key,out var material))return material;
   string texture;
   switch(key){
    case "MI_HealColorLight":texture="heal_t_ballsoft_g";break;
    case "MI_BallSoftAdd":texture="heal_t_ballsoft_g";break;
    case "MI_Kegare01":texture="heal_t_kegare01";break;
    case "MI_Kirakira02":texture="heal_t_kirakira02_g";break;
    case "MI_Pray":texture="heal_t_pray";break;
    case "MI_Mowa11":texture="heal_t_mowa11_g";break;
    default:throw new InvalidDataException("Unknown original healing material "+key);
   }
   bool additive=key=="MI_BallSoftAdd"||key=="MI_HealColorLight";
   if(key=="MI_HealColorLight"){
    if(colorLightBundle==null)using(var stream=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.elhealcolorlight"))using(var bytes=new MemoryStream()){stream.CopyTo(bytes);colorLightBundle=AssetBundle.LoadFromMemory(bytes.ToArray());}
    var shader=colorLightBundle.LoadAsset<Shader>("Assets/ELHealColorLight.shader");
    if(shader==null||!shader.isSupported)throw new InvalidDataException("Healing color-light shader unavailable");
    material=new Material(shader){name="HealSource-"+key,mainTexture=Texture(texture)};
    material.SetFloat("_Expansion",ColorLightEnvelope);material.SetFloat("_HaloStrength",ColorLightHalo);
    materials.Add(key,material);return material;
   }
   material=new Material(GerrodMaterial.LoadShader("Assets/ELGerrodColor.shader")){name="HealSource-"+key,mainTexture=Texture(texture)};
   material.SetFloat("_Mode",0);material.SetVector("_BaseColor",Vector4.one);
   material.SetFloat("_IsAdditive",additive?1:0);
   material.SetInt("_SrcBlend",(int)(additive?BlendMode.One:BlendMode.SrcAlpha));
   material.SetInt("_DstBlend",(int)(additive?BlendMode.One:BlendMode.OneMinusSrcAlpha));
   material.SetInt("_Cull",(int)CullMode.Off);
   material.SetFloat("_UseSceneDepth",0);
   materials.Add(key,material);return material;
  }
  static Texture2D Texture(string name){
   if(textures.TryGetValue(name,out var t))return t;
   // Existing PNGs preserve the original grayscale mask in alpha; the
   // recovered M_ColorMask kernel consumes that same mask from red.
   t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
   var file=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin/fx",name+".png");
   if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(file))){Destroy(t);throw new InvalidDataException(file);}
   var pixels=t.GetPixels32();var raw=new Color32[pixels.Length];
   // PNG decoding has bottom-first Unity rows; source Cascade UV zero points
   // at the top row of the original G8 data, as in the raw Gerrod textures.
   for(int y=0;y<t.height;y++)for(int x=0;x<t.width;x++){byte mask=pixels[(t.height-1-y)*t.width+x].a;raw[y*t.width+x]=new Color32(mask,mask,mask,255);}
   t.SetPixels32(raw);t.Apply(false,true);t.name="HealSourceMask-"+name;t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;textures.Add(name,t);return t;
  }
  internal static void ReleaseResources(){
   foreach(var m in materials.Values)if(m!=null)Destroy(m);materials.Clear();
   foreach(var t in textures.Values)if(t!=null)Destroy(t);textures.Clear();library=null;
   if(colorLightBundle!=null)colorLightBundle.Unload(false);colorLightBundle=null;
  }
 }
}
