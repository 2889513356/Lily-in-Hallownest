using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UnityEngine;

namespace LilyMod {
 // A marker on the actual owned damage-source object, never a name match.
 internal sealed class NewSpiritHitSource : MonoBehaviour {
  internal SourceSpiritActor Actor;internal string Id;
 }
 internal sealed class NewSpiritHitEffects : MonoBehaviour {
  internal sealed class Ticket {internal HealthManager target;internal string skill;internal int hp;internal float unit;internal Vector3 anchor;internal Quaternion rotation;internal MeshRenderer sorting;internal bool replaced;}
  [ThreadStatic] static Ticket current;
  static Harmony hooks;static bool ready,warned;
  static readonly FieldInfo receiverField=AccessTools.Field(typeof(HealthManager),"hitEffectReceiver");
  static readonly HashSet<NewSpiritHitEffects> live=new HashSet<NewSpiritHitEffects>();
  static readonly HashSet<string> bodySkills=new HashSet<string>{"s2002","s2012","s2032","s2072","s2082","s2172",};
  internal static int ReplacedHits{get;private set;}internal static int SuppressedSpellFlashes{get;private set;}internal static int SuppressedBloodCalls{get;private set;}internal static int SuppressedReceiverObjects{get;private set;}internal static int LiquidCues{get;private set;}internal static int SmokeCues{get;private set;}internal static int ProjectileCues{get;private set;}
  internal static int ActiveCount=>live.Count;internal static bool HasHitScope=>current!=null;
  NewSpiritCascade fx;HealthManager target;Vector3 offset,last;Quaternion rotation;float unit,start;int scene;LilyActor lily;
  internal static void Install(){
   if(hooks!=null)return;var h=new Harmony("lily.new-spirit-hit-visuals");
   try{
    h.Patch(AccessTools.Method(typeof(HealthManager),"Hit",new[]{typeof(HitInstance)}),prefix:new HarmonyMethod(typeof(NewSpiritHitEffects),nameof(BeforeHit)){priority=Priority.Last},finalizer:new HarmonyMethod(typeof(NewSpiritHitEffects),nameof(FinishHit)));
    h.Patch(AccessTools.Method(typeof(HealthManager),"TakeDamage",new[]{typeof(HitInstance)}),transpiler:new HarmonyMethod(typeof(NewSpiritHitEffects),nameof(DamageVisuals)));
    var infected=AccessTools.TypeByName("InfectedEnemyEffects");if(infected==null)throw new TypeLoadException("InfectedEnemyEffects");
    h.Patch(AccessTools.Method(infected,"RecieveHitEffect"),transpiler:new HarmonyMethod(typeof(NewSpiritHitEffects),nameof(ReceiverVisuals)));
    hooks=h;
   }catch(Exception e){h.UnpatchSelf();ModLog.Error("New-spirit hit visual hooks unavailable; native visuals retained: "+e);}
  }
  static string Skill(GameObject source){
   if(source==null)return null;
   var mark=source.GetComponent<NewSpiritHitSource>();
   if(mark!=null&&mark.Actor!=null&&mark.Actor.isActiveAndEnabled&&mark.Actor.BodyRenderer!=null&&mark.Actor.BodyRenderer.enabled&&bodySkills.Contains(mark.Id))return mark.Id;
   if(source.GetComponent<ArcherArrow>()!=null)return "s2022";
   if(source.GetComponent<GasCloud>()!=null)return "s2122";
   return null;
  }
  static void BeforeHit(HealthManager __instance,HitInstance __0,out Ticket __state){
   __state=current;current=null;var owner=LilyActor.Instance;
   if(owner==null||!owner.isActiveAndEnabled||!LilyPlugin.AttackFx||owner.SpiritSummonDead||owner.SpiritSummonSuspended||__instance==null||__instance.isDead||__0.DamageDealt<=0||__0.AttackType!=AttackTypes.Spell)return;
   // Other receiver families retain their native presentation until separately reviewed.
   var receiver=receiverField.GetValue(__instance)as Component;
   if(receiver==null||receiver.GetType().Name!="InfectedEnemyEffects")return;
   string skill=Skill(__0.Source);if(skill==null)return;
   try{
    if(!ready){NewSpiritCascade.MaterialResolver=NewSpiritMaterial.Get;NewSpiritCascade.WarmRenderResources();ready=true;}
    var sorting=owner.GetComponentInChildren<MeshRenderer>();if(sorting==null)return;
    var collider=__instance.GetComponent<Collider2D>();Vector3 point=collider!=null?collider.bounds.center:__instance.transform.position;
    // Source ComputeOffset projects From-To onto Y and points the spray toward From.
    float dx=__0.Source.transform.position.x-point.x;if(Mathf.Abs(dx)<.001f)dx=Mathf.Cos(__0.GetActualDirection(__instance.transform)*Mathf.Deg2Rad)>0?-1:1;
    current=new Ticket{target=__instance,skill=skill,hp=__instance.hp,unit=owner.SpiritSkeletonUnit/(.2f*1.196f),anchor=point,rotation=CrowFxPose.Rotator(0,dx>=0?90:-90,0),sorting=sorting};
   }catch(Exception e){if(!warned){warned=true;ModLog.Error("New-spirit hit preparation failed; native visuals retained: "+e);}}
  }
  static Exception FinishHit(Exception __exception,Ticket __state){
   var ticket=current;current=__state;
   if(__exception!=null||ticket==null||!ticket.replaced||ticket.target!=null&&ticket.target.hp>=ticket.hp)return __exception;
   ReplacedHits++;
   try{
    // Mimic explicitly disables its inherited impact emitter.
    if(ticket.skill=="s2072")return __exception;
    Create(ticket,ticket.skill=="s2122"?"PS_ComSmoke":"PS_Liquid02",true);
    if(ticket.skill=="s2122")SmokeCues++;else LiquidCues++;
    if(ticket.skill=="s2022"){Create(ticket,"PS_Hit_Sp_Projectile_01",false);ProjectileCues++;}
   }catch(Exception e){ModLog.Error("Original new-spirit impact rendering failed: "+e);}
   return __exception;
  }
  static bool Replacing(HealthManager target){return current!=null&&current.target==target;}
  static bool SkipSpellFlash(HealthManager target){if(!Replacing(target))return false;current.replaced=true;SuppressedSpellFlashes++;return true;}
  static bool ReplaceReceiver(Component receiver){return current!=null&&receiver!=null&&receiver.GetComponent<HealthManager>()==current.target;}
  static GameObject ReceiverSpawn2(GameObject prefab,Vector3 position,Component receiver){if(ReplaceReceiver(receiver)){current.replaced=true;SuppressedReceiverObjects++;return null;}return prefab.Spawn(position);}
  static GameObject ReceiverSpawn3(GameObject prefab,Vector3 position,Quaternion rotation,Component receiver){if(ReplaceReceiver(receiver)){current.replaced=true;SuppressedReceiverObjects++;return null;}return prefab.Spawn(position,rotation);}
  static void ReceiverBlood(GlobalPrefabDefaults defaults,Vector3 position,short min,short max,float speedMin,float speedMax,float angleMin,float angleMax,Color? color,Component receiver){
   if(ReplaceReceiver(receiver)){current.replaced=true;SuppressedBloodCalls++;return;}defaults.SpawnBlood(position,min,max,speedMin,speedMax,angleMin,angleMax,color);
  }
  static IEnumerable<CodeInstruction> DamageVisuals(IEnumerable<CodeInstruction> instructions){
   var code=instructions.ToList();var field=AccessTools.Field(typeof(HealthManager),"fireballHitPrefab");int at=code.FindIndex(x=>x.opcode==OpCodes.Ldfld&&Equals(x.operand,field));
   if(at<1||code[at-1].opcode!=OpCodes.Ldarg_0)throw new InvalidOperationException("Native spell visual block differs");
   var branch=code.Skip(at).First(x=>x.opcode==OpCodes.Br||x.opcode==OpCodes.Br_S);var labels=code[at-1].labels.ToArray();code[at-1].labels.Clear();
   var start=new CodeInstruction(OpCodes.Ldarg_0);start.labels.AddRange(labels);
   code.InsertRange(at-1,new[]{start,new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(NewSpiritHitEffects),nameof(SkipSpellFlash))),new CodeInstruction(OpCodes.Brtrue,branch.operand)});
   return code;
  }
  static IEnumerable<CodeInstruction> ReceiverVisuals(IEnumerable<CodeInstruction> instructions){
   int spawned=0,blood=0;
   foreach(var x in instructions){
    if(x.operand is MethodInfo m){
     string helper=null;
     if(m.DeclaringType==typeof(ObjectPoolExtensions)&&m.Name=="Spawn"){
      var p=m.GetParameters();if(p.Length==2&&p[1].ParameterType==typeof(Vector3))helper=nameof(ReceiverSpawn2);else if(p.Length==3&&p[1].ParameterType==typeof(Vector3)&&p[2].ParameterType==typeof(Quaternion))helper=nameof(ReceiverSpawn3);
      if(helper!=null)spawned++;
     }else if(m.DeclaringType==typeof(GlobalPrefabDefaults)&&m.Name=="SpawnBlood"){helper=nameof(ReceiverBlood);blood++;}
     if(helper!=null){var self=new CodeInstruction(OpCodes.Ldarg_0);self.labels.AddRange(x.labels);x.labels.Clear();yield return self;yield return new CodeInstruction(OpCodes.Call,AccessTools.Method(typeof(NewSpiritHitEffects),helper));continue;}
    }
    yield return x;
   }
   if(spawned!=5||blood!=7)throw new InvalidOperationException("Native infected visual path differs: "+spawned+"/"+blood);
  }
  static void Create(Ticket t,string system,bool attach){
   var go=new GameObject("EL_NewSpiritImpact-"+system);var c=go.AddComponent<NewSpiritHitEffects>();c.target=attach?t.target:null;c.lily=LilyActor.Instance;c.unit=t.unit;c.rotation=t.rotation;c.last=t.anchor;c.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   c.last.z=t.sorting.transform.position.z;if(c.target!=null)c.offset=c.last-c.target.transform.position;
   try{c.fx=NewSpiritCascade.Create(system,c.Pose(),null,t.sorting.sortingLayerID,t.sorting.sortingOrder+2,0,false);c.fx.ClipGround(t.anchor,t.unit);c.start=Time.time;live.Add(c);}catch{Destroy(go);throw;}
  }
  CrowFxPose Pose(){if(target!=null)last=target.transform.position+offset;return new CrowFxPose(last,rotation,Vector3.one,unit);}
  void LateUpdate(){if(fx==null){Clear();return;}if(lily==null||!lily.isActiveAndEnabled||!LilyPlugin.AttackFx||lily.SpiritSummonDead||lily.SpiritSummonSuspended||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){Clear();return;}fx.Advance(Math.Max(fx.Elapsed,Time.time-start),Pose());}
  void Clear(){live.Remove(this);if(fx!=null){fx.Stop(true);fx=null;}Destroy(gameObject);}
  void OnDestroy(){live.Remove(this);if(fx!=null)fx.Stop(true);}
  internal static void Release(){foreach(var x in live.ToArray())if(x!=null)x.Clear();hooks?.UnpatchSelf();hooks=null;ready=false;current=null;}
 }
}
