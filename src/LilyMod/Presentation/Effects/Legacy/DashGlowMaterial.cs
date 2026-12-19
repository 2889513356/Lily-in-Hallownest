using System;
using System.IO;
using UnityEngine;
namespace LilyMod {
 internal static class DashGlowMaterial {
  static AssetBundle bundle;
  internal static Material Create(Texture texture,bool feather) {
   string path=Path.Combine(Path.GetDirectoryName(typeof(DashGlowMaterial).Assembly.Location),"eldashglow");
   if(bundle==null)bundle=AssetBundle.LoadFromFile(path);
   var shader=bundle!=null?bundle.LoadAsset<Shader>("Assets/Effects/ELDashGlow.shader"):null;
   if(shader==null||!shader.isSupported)throw new InvalidOperationException("EL dash glow shader unavailable");
   var m=new Material(shader){name=feather?"DashWhiteFeather":"DashSourceHDRSpark",mainTexture=texture};
   // Display/bloom fit for HK, not decoded UE postprocess values.
   // Keep source curves intact: spark RGB peaks reach ~600 before this mapping.
   m.SetFloat("_Exposure",feather?4f:.025f);
   m.SetFloat("_Bloom",feather?.50f:.40f);
   m.SetFloat("_Feather",feather?1f:0f);
   ModLog.Info("Dash source silhouette + float HDR/soft glow: "+m.name+" (host bloom approximation)");
   return m;
  }
  internal static void Release(){if(bundle!=null)bundle.Unload(false);bundle=null;}
 }
}
