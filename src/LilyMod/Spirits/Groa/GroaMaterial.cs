using System;using System.IO;using System.Collections.Generic;using Newtonsoft.Json;using UnityEngine;
namespace LilyMod {
 internal static class GroaMaterial {
  sealed class Spec {public string key,file,sha256;public int width,height,mipCount;}
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  static string Root=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","groa","fx");
  static Spec[] specs;
  internal static Material Get(string key){
   if(materials.TryGetValue(key,out var ready))return ready;
   string texture=key=="MI_Ring"?"t_ring":key=="MI_Wind"?"t_wind01":key=="MI_Hahen102"?"t_hahen_g":key=="MI_Liquid"?"t_liquid":null;
   if(texture==null)throw new InvalidDataException("Unknown Groa material "+key);
   // Same source M_ColorMask / M_Grayscale_Suv1 kernels and MI blend modes.
   // Clone templates so Groa never changes or releases a Crow-owned material.
   var material=new Material(WesternMerchantNativeMaterial.Get(key=="MI_Wind"?"MI_Hahen102":key));
   try{material.name="GroaOriginal-"+key;material.SetTexture("_MainTex",Load(texture));
    if(key=="MI_Wind")material.SetInt("_Cull",0);
    material.SetFloat("_SourceUnitsPerWorldUnit",50f);materials.Add(key,material);return material;
   }catch{UnityEngine.Object.Destroy(material);throw;}
  }
  static Texture2D Load(string key){
   if(textures.TryGetValue(key,out var ready))return ready;
   if(specs==null)specs=JsonConvert.DeserializeObject<Spec[]>(File.ReadAllText(Path.Combine(Root,"textures.json")));
   var spec=Array.Find(specs,s=>s.key==key);if(spec==null)throw new InvalidDataException(key);
   byte[] bytes=File.ReadAllBytes(Path.Combine(Root,spec.file));
   using(var hash=System.Security.Cryptography.SHA256.Create())if(BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-","")!=spec.sha256)throw new InvalidDataException("Groa texture hash "+key);
   var tex=new Texture2D(spec.width,spec.height,TextureFormat.R8,spec.mipCount,true);
   try{tex.LoadRawTextureData(bytes);tex.name="Groa-"+key;tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Trilinear;tex.Apply(false,true);textures.Add(key,tex);return tex;}
   catch{UnityEngine.Object.Destroy(tex);throw;}
  }
  internal static void Release(){foreach(var m in materials.Values)UnityEngine.Object.Destroy(m);foreach(var t in textures.Values)UnityEngine.Object.Destroy(t);materials.Clear();textures.Clear();specs=null;}
 }
}
