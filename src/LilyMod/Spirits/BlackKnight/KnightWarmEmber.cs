using System;
using System.IO;
using UnityEngine;
namespace LilyMod
{
    // All colour phases of the five sword-Dust curves share the original fragment mask.
    internal static class KnightWarmEmber
    {
        static AssetBundle bundle;
        static Material material;
        static bool tried;
        internal static Material Get(Material original)
        {
            if(tried) return material;
            tried=true;
            try
            {
                using(var src=typeof(KnightWarmEmber).Assembly.GetManifestResourceStream("LilyMod.Assets.elknightwarm"))
                using(var data=new MemoryStream())
                {
                    if(src==null) throw new InvalidDataException("embedded warm shader missing");
                    src.CopyTo(data); bundle=AssetBundle.LoadFromMemory(data.ToArray());
                }
                var shader=bundle!=null ? bundle.LoadAsset<Shader>("assets/knightemberwarm/elknightwarm.shader") : null;
                if(shader==null || !shader.isSupported || original.mainTexture==null) throw new InvalidDataException("warm shader or source mask unavailable");
                material=new Material(shader){name="Knight warm ember face",mainTexture=original.mainTexture};
                material.SetFloat("_Exposure",LilyPlugin.KnightDustExposure);
                material.SetFloat("_Halo",LilyPlugin.KnightDustHalo);
                ModLog.Info("Knight sword embers, continuous colour: "+shader.name);
            }
            catch(Exception e){Release();tried=true;ModLog.Warn("Knight warm embers using original dust: "+e.Message);}
            return material;
        }
        internal static void Release()
        {
            if(material!=null) UnityEngine.Object.Destroy(material);
            material=null; if(bundle!=null) bundle.Unload(true); bundle=null; tried=false;
        }
    }
}
