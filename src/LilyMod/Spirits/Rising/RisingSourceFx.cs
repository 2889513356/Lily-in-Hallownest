using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 // Private data/materials: the four original systems retain their authored curves.
 internal static class RisingSourceFx {
  static NewSpiritCascade.Library library;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly HashSet<string> systems=new HashSet<string>{"PS_ComSmoke","PS_E5081_C_03","PS_S2172_A","PS_E2220_B"};
  static readonly HashSet<string> glowKeys=new HashSet<string>{"MI_Chew01","MI_Swing01","MI_Swing02","MI_Swing03"};
  internal static void Warm(){
   if(library!=null)return;
   var data=JObject.Parse(File.ReadAllText(Path.Combine(NewSpiritMaterial.Root,"spirits-fx.json")));
   var selected=new JArray(data["systems"].Where(s=>systems.Contains((string)s["name"])).Select(s=>s.DeepClone()));
   if(selected.Count!=4)throw new InvalidDataException("Rising warrior source systems missing");
   foreach(var e in selected.SelectMany(s=>s["emitters"])){
    string key=(string)e["required"]["material"];
    if(glowKeys.Contains(key))e["required"]["material"]="Rising_"+key;
   }
   var next=new NewSpiritCascade.Library(new JObject{["version"]=1,["systems"]=selected}.ToString());next.Warm(Material);library=next;
  }
  internal static NewSpiritCascade Create(string name,CrowFxPose pose,int layer,int order,float late){
   Warm();var fx=library.Create(name,pose,layer,order,0,Material);fx.MaximumStep=1f/60f;
   if(late>0)fx.Advance(late,pose);return fx;
  }
  static Material Material(string key){
   if(!key.StartsWith("Rising_",StringComparison.Ordinal))return NewSpiritMaterial.Get(key);
   if(materials.TryGetValue(key,out var found))return found;
   // Reuse the installed pure color kernel; keep all source materials independent.
   var shader=ShieldSourceFx.LoadGlowShader();
   if(shader==null||!shader.isSupported)throw new InvalidDataException("Rising glow kernel unavailable");
   var source=NewSpiritMaterial.Get(key.Substring(7));var m=new Material(shader){name=key};
   m.mainTexture=source.mainTexture;m.SetTexture("_DissolveTex",source.GetTexture("_DissolveTex"));
   m.SetVector("_BaseColor",source.GetVector("_BaseColor"));m.SetVector("_EdgeColor",source.GetVector("_EdgeColor"));
   m.SetFloat("_Mode",1);m.SetFloat("_Expansion",1);m.SetVector("_PivotUV",new Vector4(.5f,.5f,0,0));
   materials.Add(key,m);return m;
  }
  internal static void Release(){foreach(var m in materials.Values)if(m!=null)UnityEngine.Object.Destroy(m);materials.Clear();library=null;}
 }
}
