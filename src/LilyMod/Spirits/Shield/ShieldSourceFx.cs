using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 internal static class ShieldSourceFx {
  static NewSpiritCascade.Library library;static AssetBundle bundle;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  internal static void Warm(){
   if(library!=null)return;
   var data=JObject.Parse(File.ReadAllText(Path.Combine(NewSpiritMaterial.Root,"spirits-fx.json")));
   var selected=new JArray(data["systems"].Where(s=>(string)s["name"]=="PS_S2032_A_Lv1"||(string)s["name"]=="PS_S5070_Attack_Air_Sp_02").Select(s=>s.DeepClone()));
   if(selected.Count!=2)throw new InvalidDataException("Shield source systems missing");
   foreach(var e in selected.SelectMany(s=>s["emitters"])) {
    string key=(string)e["required"]["material"];
    if(key=="MI_Impact01"&&((string)e["name"]).StartsWith("Red"))e["required"]["material"]="Shield_RedImpact";
    else if(key=="MI_E2220_C")e["required"]["material"]="Shield_Flame";
   }
   var next=new NewSpiritCascade.Library(new JObject{["version"]=1,["systems"]=selected}.ToString());next.Warm(Material);library=next;
  }
  internal static NewSpiritCascade Create(string name,CrowFxPose pose,int layer,int order,float late){
   Warm();var fx=library.Create(name,pose,layer,order,late,Material);fx.MaximumStep=1f/60f;
   if(name=="PS_S2032_A_Lv1"){fx.SetSpriteDisplayScale("Red01",1.5f);fx.SetSpriteDisplayScale("Red02",1.5f);}return fx;
  }
  static Material Material(string key){
   if(key!="Shield_RedImpact"&&key!="Shield_Flame")return NewSpiritMaterial.Get(key);
   if(materials.TryGetValue(key,out var found))return found;
   var shader=LoadGlowShader();
   bool flame=key=="Shield_Flame";var source=NewSpiritMaterial.Get(flame?"MI_E2220_C":"MI_Impact01");var m=new Material(shader){name=key};
   m.mainTexture=source.mainTexture;m.SetTexture("_DissolveTex",source.GetTexture("_DissolveTex"));m.SetVector("_BaseColor",source.GetVector("_BaseColor"));m.SetVector("_EdgeColor",source.GetVector("_EdgeColor"));
   m.SetFloat("_Mode",flame?1:0);m.SetFloat("_Expansion",flame?1:1.5f);materials.Add(key,m);return m;
  }
  internal static Shader LoadGlowShader(){
   if(bundle==null)using(var stream=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.elshieldglow")){if(stream==null)throw new InvalidDataException("elshieldglow");using(var bytes=new MemoryStream()){stream.CopyTo(bytes);bundle=AssetBundle.LoadFromMemory(bytes.ToArray());}}
   var shader=bundle.LoadAsset<Shader>("Assets/ELShieldGlow.shader");if(shader==null||!shader.isSupported)throw new InvalidDataException("Shield glow shader unavailable");return shader;
  }
  internal static void Release(){foreach(var m in materials.Values)UnityEngine.Object.Destroy(m);materials.Clear();if(bundle!=null)bundle.Unload(false);bundle=null;library=null;}
 }
}
