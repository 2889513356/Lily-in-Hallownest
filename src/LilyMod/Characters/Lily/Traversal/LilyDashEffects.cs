using System;using System.IO;using System.IO.Compression;using System.Collections.Generic;using UnityEngine;
namespace LilyMod {
 [DefaultExecutionOrder(11000)]
 internal sealed class LilyDashEffects:MonoBehaviour {
  static GerrodCascade.Library library;static AssetBundle bundle;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  static readonly List<LilyDashEffects> live=new List<LilyDashEffects>();
  LilyActor owner;GerrodCascade fx;float started,face;int scene;
  internal static int Starts {get;private set;}
  internal GerrodCascade Cascade=>fx;
  CrowFxPose Pose=>new CrowFxPose(owner.SpiritSkeletonOrigin,CrowFxPose.Rotator(0,face>0?90:-90,0),Vector3.one,owner.SpiritSkeletonUnit/(.2f*1.196f));
  internal static LilyDashEffects Create(LilyActor lily){
   LilyDashEffects result=null;
   try{
    if(library==null)library=new GerrodCascade.Library(System.Text.Encoding.UTF8.GetString(Read("LilyMod.DashParticles",true)));
    // At most eight overlapping dodge tails; old tails release all their meshes.
    while(live.Count>=8)live[0].Clear();
    var go=new GameObject("EL-DashSource");go.layer=lily.gameObject.layer;result=go.AddComponent<LilyDashEffects>();
    result.owner=lily;result.face=lily.SpiritFacing;result.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
    var sorting=lily.GetComponent<MeshRenderer>();
    result.fx=library.Create("PS_Dodge10",result.Pose,sorting.sortingLayerID,sorting.sortingOrder+1,Material);
    // User size adjustment: star and halo are 15% smaller; source simulation stays unchanged.
    result.fx.SetSpriteDisplayScale("line1",3);result.fx.SetSpriteDisplayScale("line2",3);result.fx.SetSpriteDisplayScale("hane",2);result.fx.SetSpriteDisplayScale("kirakira",2.55f);
    result.fx.ClipGround(lily.transform.position,lily.SpiritSkeletonUnit/(.2f*1.196f));
    result.started=Time.time-(float)result.fx.Elapsed;live.Add(result);Starts++;return result;
   }catch(Exception e){if(result!=null)result.Clear();ModLog.Warn("EL dash source effects unavailable: "+e);return null;}
  }
  // CA_Dodge uses a fire-and-forget attached system: natural dash completion
  // does not kill its finite .4s emitters or their remaining feather particles.
  void LateUpdate(){
   if(fx==null){Clear();return;}
   if(owner==null||!owner.isActiveAndEnabled||owner.SpiritSummonDead||owner.SpiritSummonSuspended||owner.AtRest||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){Clear();return;}
   fx.Advance(Math.Max(fx.Elapsed,Time.time-started),Pose);
  }
  void Clear(){live.Remove(this);if(fx!=null){fx.Stop(true);fx=null;}Destroy(gameObject);}
  void OnDestroy(){live.Remove(this);if(fx!=null)fx.Stop(true);}
  internal static void Cancel(LilyActor lily){for(int i=live.Count-1;i>=0;i--)if(live[i].owner==lily)live[i].Clear();}
  static byte[] Read(string name,bool compressed){
   using(var stream=typeof(LilyPlugin).Assembly.GetManifestResourceStream(name)){
    if(stream==null)throw new InvalidDataException(name);
    using(var output=new MemoryStream()){if(compressed)using(var zip=new GZipStream(stream,CompressionMode.Decompress))zip.CopyTo(output);else stream.CopyTo(output);return output.ToArray();}
   }
  }
  static Texture2D Texture(string name,int size,bool mips){
   if(textures.TryGetValue(name,out var t))return t;
   t=new Texture2D(size,size,TextureFormat.RGBAFloat,mips,true){name="DashSource-"+name,filterMode=mips?FilterMode.Trilinear:FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp};
   try{t.LoadRawTextureData(Read(name,true));t.Apply(false,true);textures.Add(name,t);return t;}catch{Destroy(t);throw;}
  }
  static Material Material(string key){
   if(materials.TryGetValue(key,out var found))return found;
   if(bundle==null)bundle=AssetBundle.LoadFromMemory(Read("LilyMod.eldashsource",false));
   var shader=bundle.LoadAsset<Shader>("assets/eldashsource.shader");if(shader==null||!shader.isSupported)throw new InvalidDataException("Dash source shader unavailable");
   bool feather=key=="MI_Hane100",star=key=="MI_Kirakira";
   var mat=new Material(shader){name="DashSource-"+key};
   try{
    if(feather){mat.mainTexture=Texture("LilyMod.DeathAssets.T_Hane_Padded.float.gz",512,true);mat.SetTexture("_GlowTex",Texture("LilyMod.DeathAssets.T_Hane_Bloom.float.gz",512,false));}
    else{string tex=star?"T_Kirakira_G":"T_BallSoft_G";int size=star?256:64;mat.mainTexture=Texture("LilyMod.HurtAssets."+tex+".float.gz",size,false);mat.SetTexture("_GlowTex",Texture("LilyMod.HurtAssets."+tex+".glow.gz",size*3,false));}
    mat.SetFloat("_Feather",feather?1:0);mat.SetFloat("_GlowStrength",feather?.6f:star?.65f:.4f);mat.SetVector("_BaseColor",star?new Vector4(6,4,.5f,1):Vector4.one);
    materials.Add(key,mat);return mat;
   }catch{Destroy(mat);throw;}
  }
  internal static void Release(){while(live.Count>0)live[0].Clear();foreach(var m in materials.Values)if(m!=null)Destroy(m);materials.Clear();foreach(var t in textures.Values)if(t!=null)Destroy(t);textures.Clear();if(bundle!=null)bundle.Unload(false);bundle=null;library=null;}
 }
}
