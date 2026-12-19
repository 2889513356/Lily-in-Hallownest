using System;using System.IO;using System.IO.Compression;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;using UnityEngine.Rendering;
namespace LilyMod{
 internal sealed class ShadowSourceFx:MonoBehaviour{
  static NewSpiritCascade.Library library;static JObject manifest;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  static readonly HashSet<ShadowSourceFx> live=new HashSet<ShadowSourceFx>();
  NewSpiritCascade fx;CrowFxPose pose;float start;int scene;LilyActor lily;
  internal NewSpiritCascade Cascade=>fx;internal static int ActiveCount=>live.Count;
  static byte[] Read(string name){using(var src=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.ShadowSourceAssets."+name+".gz")){if(src==null)throw new FileNotFoundException(name);using(var zip=new GZipStream(src,CompressionMode.Decompress))using(var bytes=new MemoryStream()){zip.CopyTo(bytes);return bytes.ToArray();}}}
  internal static void Warm(){if(library!=null)return;manifest=JObject.Parse(System.Text.Encoding.UTF8.GetString(Read("materials.json")));var parsed=new NewSpiritCascade.Library(System.Text.Encoding.UTF8.GetString(Read("particles.json")));parsed.Warm(Material);library=parsed;}
  static float Scalar(JToken m,string key,float fallback)=>(float?)m["parameters"]?[key]?["value"]??fallback;
  static Vector4 ColorValue(JToken m,string key){var j=m["parameters"]?[key]?["value"];return j==null?Vector4.one:new Vector4((float)j["R"],(float)j["G"],(float)j["B"],(float)j["A"]);}
  static string TexKey(JToken m,string key)=>((string)m["parameters"]?[key]?["value"]?["ObjectName"])?.Split((char)39)[1].ToLowerInvariant();
  static Texture2D Texture(string key){if(textures.TryGetValue(key,out var t))return t;var j=manifest["textures"].Single(x=>(string)x["key"]==key);var bytes=Read(key+".bin");using(var sha=System.Security.Cryptography.SHA256.Create())if(BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","")!=((string)j["sha256"]).ToUpperInvariant())throw new InvalidDataException(key);
   TextureFormat format;switch((string)j["format"]){case "PF_G8":format=TextureFormat.R8;break;case "PF_DXT1":format=TextureFormat.DXT1;break;case "PF_DXT5":format=TextureFormat.DXT5;break;case "PF_BC5":format=TextureFormat.BC5;break;case "PF_B8G8R8A8":format=TextureFormat.BGRA32;break;default:throw new InvalidDataException("Shadow texture format "+j["format"]);}
   t=new Texture2D((int)j["width"],(int)j["height"],format,(int)j["mipCount"],!(bool)j["sRGB"]);try{t.LoadRawTextureData(bytes);t.wrapMode=TextureWrapMode.Repeat;t.filterMode=FilterMode.Bilinear;t.Apply(false,true);t.name="ShadowOriginal-"+key;textures.Add(key,t);return t;}catch{Destroy(t);throw;}
  }
  static Material Material(string key){if(materials.TryGetValue(key,out var m))return m;var j=manifest["materials"].Single(x=>(string)x["key"]==key);bool distortion=key=="MI_Yugami100";
   string parent=(string)j["parent"]["ObjectName"];int mode=parent=="Material'M_AtkBase'"?1:parent=="Material'M_ColorMask'"?0:6;
   m=new Material(GerrodMaterial.LoadShader(distortion?"Assets/ELGerrodDistortion.shader":"Assets/ELGerrodColor.shader")){name="ShadowOriginal-"+key};
   try{if(distortion){m.SetTexture("_MainTex",Texture(TexKey(j,"NormalTex")));m.SetFloat("_RadialMask",Scalar(j,"RadialGradientMask",1));m.SetVector("_Scroll",new Vector4(Scalar(j,"SpeedX",0),Scalar(j,"SpeedY",.1f),0,0));m.SetFloat("_SourceProjectionX",1.65f);}
    else{m.SetFloat("_Mode",mode);m.SetTexture("_MainTex",Texture(TexKey(j,mode==1?"MaskTex":mode==0?"MaskTex_G":"GrayScaleTex")));if(mode==1)m.SetTexture("_DissolveTex",Texture(TexKey(j,"DisolveTex")));m.SetVector("_BaseColor",ColorValue(j,"BaseColor"));m.SetVector("_EdgeColor",ColorValue(j,"EdgeColor"));m.SetFloat("_DepthFade",Scalar(j,"DepthFade",10));m.SetFloat("_UseSceneDepth",0);m.SetInt("_SrcBlend",(int)BlendMode.SrcAlpha);m.SetInt("_DstBlend",(int)BlendMode.OneMinusSrcAlpha);m.SetInt("_Cull",(bool?)j["base"]["TwoSided"]["value"]==true?0:2);}
    materials.Add(key,m);return m;
   }catch{Destroy(m);throw;}
  }
  internal static void Spawn(Vector3 position,float face,float unit,ShadowData.Effect cue,MeshRenderer sorting,float lateness){Warm();var go=new GameObject("EL_ShadowOriginalFX");var c=go.AddComponent<ShadowSourceFx>();c.lily=LilyActor.Instance;c.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   string system=cue.System.Contains("PS_S2182_B")?"PS_S2182_B":"PS_E2130_A_01";
   c.pose=new CrowFxPose(position,CrowFxPose.Rotator(0,face*90,0)*CrowFxPose.Rotator(cue.Pitch,0,0),new Vector3(cue.ScaleX,1,cue.ScaleZ),unit);
   try{c.fx=library.Create(system,c.pose,sorting.sortingLayerID,sorting.sortingOrder+1,Mathf.Max(0,lateness),Material);c.fx.ClipGround(position,unit);c.start=Time.time-(float)c.fx.Elapsed;live.Add(c);}catch{Destroy(go);throw;}
  }
  void LateUpdate(){if(fx==null){Clear();return;}if(lily==null||!lily.isActiveAndEnabled||!LilyPlugin.AttackFx||lily.SpiritSummonDead||lily.SpiritSummonSuspended||lily.AtRest||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){Clear();return;}fx.Advance(Math.Max(fx.Elapsed,Time.time-start),pose);}
  void Clear(){live.Remove(this);if(fx!=null){fx.Stop(true);fx=null;}Destroy(gameObject);}
  void OnDestroy(){live.Remove(this);if(fx!=null)fx.Stop(true);}
  internal static void Release(){foreach(var x in live.ToArray())if(x!=null)x.Clear();foreach(var m in materials.Values)Destroy(m);foreach(var t in textures.Values)Destroy(t);materials.Clear();textures.Clear();library=null;manifest=null;}
 }
}
