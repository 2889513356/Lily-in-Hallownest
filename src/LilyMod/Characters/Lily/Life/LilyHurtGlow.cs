using System;using System.IO;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 // Private display materials for PS_Damage10. Death and other skills keep the
 // existing LilyHurtEffects.Material resolver, including its original shaders.
 internal static class LilyHurtGlow {
  static AssetBundle bundle;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  internal static string LibraryJson(string source){
   var json=JObject.Parse(source);
   // CPU burst has a different pivot from the GPU dust which shares BallSoft.
   // Only its material alias changes; all simulation parameters stay authored.
   foreach(var system in json["systems"])foreach(var e in system["emitters"])
    if(e["name"].Value<string>()=="mowaSS")e["required"]["material"]="Hurt_Burst";
   return json.ToString(Newtonsoft.Json.Formatting.None);
  }
  internal static void Configure(GerrodCascade fx){
   foreach(var name in new[]{"mowaSS","dust","hahen","hahen2","kirakira"})fx.SetSpriteDisplayScale(name,3);
  }
  static Texture2D Texture(string name,int size,bool mips=false){
   if(textures.TryGetValue(name,out var t))return t;
   t=new Texture2D(size,size,TextureFormat.RGBAFloat,mips,true){name="HurtGlow-"+name,wrapMode=TextureWrapMode.Clamp,filterMode=mips?FilterMode.Trilinear:FilterMode.Bilinear};
   try{t.LoadRawTextureData(LilyHurtEffects.Read(name));t.Apply(false,true);textures.Add(name,t);return t;}
   catch{UnityEngine.Object.Destroy(t);throw;}
  }
  internal static Material Material(string key){
   if(materials.TryGetValue(key,out var found))return found;
   if(bundle==null)using(var s=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.ellilyhurtglow"))using(var bytes=new MemoryStream()){if(s==null)throw new InvalidDataException("hurt glow bundle");s.CopyTo(bytes);bundle=AssetBundle.LoadFromMemory(bytes.ToArray());}
   var shader=bundle.LoadAsset<Shader>("assets/ellilyhurtglow.shader");if(shader==null||!shader.isSupported)throw new InvalidDataException("hurt glow shader");
   bool shard=key=="MI_Hahen100"||key=="MI_Hahen101",spark=key=="MI_Kirakira";
   string texture=shard?(key=="MI_Hahen100"?"T_Hahen100_A":"T_Hahen101_A"):spark?"T_Kirakira_G":"T_BallSoft_G";
   int size=shard?128:spark?256:64;
   var m=new Material(shader){name="HurtGlow-"+key};
   try{
    m.mainTexture=Texture(texture+".float.gz",size,shard);m.SetTexture("_GlowTex",Texture(texture+".glow.gz",size*3));
    m.SetFloat("_Shard",shard?1:0);m.SetFloat("_GlowStrength",shard?.9f:spark?.65f:.5f);
    m.SetVector("_BaseColor",spark?new Vector4(6,4,.5f,1):Vector4.one);
    m.SetVector("_PivotUV",key=="Hurt_Burst"?new Vector4(.5f,.3f,0,0):new Vector4(.5f,.5f,0,0));
    if(shard){m.SetTexture("_DissolveTex",Texture("T_Hahen100_Dis.float.gz",256,true));m.SetFloat("_AlphaTest",key=="MI_Hahen100"?.06f:.08f);}
    materials.Add(key,m);return m;
   }catch{UnityEngine.Object.Destroy(m);throw;}
  }
  internal static void Release(){
   foreach(var m in materials.Values)if(m!=null)UnityEngine.Object.Destroy(m);materials.Clear();
   foreach(var t in textures.Values)if(t!=null)UnityEngine.Object.Destroy(t);textures.Clear();
   if(bundle!=null)bundle.Unload(false);bundle=null;
  }
 }
}
