using System;
using System.IO;
using System.Xml.Serialization;
using HarmonyLib;
using UnityEngine;
namespace LilyMod {
 public sealed class LilyVitalSave { public int Version=1; public int Flowers=1; public int Soul=-1; }
 [DefaultExecutionOrder(-11000)]
 public sealed class LilyVitals:MonoBehaviour {
  public static LilyVitals Instance {get;private set;}
  public readonly LilyVitalModel Model=new LilyVitalModel();
  public bool Ready {get;private set;}
  public static bool Active => Instance!=null && Instance.Ready && LilyActor.Instance!=null && LilyActor.Instance.isActiveAndEnabled;
  public bool CanHeal => Ready && PlayerData.instance!=null && !PlayerData.instance.GetBool("equippedCharm_27") && Model.CanHeal(PlayerData.instance.health,PlayerData.instance.CurrentMaxHealth);
  public float SoulGainTime=-100f,FlowerGainTime=-100f,SoulConvertTime=-100f;
  public readonly float[] FlowerTimes={-100f,-100f,-100f,-100f};
  public readonly bool[] FlowerRestored={true,true,true,true};
  PlayerData loadedData;int profile=-1;bool saveBlocked,wasRest,pendingNewGame,nativeLoading;
  Harmony hooks;
  string SavePath => Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"vital-profile-"+profile+".xml");
  void Awake(){
   Instance=this;hooks=new Harmony("com.lilymod.vitals");
   hooks.Patch(AccessTools.Method(typeof(PlayerData),"AddMPCharge",new[]{typeof(int)}),prefix:new HarmonyMethod(typeof(LilyVitals),nameof(GainSoul)));
   hooks.Patch(AccessTools.Method(typeof(GameManager),"StartNewGame",new[]{typeof(bool),typeof(bool)}),prefix:new HarmonyMethod(typeof(LilyVitals),nameof(NewGame)));
   hooks.Patch(AccessTools.Method(typeof(GameManager),"SaveGame",new[]{typeof(Action<bool>)}),prefix:new HarmonyMethod(typeof(LilyVitals),nameof(NativeSave)));
   hooks.Patch(AccessTools.Method(typeof(GameManager),"LoadGame",new[]{typeof(int),typeof(Action<bool>)}),prefix:new HarmonyMethod(typeof(LilyVitals),nameof(NativeLoad)));
   hooks.Patch(AccessTools.Method(typeof(PlayerData),"AddHealth",new[]{typeof(int)}),prefix:new HarmonyMethod(typeof(LilyVitals),nameof(HealBefore)),postfix:new HarmonyMethod(typeof(LilyVitals),nameof(HealAfter)));
   hooks.Patch(AccessTools.Method(typeof(HeroController),"TakeDamage",new[]{typeof(GameObject),typeof(GlobalEnums.CollisionSide),typeof(int),typeof(int)}),prefix:new HarmonyMethod(typeof(LilyVitals),nameof(DamageBefore)),postfix:new HarmonyMethod(typeof(LilyVitals),nameof(DamageAfter)));
   gameObject.AddComponent<LilyVitalHud>();
  }
  static void HealBefore(PlayerData __instance,out int __state){__state=__instance.health;}
  static void HealAfter(PlayerData __instance,int __state){
   var lily=LilyActor.Instance;var gm=GameManager.UnsafeInstance;
   if(!Active||__instance!=PlayerData.instance||__instance.health<=__state||__state<=0||__instance.atBench||gm==null||!gm.IsGameplayScene()||lily.SpiritSummonSuspended||lily.SpiritSummonDead)return;
   LilyVitalHud.Instance?.ShowHealing(__state,__instance.health);
  }
  struct DamageSnapshot {internal PlayerData Data;internal int Health;}
  static int EffectiveHealth(PlayerData pd)=>Math.Max(0,Math.Min(pd.health,pd.CurrentMaxHealth))+Math.Max(0,pd.healthBlue);
  static void DamageBefore(HeroController __instance,out DamageSnapshot __state){
   __state=default;var pd=PlayerData.instance;var lily=LilyActor.Instance;var gm=GameManager.UnsafeInstance;
   if(!Active||pd==null||__instance!=HeroController.SilentInstance||gm==null||!gm.IsGameplayScene()||pd.atBench||lily.SpiritSummonSuspended||lily.SpiritSummonDead)return;
   __state=new DamageSnapshot{Data=pd,Health=EffectiveHealth(pd)};
  }
  static void DamageAfter(DamageSnapshot __state){
   if(__state.Data==null||!ReferenceEquals(__state.Data,PlayerData.instance))return;
   int lost=__state.Health-EffectiveHealth(__state.Data);
   if(lost>0)LilyVitalHud.Instance?.ShowDamage(lost);
  }
  static void NativeSave(){if(Active && GameManager.instance.profileID==Instance.profile)Instance.Save();}
  static void NativeLoad(ref Action<bool> __1){
   var v=Instance;if(v==null)return;v.Ready=false;v.loadedData=null;v.pendingNewGame=false;v.nativeLoading=true;
   var callback=__1;__1=success=>{if(Instance==v){v.Ready=false;v.loadedData=null;v.nativeLoading=!success;}callback?.Invoke(success);};
  }
  static void NewGame(){if(Instance!=null){Instance.pendingNewGame=true;Instance.Ready=false;Instance.loadedData=null;Instance.nativeLoading=false;}}
  void Load(PlayerData pd,int id){
   Ready=false;profile=id;loadedData=pd;saveBlocked=false;wasRest=false;int count=1,savedSoul=-1;
   if(!pendingNewGame && File.Exists(SavePath))try {
    using(var stream=File.OpenRead(SavePath)){var s=(LilyVitalSave)new XmlSerializer(typeof(LilyVitalSave)).Deserialize(stream);if(s.Version!=1 || s.Flowers<0 || s.Flowers>4 || s.Soul< -1 || s.Soul>99)throw new InvalidDataException("Invalid vital save");count=s.Flowers;savedSoul=s.Soul;}
   }catch(Exception e){saveBlocked=true;ModLog.Error("Vital save retained, read failed: "+e.Message);}
   Model.Restore(count,pd.MPReserveMax);
   for(int i=0;i<4;i++){FlowerTimes[i]=-100f;FlowerRestored[i]=i<Model.Flowers;}
   Ready=true;bool reset=pendingNewGame;pendingNewGame=false;
   // Migrate old reserve into the new economy once, without changing upgrades.
   int legacy=savedSoul<0?Math.Max(0,pd.MPReserve):0;pd.MPReserve=0;
   if(savedSoul>=0)pd.MPCharge=savedSoul;
   SoulGainTime=FlowerGainTime=SoulConvertTime=-100f;
   if(legacy>0){int soul=Math.Max(0,pd.MPCharge)+legacy;while(Model.Convert(ref soul)){}pd.MPCharge=Math.Min(99,soul);Save();}
   if(reset)Save();
   ModLog.Info("EL vital profile="+id+" flowers="+Model.Flowers+"/"+Model.Capacity);
  }
  void Update(){
   var pd=PlayerData.instance;var gm=GameManager.instance;
   if(nativeLoading || pd==null || gm==null || !gm.IsGameplayScene() || LilyActor.Instance==null){Ready=false;return;}
   int id=gm.profileID;if(id<1||id>4){Ready=false;return;}
   if(loadedData!=pd || profile!=id || pendingNewGame)Load(pd,id);else Ready=true;
   int oldCapacity=Model.Capacity;Model.SetCapacity(pd.MPReserveMax);if(oldCapacity!=Model.Capacity)Save();
   bool rest=LilyActor.Instance.AtRest;
   if(rest&&!wasRest){int old=Model.Flowers;Model.Refill();MarkGained(old);Save();}wasRest=rest;
   int soul=pd.MPCharge;int count=Model.Flowers;
   if(Model.Convert(ref soul)){pd.MPCharge=soul;SoulConvertTime=Time.time;MarkGained(count);Save();}
  }
  void MarkGained(int old){if(old==Model.Flowers)return;FlowerGainTime=Time.time;for(int i=old;i<Model.Flowers;i++){FlowerTimes[i]=Time.time;FlowerRestored[i]=true;}}
  internal bool ProfileLoaded(PlayerData pd,int id)=>Ready&&ReferenceEquals(loadedData,pd)&&profile==id&&!nativeLoading;
  internal void RefillOnLoad(){
   var pd=PlayerData.instance;Model.SetCapacity(pd.MPReserveMax);Model.Refill();
   pd.maxMP=99;pd.MPCharge=99;pd.MPReserve=0;
   SoulGainTime=FlowerGainTime=SoulConvertTime=-100f;
   for(int i=0;i<4;i++){FlowerTimes[i]=-100f;FlowerRestored[i]=i<Model.Flowers;}
  }
  static bool GainSoul(PlayerData __instance,int __0,ref bool __result){
   var v=Instance;if(!Active || __instance!=PlayerData.instance)return true;
   int before=__instance.MPCharge;int old=v.Model.Flowers;
   int gain=__0;
   // Four filled marks stop collection; only accept enough to finish the last
   // mark, while retaining soul already stored by an earlier save/version.
   if(gain>0 && v.Model.Capacity==LilyVitalModel.MaximumFlowers)
    gain=(int)Math.Min((long)gain,Math.Max(0L,(long)(LilyVitalModel.MaximumFlowers-v.Model.Flowers)*LilyVitalModel.SoulPerFlower-Math.Max(0,before)));
   int soul=(int)Math.Min(int.MaxValue,Math.Max(0L,(long)before+gain));
   if(gain>0)v.SoulGainTime=Time.time;
   while(v.Model.Convert(ref soul)){}
   __instance.MPCharge=Math.Min(99,soul);__instance.MPReserve=0;__instance.maxMP=99;
   v.MarkGained(old);if(old!=v.Model.Flowers){v.SoulConvertTime=Time.time;v.Save();}
   __result=before!=__instance.MPCharge || old!=v.Model.Flowers;return false;
  }
  public bool ConsumeFlower(){
   if(!CanHeal)return false;var pd=PlayerData.instance;
   if(Model.ConsumeForHeal(pd.health,pd.CurrentMaxHealth)<=0)return false;
   FlowerTimes[Model.Flowers]=Time.time;FlowerRestored[Model.Flowers]=false;Save();return true;
  }
  void Save(){
   if(!Ready || saveBlocked || profile<1)return;
   try{string path=SavePath,temp=path+".new";using(var s=File.Create(temp))new XmlSerializer(typeof(LilyVitalSave)).Serialize(s,new LilyVitalSave{Flowers=Model.Flowers,Soul=Math.Max(0,Math.Min(99,PlayerData.instance.MPCharge))});if(File.Exists(path))File.Replace(temp,path,path+".bak");else File.Move(temp,path);}
   catch(Exception e){ModLog.Error("Vital save failed: "+e.Message);}
  }
  void OnDestroy(){hooks?.UnpatchSelf();if(Instance==this)Instance=null;}
 }
}
