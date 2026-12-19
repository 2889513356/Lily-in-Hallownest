using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace LilyMod {
 // Extend only existing attack queries; leave their enemy result lists intact.
 internal static class SpiritSceneContacts {
  internal const int GrubBottleLayer = 19;
  static Harmony hooks;
  static readonly Dictionary<MethodBase,int> queryCounts=new Dictionary<MethodBase,int>();
  internal static int PatchedQueries=>queryCounts.Values.Sum();
  sealed class State {internal object Token;internal float Age=-1;internal int Scene;internal readonly HashSet<int> Seen=new HashSet<int>();}
  static ConditionalWeakTable<Component,State> states=new ConditionalWeakTable<Component,State>();
  static readonly Dictionary<string,FieldInfo> fields=new Dictionary<string,FieldInfo>();
  static object Field(Component owner,string name){
   string key=owner.GetType().FullName+"/"+name;
   if(!fields.TryGetValue(key,out var f)){f=AccessTools.Field(owner.GetType(),name);fields[key]=f;}return f?.GetValue(owner);
  }
  static float Number(Component owner,string name,float fallback=0){var x=Field(owner,name);return x==null?fallback:Convert.ToSingle(x);}
  static Vector2 Vector(Component owner,string name,Vector2 fallback){var x=Field(owner,name);return x is Vector3 v?(Vector2)v:x is Vector2 u?u:fallback;}
  internal static void Install(){
   if(hooks!=null)return;hooks=new Harmony("lily.spirit.scene-contacts");
   try {
    foreach(var pair in new[]{new[]{"SilvaCombat","HitWindow"},new[]{"GerrodCombat","Hit"},new[]{"SiegridCombat","Hit"},new[]{"GroaActor","Update"},new[]{"ShadowActor","Damage"},new[]{"EleineBolt","MoveAndCollide"},new[]{"WesternMerchantProjectile","MoveAndCollide"}}){
     var method=AccessTools.DeclaredMethod(typeof(LilyPlugin).Assembly.GetType("LilyMod."+pair[0]),pair[1]);
     if(method==null)throw new MissingMethodException(string.Join(".",pair));
     hooks.Patch(method,transpiler:new HarmonyMethod(typeof(SpiritSceneContacts),nameof(ExtendQuery)));
    }
    hooks.Patch(AccessTools.DeclaredMethod(typeof(SiegridCombat),"Cast"),postfix:new HarmonyMethod(typeof(SpiritSceneContacts),nameof(NewDetachedCast)));
    if(PatchedQueries!=8)throw new InvalidOperationException("Expected eight scoped queries, got "+PatchedQueries);
    ModLog.Info("Spirit scene contacts installed queries="+PatchedQueries);
   }catch(Exception e){hooks.UnpatchSelf();hooks=null;queryCounts.Clear();ModLog.Error("Spirit scene contacts install failed: "+e);}
  }
  internal static void Release(){hooks?.UnpatchSelf();hooks=null;queryCounts.Clear();states=new ConditionalWeakTable<Component,State>();fields.Clear();}
  static void NewDetachedCast(SiegridCombat __instance,bool __result){if(__result)states.Remove(__instance);}
  static IEnumerable<CodeInstruction> ExtendQuery(IEnumerable<CodeInstruction> code,MethodBase __originalMethod){
   int count=0;
   foreach(var ins in code){
    MethodInfo replacement=null;
    if(ins.operand is MethodInfo method&&method.DeclaringType==typeof(Physics2D)){
     string name=method.Name=="OverlapBox"?nameof(Box):method.Name=="OverlapBoxAll"?nameof(BoxAll):method.Name=="CircleCastAll"?nameof(SweepAll):method.Name=="CircleCast"?nameof(Sweep):method.Name=="OverlapCircle"?nameof(Circle):null;
     if(name!=null){var parameters=method.GetParameters().Select(p=>p.ParameterType).Concat(new[]{typeof(Component)}).ToArray();replacement=AccessTools.Method(typeof(SpiritSceneContacts),name,parameters);
      if(replacement==null)throw new MissingMethodException("Unsupported contact query "+method);}
    }
    if(replacement==null){yield return ins;continue;}
    var self=new CodeInstruction(OpCodes.Ldarg_0);self.labels.AddRange(ins.labels);self.blocks.AddRange(ins.blocks);
    yield return self;yield return new CodeInstruction(OpCodes.Call,replacement);count++;
   }
   if(count==0)throw new InvalidOperationException("No attack query found");queryCounts[__originalMethod]=count;
  }
  static ContactFilter2D SceneFilter(){var f=new ContactFilter2D();f.SetLayerMask(~0);f.useTriggers=true;return f;}
  // New projectile implementations call this explicitly; existing eight patched sites stay unchanged.
  internal static void BeginAttack(Component owner){if(owner!=null)states.Remove(owner);}
  internal static void ProjectileCircle(Component owner,Vector2 from,float radius,Vector2 direction,float distance,IEnumerable<RaycastHit2D> originals)=>SceneSweep(owner,from,radius,direction,distance,originals);
  internal static void ContactArea(Component owner,Vector2 center,Vector2 size,float angle,Vector2 from){
   if(!Ready(owner))return;var contacts=new List<Collider2D>();Physics2D.OverlapBox(center,size,angle,SceneFilter(),contacts);
   foreach(var c in contacts)Deliver(owner,c,from,false,Vector2.zero);
  }
  internal static void ProjectileBox(Component owner,Vector2 from,Vector2 size,float angle,Vector2 direction,float distance){
   if(!Ready(owner))return;
   var hits=new List<RaycastHit2D>();Physics2D.BoxCast(from,size,angle,direction,SceneFilter(),hits,distance);
   hits.Sort((a,b)=>a.distance.CompareTo(b.distance));foreach(var h in hits)if(h.collider!=null)Deliver(owner,h.collider,from,true,direction);
  }
  static bool Ready(Component owner){var l=LilyActor.Instance;return owner!=null&&owner.gameObject.activeInHierarchy&&l!=null&&l.isActiveAndEnabled&&!l.AtRest&&!l.SpiritSummonDead&&!l.SpiritSummonSuspended&&Time.timeScale>0;}
  static State Scope(Component owner){
   var s=states.GetValue(owner,key=>new State());object token;float age=0;
   switch(owner.GetType().Name){
    case "SilvaCombat":token=Field(owner,"releaseToken");break;
    case "GerrodCombat":token=Field(owner,"start");break;
    case "SiegridCombat":token=Field(owner,"windows");age=Number(owner,"elapsed");break;
    case "GroaActor":token=Field(owner,"startedFrame");break;
    case "ShadowActor":token=Field(owner,"castEnd");break;
    default:token=owner;break;
   }
   if(s.Scene!=owner.gameObject.scene.handle||!Equals(s.Token,token)||age<s.Age){s.Seen.Clear();s.Token=token;s.Scene=owner.gameObject.scene.handle;}s.Age=age;return s;
  }
  static bool Environmental(Collider2D c,out GameObject target){
   target=null;if(c==null||!c.enabled||!c.gameObject.activeInHierarchy||c.GetComponentInParent<HealthManager>()!=null||c.GetComponentInParent<HeroController>()!=null)return false;
   var t=c.transform;
   for(int depth=0;t!=null&&depth<3;depth++,t=t.parent){
    if(t.GetComponent<Breakable>()!=null||t.GetComponent<BreakablePole>()!=null||t.GetComponent<Grass>()!=null){target=t.gameObject;return true;}
    foreach(var f in t.GetComponents<PlayMakerFSM>()){
     if(!f.isActiveAndEnabled||f.Fsm==null)continue;
     if(f.Fsm.GlobalTransitions.Any(x=>x.EventName=="TAKE DAMAGE")||f.Fsm.States.Any(st=>st.Transitions.Any(x=>x.EventName=="TAKE DAMAGE"))){target=t.gameObject;return true;}
    }
   }return false;
  }
  static bool Clear(Vector2 from,Vector2 to,GameObject target){
   var filter=new ContactFilter2D();filter.SetLayerMask(1<<8);filter.useTriggers=false;
   var walls=new List<RaycastHit2D>();Physics2D.Linecast(from,to,filter,walls);
   foreach(var w in walls)if(w.collider!=null&&w.collider.transform!=target.transform&&!w.collider.transform.IsChildOf(target.transform)&&w.fraction<.999f)return false;return true;
  }
  // Only the bottle's own hitbox counts. Its Grub and Hero Range children are
  // much larger proximity sensors, and other jars also use Bottle Control.
  internal static bool TryHitGrubBottle(Component owner, Collider2D c, Vector2 from) {
   if (c == null || c.gameObject.layer != GrubBottleLayer || !c.isActiveAndEnabled || !Ready(owner) ||
       c.GetComponentInParent<HealthManager>() != null || c.GetComponentInParent<HeroController>() != null) return false;

   foreach (var bottle in c.GetComponents<PlayMakerFSM>()) {
    if (!bottle.isActiveAndEnabled || bottle.Fsm == null || bottle.FsmName != "Bottle Control" ||
        bottle.ActiveStateName != "Idle" || bottle.FsmVariables.FindFsmGameObject("Grub") == null) continue;
    var hit = bottle.Fsm.ActiveState.Transitions.FirstOrDefault(t => t.ToState == "Shatter" &&
        (t.EventName == "NAIL HIT" || t.EventName == "COLLIDE"));
    if (hit == null || !Clear(from, c.ClosestPoint(from), c.gameObject) ||
        !Scope(owner).Seen.Add(c.gameObject.GetInstanceID())) return false;

    // Detached attacks can reach the glass while Lily is outside the nail
    // sensor. Supply range only during this synchronous native transition.
    // The bottle still owns rescue, mimic release, effects and persistence.
    var range = bottle.FsmVariables.FindFsmBool("Hero Range");
    bool extendRange = range != null && !range.Value;
    try {
     if (extendRange) range.Value = true;
     bottle.SendEvent(hit.EventName);
    } finally {
     if (extendRange) range.Value = false;
    }
    return true;
   }
   return false;
  }
  static void Deliver(Component owner,Collider2D c,Vector2 from,bool projectile,Vector2 direction){
   if(TryHitGrubBottle(owner,c,from))return;
   if(!Environmental(c,out var target)||!Clear(from,c.ClosestPoint(from),target))return;
   var scope=Scope(owner);if(!scope.Seen.Add(target.GetInstanceID()))return;
   float angle=projectile?Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg:Number(owner,"face",1)<0?180:0;
   var hit=new HitInstance{Source=owner.gameObject,AttackType=projectile?AttackTypes.Spell:AttackTypes.Nail,DamageDealt=1,Direction=angle,Multiplier=1,MagnitudeMultiplier=1};
   // Same protocol as DamageEnemies.DoDamage, retaining native debris, locks
   // and persistence. Do not force BreakSelf or damage an enemy a second time.
   FSMUtility.SendEventToGameObject(target,"TAKE DAMAGE",false);
   HitTaker.Hit(c.gameObject,hit,3);
   ModLog.Info("Spirit scene contact source="+owner.GetType().Name+" target="+target.name);
  }
  static void SceneBox(Component owner,Vector2 center,Vector2 size,float angle){
   if(!Ready(owner))return;
   try {
    Vector2 from=center;float unit=Number(owner,"unit");string kind=owner.GetType().Name;
    if(kind=="SilvaCombat")from=Vector(owner,"hitAnchor",center)+Vector2.up*Mathf.Min(size.y*.25f,50*unit);
    else if(kind=="GerrodCombat"||kind=="SiegridCombat"){
     var actor=Field(owner,"actor");var p=actor?.GetType().GetProperty("Feet",BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic);
     var feet=p?.GetValue(actor,null);from=feet is Vector3 v?(Vector2)v:center;
     if(kind=="GerrodCombat"&&owner is GerrodCombat g&&g.Current!=null&&!g.Current.FollowHitRoot)from=Vector(owner,"hitAnchor",from);
     from+=Vector2.up*50*unit;
    }else if(kind=="ShadowActor")from=Vector(owner,"origin",center);
    // Groa's blade center may already be inside the bottle's solid child.
    // In that case only the obstructing bottle can receive the contact.
    var origin = kind=="GroaActor" ? Vector(owner,"origin",center) : center;
    bool blocked = kind=="GroaActor" && !Clear(origin,center,owner.gameObject);
    var filter = SceneFilter();
    if (blocked) filter.SetLayerMask(1 << GrubBottleLayer);
    var contacts=new List<Collider2D>();Physics2D.OverlapBox(center,size,angle,filter,contacts);
    foreach (var c in contacts) {
     if (!blocked) Deliver(owner,c,from,false,Vector2.zero);
     else if (c != null && Clear(origin,center,c.gameObject)) TryHitGrubBottle(owner,c,from);
    }
   }catch(Exception e){ModLog.Error("Spirit scene contact failed: "+e);}
  }
  static void SceneSweep(Component owner,Vector2 from,float radius,Vector2 direction,float distance,IEnumerable<RaycastHit2D> originals){
   if(!Ready(owner))return;
   try {
    float limit=distance;
    foreach(var h in originals)if(h.collider!=null&&((h.collider.gameObject.layer==8&&!h.collider.isTrigger)||EleineBolt.ResolveDamageTarget(h.collider)!=null))limit=Mathf.Min(limit,h.distance);
    var hits=new List<RaycastHit2D>();Physics2D.CircleCast(from,radius,direction,SceneFilter(),hits,distance);hits.Sort((a,b)=>a.distance.CompareTo(b.distance));
    foreach(var h in hits)if(h.collider!=null&&h.distance<=limit+.001f)Deliver(owner,h.collider,from,true,direction);
   }catch(Exception e){ModLog.Error("Spirit scene sweep failed: "+e);}
  }
  static int Box(Vector2 center,Vector2 size,float angle,ContactFilter2D filter,List<Collider2D> result,Component owner){int n=Physics2D.OverlapBox(center,size,angle,filter,result);SceneBox(owner,center,size,angle);return n;}
  static Collider2D[] BoxAll(Vector2 center,Vector2 size,float angle,Component owner){var r=Physics2D.OverlapBoxAll(center,size,angle);SceneBox(owner,center,size,angle);return r;}
  static RaycastHit2D[] SweepAll(Vector2 from,float radius,Vector2 dir,float distance,int mask,Component owner){var r=Physics2D.CircleCastAll(from,radius,dir,distance,mask);SceneSweep(owner,from,radius,dir,distance,r);return r;}
  static int Sweep(Vector2 from,float radius,Vector2 dir,ContactFilter2D filter,List<RaycastHit2D> result,float distance,Component owner){int n=Physics2D.CircleCast(from,radius,dir,filter,result,distance);SceneSweep(owner,from,radius,dir,distance,result);return n;}
  static int Circle(Vector2 from,float radius,ContactFilter2D filter,List<Collider2D> result,Component owner){
   int n=Physics2D.OverlapCircle(from,radius,filter,result);if(!Ready(owner))return n;
   try{var contacts=new List<Collider2D>();Physics2D.OverlapCircle(from,radius,SceneFilter(),contacts);foreach(var c in contacts)Deliver(owner,c,from,true,Vector2.right);}catch(Exception e){ModLog.Error("Spirit scene overlap failed: "+e);}return n;
  }
 }
}
