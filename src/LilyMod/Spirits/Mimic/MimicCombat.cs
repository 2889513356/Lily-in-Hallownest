using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod{
 internal static class MimicData{internal const string Id="s2072",Name="隐藏的实验体";internal const int Uses=10;internal const float Cooldown=5;internal static string Root=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","spirits",Id);}
 [DefaultExecutionOrder(80)]internal sealed class MimicCombat:MonoBehaviour{
  internal static MimicCombat Current;SourceSpiritActor actor;NewSpiritNotifies effects;LilyActor owner;MeshRenderer reference;JObject data,action;Vector3 origin,hitCenter;float elapsed,attackAge,unit,guardStart;int face,scene;bool active,counter,air,released,hitSpawned;readonly TraversalPhysicsLease lease=new TraversalPhysicsLease();
  readonly List<Collider2D> contacts=new List<Collider2D>();readonly List<RaycastHit2D> walls=new List<RaycastHit2D>();ContactFilter2D terrain,enemies;readonly HashSet<int> seen=new HashSet<int>();string clip;
  internal bool Busy=>active;internal bool LocksLily=>active&&!released;internal bool Guarding=>active&&!counter&&Time.time-guardStart<.5f;internal bool Countering=>active&&counter;internal bool SuccessProtection=>active&&counter&&attackAge<.5f;internal bool Airborne=>air;internal float Age=>elapsed;internal float AttackAge=>attackAge;internal SourceSpiritActor Actor=>actor;internal LilyActor Owner=>owner;
  NewSpiritCascade warningFx;internal int WarningCues{get;private set;}
  internal int Counters{get;private set;}internal int SuccessfulHits{get;private set;}internal int EffectCues=>effects==null?0:effects.EffectCues;internal int SoundCues=>effects==null?0:effects.SoundCues;
  internal void Warm(){if(actor!=null)return;
   impact = gameObject.AddComponent<GuardImpact>();
   impact.enabled = false;
   actor=SourceSpiritActor.Create(gameObject,MimicData.Id,"s2072_mimic","s2072_Mimic",1,new[]{"_common","s2072_Base_D2","s2072_Mimic"});data=JObject.Parse(File.ReadAllText(Path.Combine(MimicData.Root,"actions.json")));effects=new NewSpiritNotifies(Path.Combine(MimicData.Root,"notifies.json"));NewSpiritCascade.MaterialResolver=NewSpiritMaterial.Get;NewSpiritCascade.WarmRenderResources();NewSpiritAudio.Warm();terrain=new ContactFilter2D();terrain.SetLayerMask(1<<8);terrain.useTriggers=false;enemies=new ContactFilter2D();enemies.SetLayerMask(1<<11);enemies.useTriggers=true;}
  internal bool Cast(LilyActor lily){Warm();if(active||lily==null||!actor.Ready)return false;owner=lily;reference=lily.GetComponentInChildren<MeshRenderer>();bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);face=left^right?(right?1:-1):(lily.SpiritFacing<0?-1:1);unit=lily.SpiritSkeletonUnit/(.2f*1.196f);air=lily.SpiritAir||lily.SpiritSummonSwimming;origin=lily.SpiritSkeletonOrigin;
   scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;elapsed=attackAge=0;guardStart=Time.time;active=true;counter=released=hitSpawned=false;Counters=SuccessfulHits=WarningCues=0;Current=this;clip=air?"attack_C":"attack_A";actor.BeginSegment(clip,0,actor.ClipDuration(clip),0,true);effects.Begin(actor,face,unit);effects.Select(clip,0,false);actor.Show(clip,0,false,origin,face,owner.SpiritSkeletonUnit,reference,false);var hero=HeroController.SilentInstance;if(hero!=null){var rb=hero.GetComponent<Rigidbody2D>();lease.Acquire(rb,RigidbodyConstraints2D.FreezePosition,false);rb.linearVelocity=Vector2.zero;}owner.BeginHeadlessPose(face);NewSpiritAudio.Play("s2072-counter-ready");return true;}
  GuardImpact impact;
  bool pendingCounter;

  internal bool Block()
  {
   if (!Guarding || !Valid()) return false;
   // Claim the block now. The next scaled frame starts the counter.
   counter = true;
   Counters++;
   attackAge = 0;
   pendingCounter = true;
   NewSpiritAudio.Play("s2072-counter-success");
   impact.Begin(owner, reference, face, unit);
   return true;
  }

  void StartCounter()
  {
   pendingCounter = false;
   action=(JObject)data[air?"air":"ground"];
   clip=air?"attack_D_Lv3":"attack_B_Lv3";
   seen.Clear();
   actor.BeginSegment(clip,0,actor.ClipDuration(clip),0,true);
   effects.Select(clip,0,!air);
   origin=actor.Feet;
   SpiritSceneContacts.BeginAttack(this);
   DrawCounter(0);
   BeginWarning();
  }
  void BeginWarning(){if(!LilyPlugin.AttackFx)return;actor.TryBoneWorld("Head",out var head);warningFx=NewSpiritCascade.Create("PS_Gloweye",new CrowFxPose(head,CrowFxPose.Rotator(0,face*90,0),Vector3.one,unit),null,actor.BodyRenderer.sortingLayerID,actor.BodyRenderer.sortingOrder+1,0,false);WarningCues++;}
  bool Valid()=>owner!=null&&owner.isActiveAndEnabled&&!owner.SpiritSummonDead&&!owner.SpiritSummonSuspended&&!owner.AtRest&&scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
  void DrawCounter(float age){actor.Show(clip,Mathf.Min(age,actor.ClipDuration(clip)),false,origin,face,owner.SpiritSkeletonUnit,reference,true);}
  void LateUpdate()
  {
   if (!active) return;
   if (!Valid()) { CancelCast(); return; }
   if (Time.timeScale <= 0 || impact.ContactFrame) return;
   if (pendingCounter) StartCounter();
   float dt = Mathf.Max(0, Time.deltaTime);
   elapsed += dt;
   if(!counter){float duration=actor.ClipDuration(clip);actor.Show(clip,duration>0?elapsed%duration:0,air,origin,face,owner.SpiritSkeletonUnit,reference,false);if(Time.time-guardStart>=.5f)Finish(true);return;}
   float previous=attackAge;attackAge+=dt;DrawCounter(attackAge);effects.Tick(attackAge);if(warningFx!=null){actor.TryBoneWorld("Head",out var head);warningFx.Advance(Math.Max(warningFx.Elapsed,attackAge),new CrowFxPose(head,CrowFxPose.Rotator(0,face*90,0),Vector3.one,unit));if(attackAge>=.35f){warningFx.Stop(false);warningFx=null;}}var entry=action["AbilityTimeline"]["Entries"][0];if(attackAge>=(float)entry["From"]&&previous<=(float)entry["To"])Hit(entry);
   if(!released&&attackAge>=.5f)ReleaseInvoker();
   if(attackAge>=actor.ClipDuration(clip))Finish(true);
  }
  void Hit(JToken entry){
   var d=entry["AbilityDescription"];var p=d["Offset"]["Translation"];var s=d["Offset"]["Scale3D"];
   if(!hitSpawned){if(!actor.TryBoneWorld("Head",out hitCenter))hitCenter=actor.Feet;hitCenter+=new Vector3(face*((float?)p?["X"]??0),(float?)p?["Z"]??0,0)*unit;hitSpawned=true;}
   Vector2 from=actor.Feet+Vector3.up*50*unit;var size=new Vector2((float?)s?["X"]??1,(float?)s?["Z"]??1)*100*unit;
   SpiritSceneContacts.ContactArea(this,hitCenter,size,0,from);contacts.Clear();Physics2D.OverlapBox(hitCenter,size,0,enemies,contacts);
   foreach(var c in contacts){var e=EleineBolt.ResolveDamageTarget(c);if(e==null||e.isDead||e.IsInvincible||seen.Contains(e.GetInstanceID()))continue;walls.Clear();Physics2D.Linecast(from,c.ClosestPoint(from),terrain,walls);if(walls.Any(h=>h.collider!=null))continue;seen.Add(e.GetInstanceID());int hp=e.hp,damage=SpiritDamage.LevelSixHit((float)d["AbilityParameters"]["DamageRate"]);string sound=GerrodImpactAudio.TargetKey(e);e.Hit(new HitInstance{Source=actor.BodyRenderer.gameObject,AttackType=AttackTypes.Spell,DamageDealt=damage,Direction=c.bounds.center.x>actor.Feet.x?0:180,Multiplier=1,MagnitudeMultiplier=1});if(e==null||e.hp<hp){SuccessfulHits++;PlayerData.instance.AddMPCharge(15);GerrodImpactAudio.Success(null,true);}}
  }
  void ReleaseInvoker(){if(released)return;released=true;lease.Release();owner?.EndHeadlessPose();}
  void Finish(bool natural){
   pendingCounter = false;
   if (impact != null) impact.Cancel();
   if(warningFx!=null){warningFx.Stop(true);warningFx=null;}active=false;ReleaseInvoker();if(Current==this)Current=null;effects?.Cancel(!natural);actor?.Hide(natural);}
  internal void CancelCast(){Finish(false);if(actor!=null)OriginalSpiritReturnPose.Clear(actor.BodyRenderer);}
  void OnDisable()=>CancelCast();void OnDestroy()=>CancelCast();
 }
}
