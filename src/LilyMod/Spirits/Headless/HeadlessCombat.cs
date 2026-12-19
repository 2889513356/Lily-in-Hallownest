using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod{
 internal static class HeadlessData{internal const string Id="s2002",Name="无头骑士";internal const int Uses=12;internal const float Cooldown=4.5f;internal static string Root=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","spirits",Id);}
 [DefaultExecutionOrder(80)]internal sealed class HeadlessCombat:MonoBehaviour{
  internal static HeadlessCombat Current;SourceSpiritActor actor;NewSpiritNotifies effects;LilyActor owner;MeshRenderer reference;JObject data,action;Vector3 origin;float elapsed,attackAge,unit,guardStart;int face,scene;bool active,counter,air;readonly TraversalPhysicsLease lease=new TraversalPhysicsLease();
  readonly List<Collider2D> contacts=new List<Collider2D>();readonly List<RaycastHit2D> walls=new List<RaycastHit2D>();ContactFilter2D terrain,enemies;HashSet<int>[] seen;string clip;
  internal bool Busy=>active;internal bool Guarding=>active&&!counter&&Time.time-guardStart<.5f;internal bool Countering=>active&&counter;internal bool Airborne=>air;internal float Age=>elapsed;internal float AttackAge=>attackAge;internal SourceSpiritActor Actor=>actor;internal LilyActor Owner=>owner;
  internal int Counters{get;private set;}internal int SuccessfulHits{get;private set;}internal int EffectCues=>effects==null?0:effects.EffectCues;
  internal void Warm(){if(actor!=null)return;
   impact = gameObject.AddComponent<GuardImpact>();
   impact.enabled = false;
   actor=SourceSpiritActor.Create(gameObject,HeadlessData.Id,"s2002_knight","s2002_Knight",1.05f,new[]{"_common","_headmeat","_mantle","_shield","s2002_Knight"});data=JObject.Parse(File.ReadAllText(Path.Combine(HeadlessData.Root,"actions.json")));effects=new NewSpiritNotifies(Path.Combine(HeadlessData.Root,"notifies.json"),HeadlessSourceFx.Create);HeadlessSourceFx.Warm();NewSpiritCascade.MaterialResolver=NewSpiritMaterial.Get;NewSpiritCascade.WarmRenderResources();NewSpiritAudio.Warm();terrain=new ContactFilter2D();terrain.SetLayerMask(1<<8);terrain.useTriggers=false;enemies=new ContactFilter2D();enemies.SetLayerMask(1<<11);enemies.useTriggers=true;}
  internal bool Cast(LilyActor lily){Warm();if(active||lily==null||!actor.Ready)return false;owner=lily;reference=lily.GetComponentInChildren<MeshRenderer>();bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);face=left^right?(right?1:-1):(lily.SpiritFacing<0?-1:1);unit=lily.SpiritSkeletonUnit/(.2f*1.196f);air=lily.SpiritAir||lily.SpiritSummonSwimming;origin=lily.SpiritSkeletonOrigin;var offset=Vector3.right*(face*60*unit);walls.Clear();Physics2D.Linecast(origin+Vector3.up*50*unit,origin+offset+Vector3.up*50*unit,terrain,walls);if(walls.Count==0)origin+=offset;
   scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;elapsed=attackAge=0;guardStart=Time.time;active=true;counter=false;Counters=SuccessfulHits=0;Current=this;clip=air?"guard_air":"guard";actor.BeginSegment(clip,0,actor.ClipDuration(clip),0,true);effects.Begin(actor,face,unit);effects.Select(clip,0,false);actor.Show(clip,0,false,origin,face,owner.SpiritSkeletonUnit,reference,false);var hero=HeroController.SilentInstance;if(hero!=null){var rb=hero.GetComponent<Rigidbody2D>();lease.Acquire(rb,RigidbodyConstraints2D.FreezePosition,false);rb.linearVelocity=Vector2.zero;}owner.BeginHeadlessPose(face);NewSpiritAudio.Play("s2002-counter-ready");return true;}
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
   NewSpiritAudio.Play("s2002-counter-success");
   impact.Begin(owner, reference, face, unit);
   return true;
  }

  void StartCounter()
  {
   pendingCounter = false;
   action=(JObject)data[air?"air":"ground"];
   clip=air?"counter_air_Lv3":"counter_Lv3";
   seen=((JArray)action["AbilityTimeline"]["Entries"]).Select(x=>new HashSet<int>()).ToArray();
   actor.BeginSegment(clip,.3f,actor.ClipDuration(clip),0,true);
   effects.Select(clip,.3f,false);
   origin=actor.Feet;
   SpiritSceneContacts.BeginAttack(this);
   DrawCounter(0);
  }
  bool Valid()=>owner!=null&&owner.isActiveAndEnabled&&!owner.SpiritSummonDead&&!owner.SpiritSummonSuspended&&!owner.AtRest&&!owner.SpiritUnavailable&&scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
  static float Integral(float u,JToken curve){u=Mathf.Clamp01(u);float u2=u*u,u3=u2*u,u4=u3*u;float x=(float)curve[0]["Value"],y=(float)curve[1]["Value"],m=(float)curve[0]["LeaveTangent"],n=(float)curve[1]["ArriveTangent"];return x*(.5f*u4-u3+u)+m*(.25f*u4-2f*u3/3+.5f*u2)+y*(-.5f*u4+u3)+n*(.25f*u4-u3/3);}
  Vector3 Movement(float age){float x=0;foreach(var entry in action["MoveTimeline"]["MoveEntries"]){float from=(float)entry["From"],to=(float)entry["To"];if(age<=from)continue;bool easeOut=((string)entry["MoveCurve"]["ObjectName"]).Contains("EaseOut");x+=(float)entry["MoveVelocity"]["X"]*(to-from)*Integral((Mathf.Min(age,to)-from)/(to-from),data[easeOut?"easeOut":"easeIn"]);}return Vector3.right*(face*x*unit);}
  void DrawCounter(float age){Vector3 desired=origin+Movement(age);walls.Clear();Physics2D.Linecast(origin+Vector3.up*40*unit,desired+Vector3.up*40*unit,terrain,walls);if(walls.Count>0){var hit=walls.OrderBy(x=>x.distance).First();desired.x=hit.point.x-face*.05f;}actor.Show(clip,Mathf.Min(.3f+age,actor.ClipDuration(clip)),false,desired,face,owner.SpiritSkeletonUnit,reference,true);}
  void LateUpdate()
  {
   if (!active) return;
   if (!Valid()) { CancelCast(); return; }
   if (Time.timeScale <= 0 || impact.ContactFrame) return;
   if (pendingCounter) StartCounter();
   float dt = Mathf.Max(0, Time.deltaTime);
   elapsed += dt;
   if(!counter){actor.Show(clip,Mathf.Min(elapsed,.5f),false,origin,face,owner.SpiritSkeletonUnit,reference,false);if(Time.time-guardStart>=.5f)Finish(true);return;}
   float previous=attackAge;attackAge+=dt;DrawCounter(attackAge);effects.Tick(.3f+attackAge);var entries=action["AbilityTimeline"]["Entries"];for(int i=0;i<entries.Count();i++)if(attackAge>=(float)entries[i]["From"]&&previous<=(float)entries[i]["To"])Hit(entries[i],seen[i]);if(attackAge>=actor.ClipDuration(clip)-.3f)Finish(true);
  }
  void Hit(JToken entry,HashSet<int> seen){var d=entry["AbilityDescription"];var p=d["Offset"]["Translation"];var s=d["Offset"]["Scale3D"];Vector2 feet=actor.Feet,from=feet+Vector2.up*50*unit;Vector2 center=feet+new Vector2(face*((float?)p?["X"]??0),(float?)p?["Z"]??100)*unit;var size=new Vector2((float?)s?["X"]??1,(float?)s?["Z"]??1)*100*unit;SpiritSceneContacts.ContactArea(this,center,size,0,from);contacts.Clear();Physics2D.OverlapBox(center,size,0,enemies,contacts);foreach(var c in contacts){var e=EleineBolt.ResolveDamageTarget(c);if(e==null||e.isDead||e.IsInvincible||seen.Contains(e.GetInstanceID()))continue;walls.Clear();Physics2D.Linecast(from,c.ClosestPoint(from),terrain,walls);if(walls.Count>0)continue;seen.Add(e.GetInstanceID());int hp=e.hp,damage=SpiritDamage.LevelSixHit((float)d["AbilityParameters"]["DamageRate"]);string sound=GerrodImpactAudio.TargetKey(e);e.Hit(new HitInstance{Source=actor.BodyRenderer.gameObject,AttackType=AttackTypes.Spell,DamageDealt=damage,Direction=c.bounds.center.x>feet.x?0:180,Multiplier=1,MagnitudeMultiplier=1});if(e==null||e.hp<hp){SuccessfulHits++;PlayerData.instance.AddMPCharge(15);GerrodImpactAudio.Success(sound,true);}}}
  void Finish(bool natural){
   pendingCounter = false;
   if (impact != null) impact.Cancel();
   active=false;lease.Release();if(Current==this)Current=null;owner?.EndHeadlessPose();effects?.Cancel(!natural);actor?.Hide(natural);}
  internal void CancelCast(){Finish(false);if(actor!=null)OriginalSpiritReturnPose.Clear(actor.BodyRenderer);}
  void OnDisable()=>CancelCast();void OnDestroy()=>CancelCast();
 }
}
