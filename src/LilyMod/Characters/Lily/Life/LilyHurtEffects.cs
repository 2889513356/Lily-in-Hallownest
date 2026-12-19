using System;using System.IO;using System.IO.Compression;using System.Collections.Generic;
using HarmonyLib;using HutongGames.PlayMaker;using UnityEngine;
namespace LilyMod {
 internal sealed class LilyHurtEffects:MonoBehaviour {
  sealed class DamageTicket {internal HeroController hero;internal PlayerData data;internal int health;}
  static DamageTicket pending;static Harmony hooks;static GerrodCascade.Library library;static AssetBundle bundle;
  static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
  static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
  static readonly List<LilyHurtEffects> live=new List<LilyHurtEffects>();
  static PlayMakerFSM replacedFsm;static LilyActor replacedLily;static bool warned;
  LilyActor owner;GerrodCascade fx;CrowFxPose pose;float started;int scene;
  internal GerrodCascade Cascade=>fx;
  internal static int SuccessfulHits {get;private set;}
  internal static int SuppressedActions {get;private set;}
  static int Health(PlayerData p)=>Math.Max(0,Math.Min(p.health,p.CurrentMaxHealth))+Math.Max(0,p.healthBlue);
  static bool Eligible=>LilyVitals.Active&&GameManager.UnsafeInstance!=null&&GameManager.UnsafeInstance.IsGameplayScene()&&PlayerData.instance!=null&&!PlayerData.instance.atBench&&!LilyActor.Instance.SpiritSummonDead&&!LilyActor.Instance.SpiritSummonSuspended;
  internal static void Install(){
   hooks=new Harmony("com.lilymod.player-hurt");
   try{
    hooks.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage",new[]{typeof(GameObject),typeof(GlobalEnums.CollisionSide),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(LilyHurtEffects),nameof(BeforeDamage)),finalizer:new HarmonyMethod(typeof(LilyHurtEffects),nameof(FinishDamage)));
    hooks.Patch(AccessTools.Method(typeof(HeroController),"StartRecoil"),prefix:new HarmonyMethod(typeof(LilyHurtEffects),nameof(BeforeRecoil)));
    foreach(string name in new[]{"HutongGames.PlayMaker.Actions.PlayParticleEmitter","HutongGames.PlayMaker.Actions.FlingObjectsFromGlobalPool","HutongGames.PlayMaker.Actions.SpawnObjectFromGlobalPool","SpawnBlood","HutongGames.PlayMaker.Actions.ActivateGameObject","HutongGames.PlayMaker.Actions.SetScale"}){
     var method=AccessTools.Method(AccessTools.TypeByName(name),"OnEnter");if(method==null)throw new MissingMethodException(name,"OnEnter");
     hooks.Patch(method,prefix:new HarmonyMethod(typeof(LilyHurtEffects),nameof(NativeVisual)));
    }
    Warm();
   }catch(Exception e){hooks.UnpatchSelf();hooks=null;ModLog.Error("EL player hurt initialization failed; native effects retained: "+e);}
  }
  static void BeforeDamage(HeroController __instance,out DamageTicket __state){
   __state=pending;pending=Eligible&&__instance==HeroController.SilentInstance?new DamageTicket{hero=__instance,data=PlayerData.instance,health=Health(PlayerData.instance)}:null;
  }
  static void FinishDamage(DamageTicket __state){pending=__state;}
  static void BeforeRecoil(HeroController __instance,bool __1,ref int __2){
   var ticket=pending;
   if(!__1||ticket==null||ticket.hero!=__instance||ticket.data!=PlayerData.instance||ticket.health<=Health(ticket.data)||!Eligible)return;
   replacedFsm=null;replacedLily=null;
   try{
    Create(LilyActor.Instance);
    replacedFsm=(PlayMakerFSM)AccessTools.Field(typeof(HeroController),"damageEffectFSM").GetValue(__instance);replacedLily=LilyActor.Instance;
    // StartRecoil uses this argument solely for its double-hit flash. Actual
    // HP loss has already happened; recoil, invulnerability and FSM still run.
    __2=1;SuccessfulHits++;
   }catch(Exception e){if(!warned){warned=true;ModLog.Error("EL player hurt visual failed; native effects retained: "+e);}}
  }
  static bool NativeVisual(FsmStateAction __instance){
   if(replacedFsm==null||replacedLily!=LilyActor.Instance||!Eligible||__instance.Fsm!=replacedFsm.Fsm)return true;
   string state=__instance.State.Name;if(state!="Gen"&&state!="Blue Effects"&&state!="Leak")return true;
   // Keep the original branching, camera/audio events and focus reminder.
   SuppressedActions++;__instance.Finish();return false;
  }
  static void Create(LilyActor lily){
   Warm();var sorting=lily.GetComponent<MeshRenderer>();if(sorting==null)throw new InvalidOperationException("Lily renderer missing");
   while(live.Count>=4){live[0].Clear();}
   var go=new GameObject("LilyHurt-OriginalDamage10");var c=go.AddComponent<LilyHurtEffects>();c.owner=lily;c.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   float units=lily.SpiritSkeletonUnit/(.2f*1.196f);
   c.pose=new CrowFxPose(lily.SpiritSkeletonOrigin+Vector3.up*(65*units),CrowFxPose.Rotator(0,HeroController.instance.cState.facingRight?90:-90,0),Vector3.one,units);
   try{c.fx=library.Create("PS_Damage10",c.pose,sorting.sortingLayerID,sorting.sortingOrder+1,LilyHurtGlow.Material);LilyHurtGlow.Configure(c.fx);c.fx.ClipGround(lily.transform.position,units);c.started=Time.time-(float)c.fx.Elapsed;live.Add(c);lily.StartHurtTint();}
   catch{Destroy(go);throw;}
  }
  void LateUpdate(){
   if(fx==null){Clear();return;}
   if(owner==null||!owner.isActiveAndEnabled||owner.SpiritSummonDead||owner.SpiritSummonSuspended||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){Clear();return;}
   fx.Advance(Math.Max(fx.Elapsed,Time.time-started),pose);
  }
  void Clear(){live.Remove(this);if(fx!=null){fx.Stop(true);fx=null;}Destroy(gameObject);}
  void OnDestroy(){live.Remove(this);if(fx!=null)fx.Stop(true);}
  internal static byte[] Read(string name){
   using(var input=typeof(LilyHurtEffects).Assembly.GetManifestResourceStream("LilyMod.HurtAssets."+name)){
    if(input==null)throw new FileNotFoundException(name);
    using(var zip=new GZipStream(input,CompressionMode.Decompress))using(var output=new MemoryStream()){zip.CopyTo(output);return output.ToArray();}
   }
  }
  static void Warm(){
   if(library==null)library=new GerrodCascade.Library(LilyHurtGlow.LibraryJson(System.Text.Encoding.UTF8.GetString(Read("particles.json.gz"))));
   foreach(string key in new[]{"MI_BallSoft","MI_Hahen100","MI_Hahen101","MI_Kirakira"})Material(key);
  }
  internal static Material Material(string key){
   if(materials.TryGetValue(key,out var m))return m;bool shard=key=="MI_Hahen100"||key=="MI_Hahen101";
   Shader shader;
   if(shard){
    if(bundle==null)using(var input=typeof(LilyHurtEffects).Assembly.GetManifestResourceStream("LilyMod.ellilyhurt"))using(var output=new MemoryStream()){input.CopyTo(output);bundle=AssetBundle.LoadFromMemory(output.ToArray());}
    shader=bundle.LoadAsset<Shader>("Assets/ELLilyHurt.shader");
   }else shader=GerrodMaterial.LoadShader("Assets/ELGerrodColor.shader");
   if(shader==null||!shader.isSupported)throw new InvalidOperationException("Original hurt shader unavailable");
   m=new Material(shader){name="HurtSource-"+key};
   if(shard){m.mainTexture=Texture(key=="MI_Hahen100"?"T_Hahen100_A":"T_Hahen101_A",128,8);m.SetTexture("_DissolveTex",Texture("T_Hahen100_Dis",256,9));m.SetFloat("_AlphaTest",key=="MI_Hahen100"?.06f:.08f);}
   else{m.mainTexture=Texture(key=="MI_BallSoft"?"T_BallSoft_G":"T_Kirakira_G",key=="MI_BallSoft"?64:256,1);m.SetFloat("_Mode",0);m.SetVector("_BaseColor",key=="MI_Kirakira"?new Vector4(6,4,.5f,1):Vector4.one);m.SetFloat("_IsAdditive",0);m.SetFloat("_UseSceneDepth",0);}
   materials.Add(key,m);return m;
  }
  static Texture2D Texture(string name,int size,int mips){
   if(textures.TryGetValue(name,out var t))return t;
   t=new Texture2D(size,size,TextureFormat.RGBAFloat,mips>1,true){name="HurtSource-"+name,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Repeat};
   try{t.LoadRawTextureData(Read(name+".float.gz"));t.Apply(false,true);textures.Add(name,t);return t;}catch{Destroy(t);throw;}
  }
  internal static void Release(){
   hooks?.UnpatchSelf();hooks=null;pending=null;replacedFsm=null;replacedLily=null;
   while(live.Count>0)live[0].Clear();
   LilyHurtGlow.Release();
   foreach(var m in materials.Values)if(m!=null)Destroy(m);materials.Clear();
   foreach(var t in textures.Values)if(t!=null)Destroy(t);textures.Clear();
   if(bundle!=null)bundle.Unload(false);bundle=null;library=null;
  }
 }
 public partial class LilyActor {
  float hurtTintAt=-100;int hurtTintScene;
  internal void StartHurtTint(){hurtTintAt=Time.time;hurtTintScene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;}
  // Keep Lily's normal body colors during recoil, as requested. The source
  // curve below is retained as reference; its black flash is no longer applied.
  internal Color HurtTint=>Color.white;
  internal static Color SourceHurtTint(float age){
   var a=new Color(.23561937f,.22685792f,.23958333f,1);var b=new Color(.30208334f,.13530818f,.13530818f,1);
   if(age<0||age>=.25034273f)return Color.white;
   if(age<.017000277f)return Color.Lerp(new Color(0,0,0,1),a,age/.017000277f);
   if(age<.0928548f)return Color.Lerp(a,b,(age-.017000277f)/(.0928548f-.017000277f));
   return Color.Lerp(b,Color.white,(age-.0928548f)/(.25034273f-.0928548f));
  }
 }
}
