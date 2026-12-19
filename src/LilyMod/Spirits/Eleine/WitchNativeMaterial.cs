using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 internal static class WitchNativeMaterial {
  static AssetBundle bundle;
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  internal static string ResourceRoot=Path.GetDirectoryName(typeof(WitchNativeMaterial).Assembly.Location);
  internal static Shader TestShader;
  internal static Shader TestFlightShader;
  internal static string TestBundleRoot;
  static void DisposeAsset(UnityEngine.Object value){if(value==null)return;if(Application.isPlaying)UnityEngine.Object.Destroy(value);else UnityEngine.Object.DestroyImmediate(value);}
  static Texture2D Texture(string name){
   if(textures.TryGetValue(name,out var t))return t;
   var path=Path.Combine(ResourceRoot,"skin","eleine",name+".png");
   t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
   try {if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(path)))throw new IOException(path);}
   catch {UnityEngine.Object.Destroy(t);throw;}
   t.name=name;t.wrapMode=TextureWrapMode.Repeat;t.filterMode=FilterMode.Bilinear;
   t.Apply(false,true);textures.Add(name,t);return t;
  }
  internal static Material Get(FxLayer l,bool flight=false){
   string key=(flight?"flight:"+l.sourceOrder+":":"")+l.materialMode+":"+l.additive+":"+l.texture+":"+l.dissolveTexture+":"+l.radialSettings;
   if(materials.TryGetValue(key,out var m))return m;
   Shader shader=flight?TestFlightShader:TestShader;
   if(shader==null){
    if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(TestBundleRoot??ResourceRoot,"elwitchnative"));
    if(bundle==null)throw new IOException("elwitchnative missing");
    shader=bundle.LoadAsset<Shader>(flight?"Assets/Effects/ELWitchFlight.shader":"Assets/Effects/ELWitchNative.shader");
   }
   if(shader==null||!shader.isSupported)throw new InvalidOperationException("EL Witch shader unsupported");
   m=new Material(shader){name="WitchNative-"+key,mainTexture=l.materialMode==3?Texture2D.whiteTexture:Texture(l.texture)};
   m.SetInt("_DstBlend",l.additive?(int)UnityEngine.Rendering.BlendMode.One:(int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
   if(l.materialMode==1)m.SetTexture("_NoiseTex",Texture(l.dissolveTexture));
   m.SetFloat("_Mode",l.materialMode);m.SetVector("_Radial",l.radialSettings);
   if(flight){m.SetFloat("_Layer",l.sourceOrder);m.SetTexture("_NoiseTex",Texture(l.dissolveTexture));}
   materials.Add(key,m);return m;
  }
  internal static T LoadAsset<T>(string path) where T:UnityEngine.Object {
   if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(TestBundleRoot??ResourceRoot,"elwitchnative"));
   if(bundle==null)throw new IOException("elwitchnative missing");
   var asset=bundle.LoadAsset<T>(path);if(asset==null)throw new IOException("Witch composite asset missing: "+path);return asset;
  }
  internal static void Warm(){
   try {foreach(int s in new[]{0,2,3,4,5})foreach(var l in WitchFxData.Systems[s])if(!l.distortion)Get(l,s==0);
    ModLog.Info("Witch flight rebuild: isolated video-guided material + source masks; staff unchanged; native radial and UE postprocess parity unverified");}
   catch(Exception e){ModLog.Warn("Witch material preload: "+e.Message);}
  }
  internal static Color SourceColor(FxLayer l,float t,float random){
   Vector3 rgb=l.gpuColor!=null?l.gpuColor.V(t,random):Vector3.Scale(l.color.V(t,random),l.colorScale.V(t,random));
   float a=l.gpuAlpha!=null?l.gpuAlpha.At(t,random):l.alpha.At(t,random)*l.alphaScale.At(t,random);
   return new Color(rgb.x,rgb.y,rgb.z,a);
  }
  internal static Vector4 SourceDynamic(FxLayer l,float t,float random){return new Vector4(l.dissolve.At(t,random),l.edge.At(t,random),l.panX.At(t,random),l.panY.At(t,random));}
  internal static void Apply(MeshRenderer renderer,MaterialPropertyBlock block,FxLayer l,float t,float random,float clock,bool staff=false){
   Color color=SourceColor(l,t,random);
   block.SetVector("_ParticleColor",new Vector4(color.r,color.g,color.b,color.a));
   block.SetVector("_Dynamic",SourceDynamic(l,t,random));
   // Host-only chroma preservation for the staff's source purple LineLight.
   // Leave warm Main, shadows, projectile and all other skill materials unchanged.
   block.SetFloat("_PreserveChroma",staff&&l.name=="LineLight"?1f:0f);
   block.SetFloat("_Clock",clock);renderer.SetPropertyBlock(block);
  }
  internal static void Release(){
   foreach(var m in materials.Values)DisposeAsset(m);
   foreach(var t in textures.Values)DisposeAsset(t);
   materials.Clear();textures.Clear();if(bundle!=null)bundle.Unload(false);bundle=null;
  }
 }
}
