using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using UnityEngine.Rendering;
namespace LilyMod
{
    // Independent material instances and texture ownership. Shared shader kernels are
    // candidates for the matching master families; instance pixel parity is unproven.
    internal static class GerrodMaterial
    {
        static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
        static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        static JObject manifest;static AssetBundle bundle;static Shader colorShader;
        internal static string Root=Path.Combine(Path.GetDirectoryName(typeof(GerrodMaterial).Assembly.Location),"skin","gerrod","fx");
        static void Load(){if(manifest!=null)return;var m=JObject.Parse(File.ReadAllText(Path.Combine(Root,"materials.json")));if((int?)m["schemaVersion"]!=1)throw new InvalidDataException("Gerrod material schema");manifest=m;}
        static JToken Spec(string key){Load();return manifest["materials"].Single(x=>(string)x["key"]==key);}
        static float Scalar(JToken s,string key,float fallback)=> (float?)s["parameters"]?[key]?["value"]??fallback;
        static Vector4 Color(JToken s,string key){var v=s["parameters"]?[key]?["value"];return v==null?Vector4.one:new Vector4((float)v["R"],(float)v["G"],(float)v["B"],(float)v["A"]);}
        static string TextureKey(JToken s,string parameter){var n=(string)s["parameters"]?[parameter]?["value"]?["ObjectName"];return n==null?null:n.Split((char)39)[1].ToLowerInvariant();}
        internal static bool Supports(string key)
        {
            var s=Spec(key);string parent=(string)s["parent"]["ObjectName"],blend=(string)s["base"]["BlendMode"]["value"];
            if(key=="MI_Yugami100"&&parent=="Material'M_Yugami100'")return true;
            if(key=="MI_Return"&&blend=="BLEND_Masked")return true;
            if(key=="MI_BallAdd"&&blend=="BLEND_Additive")return true;
            if((parent=="Material'M_Aura'"||parent=="Material'M_Radial'"||parent=="Material'M_ColorMask'")&&(blend=="BLEND_Additive"||blend=="BLEND_Translucent"))return true;
            return blend=="BLEND_Translucent"&&(parent=="Material'M_ColorMask'"||parent=="Material'M_AtkBase'"||parent=="Material'M_RGBA_Suv1'"||parent=="Material'M_Grayscale_Suv1'");
        }
        internal static Material Get(string key)
        {
            if(materials.TryGetValue(key,out var found))return found;
            var s=Spec(key);if(!Supports(key))throw new NotSupportedException("Gerrod original pixel path unresolved: "+key+" "+s["parent"]+" blend="+s["base"]["BlendMode"]["value"]);
            if(key=="MI_Yugami100"){
                var distortion=new Material(LoadShader("Assets/ELGerrodDistortion.shader")){name="GerrodSource-"+key};
                try{distortion.SetTexture("_MainTex",Texture(TextureKey(s,"NormalTex")));distortion.SetFloat("_RadialMask",Scalar(s,"RadialGradientMask",1));distortion.SetVector("_Scroll",new Vector4(Scalar(s,"SpeedX",0),Scalar(s,"SpeedY",.1f),0,0));distortion.SetFloat("_SourceProjectionX",1);materials.Add(key,distortion);return distortion;}catch{UnityEngine.Object.Destroy(distortion);throw;}
            }
            string parent=(string)s["parent"]["ObjectName"];int mode=key=="MI_Return"?7:key=="MI_BallAdd"?8:parent=="Material'M_Aura'"?9:parent=="Material'M_Radial'"?4:parent=="Material'M_ColorMask'"?0:parent=="Material'M_AtkBase'"?1:parent=="Material'M_RGBA_Suv1'"?2:6;
            if(mode==1)foreach(string property in new[]{"DistortionIntensity","NoiseSpeedX","NoiseSpeedY","NoiseRotate","MaskTexRotate","DisolveTexRotate"})if(Scalar(s,property,0)!=0)throw new NotSupportedException("Gerrod kernel requires nonzero "+property);
            if(colorShader==null){
                if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(typeof(GerrodMaterial).Assembly.Location),"elgerrod"));
                if(bundle==null)throw new FileNotFoundException("Gerrod color bundle missing");
                colorShader=bundle.LoadAsset<Shader>("Assets/ELGerrodColor.shader");
                if(colorShader==null||!colorShader.isSupported)throw new InvalidOperationException("Gerrod color shader unsupported");
            }
            var shader=colorShader;
            var m=new Material(shader){name="GerrodSource-"+key};
            try{
                bool additive=(string)s["base"]["BlendMode"]["value"]=="BLEND_Additive",masked=mode==7;
                m.SetFloat("_Mode",mode);m.SetFloat("_IsAdditive",additive?1:0);
                m.SetInt("_SrcBlend",(int)(additive||masked?BlendMode.One:BlendMode.SrcAlpha));
                m.SetInt("_DstBlend",(int)(additive?BlendMode.One:masked?BlendMode.Zero:BlendMode.OneMinusSrcAlpha));
                if(masked)m.SetFloat("_MaskClip",.3333f);
                // Omitted native TwoSided defaults are disclosed in the manifest.
                m.SetInt("_Cull",(bool?)s["base"]["TwoSided"]["value"]==true?(int)CullMode.Off:(int)CullMode.Back);
                string texture=TextureKey(s,(mode==0||mode==7)?"MaskTex_G":mode==1||mode==9?"MaskTex":mode==4?"Tex":mode==2?"RGBA_Tex":"GrayScaleTex");
                if(texture==null&&mode!=8)throw new InvalidDataException("Gerrod source texture binding missing: "+key);
                m.SetTexture("_MainTex",mode==8?Texture2D.whiteTexture:Texture(texture));if(mode==1)m.SetTexture("_DissolveTex",Texture(TextureKey(s,"DisolveTex")));
                if(mode==4){
                    m.SetTexture("_NoiseTex",Texture(TextureKey(s,"NomalNoiseTex")));
                    m.SetVector("_Radial",new Vector4(Scalar(s,"TexRotateSpeed",0),Scalar(s,"TexPanSpeed",.5f),Scalar(s,"TexScaleX",1),Scalar(s,"TexScaleY",1)));
                    m.SetVector("_RadialNoise",new Vector4(Scalar(s,"NoiseRotateSpeed",0),Scalar(s,"NoisePanSpeed",0),Scalar(s,"NoiseStrength",1),0));
                    m.SetVector("_RadialNoiseScale",new Vector4(Scalar(s,"NoiseTexScaleX",1),Scalar(s,"NoiseTexScaleY",1),0,0));
                    m.SetVector("_Mask",new Vector4(Scalar(s,"MaskTileX",1),Scalar(s,"MaskTileY",1),Scalar(s,"MaskSize",5),Scalar(s,"Blur",1)));
                }
                if(mode==9){
                    m.SetTexture("_NoiseTex",Texture(TextureKey(s,"NomalTex")));
                    m.SetVector("_AuraSpeed",new Vector4(Scalar(s,"SpeedX1",.05f),Scalar(s,"SpeedY1",.4f),Scalar(s,"SpeedX2",-.1f),Scalar(s,"SpeedY2",.1f)));
                    m.SetVector("_AuraShape",new Vector4(Scalar(s,"TileX",3),Scalar(s,"TileY",.5f),Scalar(s,"Radius",.2f),Scalar(s,"Hardness",.02f)));
                    m.SetFloat("_AuraDistortion",Scalar(s,"DistortionAmount",2));
                }
                m.SetVector("_BaseColor",Color(s,mode==8?"\u5143\u306e\u8272":"BaseColor"));
                if(mode==8)m.SetFloat("_Density",Scalar(s,"\u8f2a\u90ed\u306e\u30cf\u30fc\u30c9\u3055",2));m.SetVector("_EdgeColor",Color(s,"EdgeColor"));m.SetFloat("_DepthFade",Scalar(s,"DepthFade",10));
                m.SetFloat("_UseSceneDepth",0);m.SetFloat("_SourceUnitsPerWorldUnit",1f/(LilyActor.Instance!=null?LilyActor.Instance.SpiritSkeletonUnit/(.2f*1.196f):.0204f));
                materials.Add(key,m);return m;
            }catch{UnityEngine.Object.Destroy(m);throw;}
        }
        internal static Shader LoadShader(string asset){
            if(bundle==null)bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(typeof(GerrodMaterial).Assembly.Location),"elgerrod"));
            if(bundle==null)throw new FileNotFoundException("Gerrod shader bundle missing");
            var result=bundle.LoadAsset<Shader>(asset);if(result==null||!result.isSupported)throw new InvalidOperationException("Gerrod shader unsupported: "+asset);return result;
        }
        internal static Texture2D LoadAppearanceNoise(){
            LoadShader("Assets/ELSpiritAppearance.shader");
            var noise=bundle.LoadAsset<Texture2D>("Assets/ELSpiritFilter.asset");
            if(noise==null)throw new InvalidDataException("Original spirit appearance noise missing");
            return noise;
        }
        internal static Texture2D LoadReturnTexture(string name){
            LoadShader("Assets/ELSpiritReturn.shader");var tex=bundle.LoadAsset<Texture2D>("Assets/"+name+".asset");
            if(tex==null)throw new InvalidDataException("Original return texture missing: "+name);return tex;
        }
        static Texture2D Texture(string key)
        {
            if(key==null)throw new InvalidDataException("Missing Gerrod texture key");if(textures.TryGetValue(key,out var ready))return ready;
            var s=manifest["textures"].Single(x=>(string)x["key"]==key);string path=Path.GetFullPath(Path.Combine(Root,(string)s["file"]));
            if(!path.StartsWith(Path.GetFullPath(Root).TrimEnd(Path.DirectorySeparatorChar)+Path.DirectorySeparatorChar,StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Gerrod texture path escaped root");
            var bytes=File.ReadAllBytes(path);using(var sha=System.Security.Cryptography.SHA256.Create())if(!BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-","").Equals((string)s["sha256"],StringComparison.OrdinalIgnoreCase))throw new InvalidDataException("Gerrod texture hash: "+key);
            TextureFormat format;switch((string)s["format"]){case "PF_G8":format=TextureFormat.R8;break;case "PF_DXT1":format=TextureFormat.DXT1;break;case "PF_DXT5":format=TextureFormat.DXT5;break;case "PF_B8G8R8A8":format=TextureFormat.BGRA32;break;case "PF_BC5":format=TextureFormat.BC5;break;default:throw new NotSupportedException("Gerrod texture format "+s["format"]);}
            var tex=new Texture2D((int)s["width"],(int)s["height"],format,(int)s["mipCount"],!(bool)s["sRGB"]);
            try{tex.name="GerrodOriginal-"+key;tex.LoadRawTextureData(bytes);tex.wrapMode=TextureWrapMode.Repeat;tex.filterMode=FilterMode.Bilinear;tex.Apply(false,true);textures.Add(key,tex);return tex;}catch{UnityEngine.Object.Destroy(tex);throw;}
        }
        internal static void Release(){GerrodDistortion.Shutdown();foreach(var m in materials.Values)UnityEngine.Object.Destroy(m);foreach(var t in textures.Values)UnityEngine.Object.Destroy(t);materials.Clear();textures.Clear();manifest=null;colorShader=null;if(bundle!=null)bundle.Unload(false);bundle=null;}
    }
}
