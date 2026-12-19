using System;using System.IO;using System.IO.Compression;using System.Collections;using System.Collections.Generic;
using HarmonyLib;using HutongGames.PlayMaker;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 internal static class LilyDeathPresentation {
  internal const float SlowRate=.1f,BeforeFade=4.5f;
  const string FlashMaterial="Death_BallSoftFlash";
  const float FlashEnvelope=3f;
  static readonly Dictionary<string,Material> flashLayers=new Dictionary<string,Material>();
  static Harmony hooks;static GerrodCascade.Library library;static Material feather;static Texture2D featherTexture,featherBloom;static AssetBundle featherBundle;static AudioClip sound;
  static LilyActor owner;static HeroController hero;static GerrodCascade fx;static AudioSource voice;static PlayMakerFSM nativeFsm;
  static readonly Dictionary<Renderer,bool> hidden=new Dictionary<Renderer,bool>();
  static int scene;static float age;static bool lastPaused;static int impactSide;static float impactAt=-100;
  internal static bool Active=>owner!=null;
  internal static float Age=>age;
  internal static int Starts {get;private set;}
  internal static int SuppressedActions {get;private set;}
  internal static string Clip {get;private set;}
  static bool Available=>LilyVitals.Active&&HeroController.SilentInstance!=null&&GameManager.UnsafeInstance!=null&&GameManager.UnsafeInstance.IsGameplayScene();
  internal static void Install(){
   hooks=new Harmony("com.lilymod.death-presentation");
   try{
    Warm();
    hooks.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage",new[]{typeof(GameObject),typeof(GlobalEnums.CollisionSide),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(LilyDeathPresentation),nameof(DamageDirection)));
    hooks.Patch(AccessTools.Method(typeof(HeroController),"Die"),postfix:new HarmonyMethod(typeof(LilyDeathPresentation),nameof(Dying)));
    hooks.Patch(AccessTools.Method(typeof(GameManager),"PlayerDead",new[]{typeof(float)}),postfix:new HarmonyMethod(typeof(LilyDeathPresentation),nameof(WaitForPresentation)));
    foreach(string type in new[]{"HutongGames.PlayMaker.Actions.PlayParticleEmitter","HutongGames.PlayMaker.Actions.FlingObjectsFromGlobalPool","HutongGames.PlayMaker.Actions.SetMeshRenderer","HutongGames.PlayMaker.Actions.AudioPlayerOneShotSingle"})
     hooks.Patch(AccessTools.Method(AccessTools.TypeByName(type),"OnEnter"),prefix:new HarmonyMethod(typeof(LilyDeathPresentation),nameof(NativeVisual)));
    hooks.Patch(AccessTools.Method(AccessTools.TypeByName("HutongGames.PlayMaker.Actions.CreateObject"),"OnEnter"),postfix:new HarmonyMethod(typeof(LilyDeathPresentation),nameof(HideCorpse)));
   }catch(Exception e){hooks.UnpatchSelf();hooks=null;ModLog.Error("EL death presentation initialization failed; native death retained: "+e);}
  }
  static void DamageDirection(HeroController __instance,GlobalEnums.CollisionSide __1){
   if(Available&&__instance==HeroController.SilentInstance&&!__instance.cState.dead){impactSide=(int)__1;impactAt=Time.unscaledTime;}
  }
  static void Dying(HeroController __instance,ref IEnumerator __result){
   if(hooks==null||!Available||__instance!=HeroController.SilentInstance||__instance.cState.dead||__result==null)return;
   string zone=GameManager.UnsafeInstance.GetCurrentMapZone();
   // Dream/godhome have their own return/death FSM and are intentionally native.
   if(zone=="DREAM_WORLD"||zone=="GODS_GLORY")return;
   __result=StartWithNative(__instance,__result);
  }
  static IEnumerator StartWithNative(HeroController h,IEnumerator original){
   bool began=false;
   try{
    if(Available&&!Active&&!h.cState.dead){try{Begin(h);began=true;}catch(Exception e){End();ModLog.Error("EL death presentation failed; native death retained: "+e);}}
    while(original.MoveNext())yield return original.Current;
   }finally{(original as IDisposable)?.Dispose();if(began&&h!=null&&!h.cState.dead)End();}
  }
  static void Begin(HeroController h){
   Warm();owner=LilyActor.Instance;hero=h;scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;age=0;lastPaused=false;
   bool right=h.cState.facingRight,back=Time.unscaledTime-impactAt<.5f&&((right&&impactSide==1)||(!right&&impactSide==2));
   Clip=back?"REACTION/death_oppsite":"REACTION/death";owner.BeginDeathPose(Clip,right?1:-1);
   var body=owner.GetComponent<MeshRenderer>();
   fx=library.Create("PS_Disappear10",owner.DeathParticlePose,body.sortingLayerID,body.sortingOrder+1,Material);
   // Match the shader's UV expansion so the original core stays put and the halo can fade out.
   fx.SetSpriteDisplayScale("mowaSS",FlashEnvelope);
   fx.SetSpriteDisplayScale("hahen",FlashEnvelope);
   fx.SetSpriteDisplayScale("hahen2",FlashEnvelope);
   fx.SetSpriteDisplayScale("hane",2f);
   fx.ClipGround(owner.transform.position,owner.DeathParticlePose.units);
   var prefab=(GameObject)AccessTools.Field(typeof(HeroController),"heroDeathPrefab").GetValue(h);
   nativeFsm=Array.Find(prefab.GetComponentsInChildren<PlayMakerFSM>(true),f=>f.FsmName=="Hero Death Anim");
   if(nativeFsm==null)throw new InvalidOperationException("Original death FSM missing");
   foreach(var r in prefab.GetComponentsInChildren<Renderer>(true))Hide(r);
   voice=owner.gameObject.AddComponent<AudioSource>();voice.playOnAwake=false;voice.clip=sound;ImportedAudioMix.Configure(voice,false);voice.Play();
   Starts++;ModLog.Info("EL death begin clip="+Clip+" sourceSlowRate=.1 realDuration=4.5");
  }
  static bool Matches(FsmStateAction action)=>Active&&nativeFsm!=null&&action.Fsm==nativeFsm.Fsm;
  static bool NativeVisual(FsmStateAction __instance){if(!Matches(__instance))return true;SuppressedActions++;__instance.Finish();return false;}
  static void HideCorpse(FsmStateAction __instance){
   if(!Matches(__instance)||(__instance.State.Name!="Head Left"&&__instance.State.Name!="Head Right"))return;
   var value=AccessTools.Field(__instance.GetType(),"storeObject").GetValue(__instance) as FsmGameObject;
   if(value?.Value!=null)foreach(var r in value.Value.GetComponentsInChildren<Renderer>(true))Hide(r);
  }
  static void Hide(Renderer r){if(r==null)return;if(!hidden.ContainsKey(r))hidden.Add(r,r.forceRenderingOff);r.forceRenderingOff=true;}
  static void WaitForPresentation(ref IEnumerator __result){if(Active&&__result!=null)__result=DelayFirstWait(__result);}
  static IEnumerator DelayFirstWait(IEnumerator original){
   bool first=true;try{while(original.MoveNext()){
    var value=original.Current;
    if(first&&value is WaitForSeconds){first=false;while(Active&&age<BeforeFade)yield return null;}
    else yield return value;
   }}finally{(original as IDisposable)?.Dispose();}
  }
  internal static bool Tick(LilyActor lily){
   if(owner!=lily)return false;
   if(hero==null||!lily.isActiveAndEnabled||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle||(!hero.cState.dead&&PlayerData.instance.health>0)){End();return false;}
   var gm=GameManager.UnsafeInstance;bool paused=gm!=null&&gm.isPaused;
   if(paused!=lastPaused&&voice!=null){if(paused)voice.Pause();else voice.UnPause();lastPaused=paused;}
   // Original death slows the body to .1, but its particle component has a
   // compensating CustomTimeDilation=10. Keep these two clocks separate.
   if(!paused)age+=Time.unscaledDeltaTime;
   lily.SampleDeathPose(age*SlowRate);
   if(fx!=null)fx.Advance(Math.Max(fx.Elapsed,age),lily.DeathParticlePose);
   return true;
  }
  internal static void End(){
   var old=owner;owner=null;hero=null;nativeFsm=null;
   if(fx!=null)fx.Stop(true);fx=null;
   if(voice!=null){voice.Stop();UnityEngine.Object.Destroy(voice);}voice=null;
   foreach(var item in hidden)if(item.Key!=null)item.Key.forceRenderingOff=item.Value;hidden.Clear();
   if(old!=null)old.EndDeathPose();
  }
  static byte[] Read(string name){using(var input=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.DeathAssets."+name)){
   if(input==null)throw new FileNotFoundException(name);using(var gz=new GZipStream(input,CompressionMode.Decompress))using(var output=new MemoryStream()){gz.CopyTo(output);return output.ToArray();}
  }}
  static string DeathParticleJson(string source){
   var json=JObject.Parse(source);
   // Isolate the opening BallSoft burst so its stronger halo does not brighten
   // the other particles that share the same original material.
   foreach(var system in json["systems"])foreach(var emitter in system["emitters"])
    if((string)emitter["name"]=="mowaSS"&&(string)emitter["required"]["material"]=="MI_BallSoft")
     emitter["required"]["material"]=FlashMaterial;
   return json.ToString(Newtonsoft.Json.Formatting.None);
  }
  static void Warm(){
   if(library==null)library=new GerrodCascade.Library(DeathParticleJson(System.Text.Encoding.UTF8.GetString(Read("particles.json.gz"))));
   foreach(string key in new[]{FlashMaterial,"MI_BallSoft","MI_Hahen100","MI_Hahen101","MI_Kirakira","MI_Hane100"})Material(key);
   if(sound==null)using(var r=new BinaryReader(new MemoryStream(Read("player-dead.wav.gz")))){
    r.ReadBytes(12);int channels=0,rate=0;byte[] pcm=null;
    while(r.BaseStream.Position+8<=r.BaseStream.Length){string id=new string(r.ReadChars(4));int size=r.ReadInt32();long next=r.BaseStream.Position+size;
     if(id=="fmt "){if(r.ReadInt16()!=1)throw new InvalidDataException("Death PCM format");channels=r.ReadInt16();rate=r.ReadInt32();r.ReadInt32();r.ReadInt16();if(r.ReadInt16()!=16)throw new InvalidDataException("Death PCM16 expected");}
     if(id=="data")pcm=r.ReadBytes(size);r.BaseStream.Position=next+(size%2);
    }
    var values=new float[pcm.Length/2];for(int i=0;i<values.Length;i++)values[i]=(short)(pcm[i*2]|pcm[i*2+1]<<8)/32768f;
    sound=AudioClip.Create("EL-player-dead",values.Length/channels,channels,rate,false);typeof(AudioClip).GetMethod("SetData",new[]{typeof(float[]),typeof(int)}).Invoke(sound,new object[]{values,0});
   }
  }
  static Material Material(string key){
   if(key==FlashMaterial||key=="MI_Hahen100"||key=="MI_Hahen101"){
    if(flashLayers.TryGetValue(key,out var cached))return cached;
    // Only the burst needs the off-center pivot. The two shard masks keep their own dissolve thresholds.
    bool burst=key==FlashMaterial;
    var layer=new Material(LilyHurtGlow.Material(burst?"Hurt_Burst":key)){
     name=burst?"DeathSource-OpeningFlash":"DeathSource-"+key
    };
    layer.SetFloat("_Expansion",FlashEnvelope);
    layer.SetFloat("_GlowStrength",burst?1.6f:.95f);
    flashLayers.Add(key,layer);
    return layer;
   }
   if(key!="MI_Hane100")return LilyHurtEffects.Material(key);
   if(feather==null){featherTexture=new Texture2D(512,512,TextureFormat.RGBAFloat,true,true){name="ELDeathFeather",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Trilinear};
    featherTexture.LoadRawTextureData(Read("T_Hane_Padded.float.gz"));featherTexture.Apply(false,true);
    if(featherBundle==null)using(var input=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.eldeathfeather"))using(var bytes=new MemoryStream()){input.CopyTo(bytes);featherBundle=AssetBundle.LoadFromMemory(bytes.ToArray());}
    var shader=featherBundle.LoadAsset<Shader>("Assets/ELDeathFeather.shader");if(shader==null||!shader.isSupported)throw new InvalidDataException("Death feather shader unavailable");
    featherBloom=new Texture2D(512,512,TextureFormat.RGBAFloat,false,true){name="ELDeathFeatherBloom",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
    featherBloom.LoadRawTextureData(Read("T_Hane_Bloom.float.gz"));featherBloom.Apply(false,true);
    feather=new Material(shader){name="DeathSource-MI_Hane100",mainTexture=featherTexture};feather.SetTexture("_BloomTex",featherBloom);feather.SetFloat("_BloomStrength",.72f);
   }return feather;
  }
  internal static void Release(){
   End();hooks?.UnpatchSelf();hooks=null;library=null;
   foreach(var layer in flashLayers.Values)if(layer!=null)UnityEngine.Object.Destroy(layer);
   flashLayers.Clear();
   if(feather!=null)UnityEngine.Object.Destroy(feather);
   if(featherTexture!=null)UnityEngine.Object.Destroy(featherTexture);
   if(featherBloom!=null)UnityEngine.Object.Destroy(featherBloom);
   if(featherBundle!=null)featherBundle.Unload(false);
   if(sound!=null)UnityEngine.Object.Destroy(sound);
   feather=null;featherTexture=null;featherBloom=null;featherBundle=null;sound=null;
  }
 }
 public partial class LilyActor {
  bool deathPose;Vector2 deathRoot;Vector3 deathOrigin;float deathFace;
  internal CrowFxPose DeathParticlePose {get{
   var hip=_skeleton.FindBone("Hip");float s=SpiritSkeletonUnit;
   var p=deathOrigin+new Vector3((hip.WorldX-deathRoot.x)*s*deathFace,(hip.WorldY-deathRoot.y-_footDelta)*s,0);
   return new CrowFxPose(p,CrowFxPose.Rotator(0,deathFace<0?90:-90,0),Vector3.one,s/(.2f*1.196f));
  }}
  internal void BeginDeathPose(string clip,int face){
   if(_data.FindAnimation(clip)==null)throw new InvalidDataException(clip);
   InterruptPresentation();CancelKnightCombat();CancelSpiritSummon();RestoreHealing();ResetHostActions();StopLedge("death");StopWallGrab("death");ResetWallVisual();RestoreMovementVisuals();
   SpiritMenu.Instance?.CancelSpiritCast();ReleaseLilyAura();
   deathPose=true;deathOrigin=transform.position;deathFace=-face;
   _state.ClearTracks();_skeleton.SetToSetupPose();var track=_state.SetAnimation(0,clip,false);track.MixDuration=0;track.TrackTime=0;_curAnim=clip;_state.Apply(_skeleton);_skeleton.UpdateWorldTransform();
   deathRoot=new Vector2(_skeleton.RootBone.WorldX,_skeleton.RootBone.WorldY);SampleDeathPose(0);
  }
  internal void SampleDeathPose(float time){
   _state.TimeScale=1;var track=_state.GetCurrent(0);track.TrackTime=Mathf.Min(time,track.Animation.Duration);_faceSign=deathFace;
   _state.Update(0);_state.Apply(_skeleton);_skeleton.UpdateWorldTransform();RebuildMesh();_renderer.enabled=true;
  }
  internal void EndDeathPose(){deathPose=false;_curAnim=null;}
 }
}
