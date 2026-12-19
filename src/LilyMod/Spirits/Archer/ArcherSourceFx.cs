using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 internal static class ArcherSourceFx {
  const string Alias="Archer_Triangle";
  static NewSpiritCascade.Library library;static AssetBundle bundle;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  internal static void Warm(){
   if(library!=null)return;
   var data=JObject.Parse(File.ReadAllText(Path.Combine(NewSpiritMaterial.Root,"spirits-fx.json")));
   var selected=new JArray(data["systems"].Where(s=>(string)s["name"]=="PS_ArrowTrail").Select(s=>s.DeepClone()));
   if(selected.Count!=1)throw new InvalidDataException("Original arrow trail system missing");
   foreach(var e in selected.SelectMany(s=>s["emitters"]))if((string)e["required"]["material"]=="MI_Triangle")e["required"]["material"]=Alias;
   var next=new NewSpiritCascade.Library(new JObject{["version"]=1,["systems"]=selected}.ToString());next.Warm(Material);library=next;
  }
  internal static NewSpiritCascade Create(CrowFxPose pose,Func<CrowFxPose> follow,int layer,int order,float late){
   Warm();var fx=library.CreateFollowing("PS_ArrowTrail",pose,follow,layer,order,0,Material,false);fx.MaximumStep=1f/60f;fx.SetSpriteDisplayScale("ko",2.4f);return fx;
  }
  static Material Material(string key){
   if(key!=Alias)return NewSpiritMaterial.Get(key);
   if(materials.TryGetValue(key,out var found))return found;
   if(bundle==null)using(var stream=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.elarchertrail")){if(stream==null)throw new InvalidDataException("elarchertrail");using(var bytes=new MemoryStream()){stream.CopyTo(bytes);bundle=AssetBundle.LoadFromMemory(bytes.ToArray());}}
   var shader=bundle.LoadAsset<Shader>("Assets/ELArcherTrailGlow.shader");if(shader==null||!shader.isSupported)throw new InvalidDataException("Archer trail glow shader unavailable");
   var source=NewSpiritMaterial.Get("MI_Triangle");var material=new Material(shader){name="ArcherOriginal-TriangleGlow"};
   material.mainTexture=source.mainTexture;material.SetVector("_BaseColor",source.GetVector("_BaseColor"));
   material.SetFloat("_Expansion",2.4f);material.SetFloat("_GlowStrength",4f);materials.Add(key,material);return material;
  }
  internal static void Release(){foreach(var m in materials.Values)if(m!=null)UnityEngine.Object.Destroy(m);materials.Clear();if(bundle!=null)bundle.Unload(false);bundle=null;library=null;}
 }
}
