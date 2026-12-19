using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;
namespace LilyMod {
 internal static class ShieldData{internal const string Id="s2032",Name="单眼的王之盾";internal const int Uses=11;internal const float Cooldown=4.7f;internal static string Root=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","spirits",Id);}
 [DefaultExecutionOrder(80)] internal sealed class ShieldCombat:MonoBehaviour{
  SourceSpiritActor actor;NewSpiritNotifies effects;LilyActor owner;MeshRenderer reference;Vector3 origin,foot;Vector2 velocity;int face,scene,phase;float elapsed,phaseAge,unit;bool active;bool airborne;JObject data;
  readonly HashSet<int> seen=new HashSet<int>();readonly List<Collider2D> contacts=new List<Collider2D>();readonly List<RaycastHit2D> terrain=new List<RaycastHit2D>();ContactFilter2D groundFilter,enemyFilter;
  internal bool Busy=>active;internal bool Airborne=>airborne;internal float Age=>elapsed;internal string Phase=>phase==3?"ground":phase==0?"jump":phase==1?"fall":"landing";internal SourceSpiritActor Actor=>actor;
  internal int SuccessfulHits{get;private set;}internal int Landings{get;private set;}internal int EffectCues=>effects==null?0:effects.EffectCues;internal int SoundCues=>effects==null?0:effects.SoundCues;
  internal void Warm(){if(actor!=null)return;actor=SourceSpiritActor.Create(gameObject,ShieldData.Id,"s2032_big_knight","s2032_Big_Knight",1);data=JObject.Parse(File.ReadAllText(Path.Combine(ShieldData.Root,"actions.json")));effects=new NewSpiritNotifies(Path.Combine(ShieldData.Root,"notifies.json"),ShieldSourceFx.Create);NewSpiritCascade.MaterialResolver=NewSpiritMaterial.Get;NewSpiritCascade.WarmRenderResources();NewSpiritAudio.Warm();ShieldSourceFx.Warm();groundFilter=new ContactFilter2D();groundFilter.SetLayerMask(1<<8);groundFilter.useTriggers=false;enemyFilter=new ContactFilter2D();enemyFilter.SetLayerMask(1<<11);enemyFilter.useTriggers=true;}
  internal bool Cast(LilyActor lily){
   Warm();if(active||lily==null||!actor.Ready)return false;owner=lily;reference=lily.GetComponentInChildren<MeshRenderer>();bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);face=left^right?(right?1:-1):(lily.SpiritFacing<0?-1:1);scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;unit=lily.SpiritSkeletonUnit/(.2f*1.196f);origin=foot=lily.SpiritSkeletonOrigin;airborne=lily.SpiritAir||lily.SpiritSummonSwimming;phase=airborne?0:3;elapsed=phaseAge=0;active=true;SuccessfulHits=Landings=0;velocity=Vector2.zero;seen.Clear();SpiritSceneContacts.BeginAttack(this);
   string clip=airborne?"attack_B_fall_start":"attack_A_Lv3";actor.BeginSegment(clip,0,actor.ClipDuration(clip),0,true);effects.Begin(actor,face,unit);effects.Select(clip,0,!airborne);actor.Show(clip,0,false,origin,face,owner.SpiritSkeletonUnit,reference,false);nextEnemy.Clear();return true;
  }
  bool Valid()=>owner!=null&&owner.isActiveAndEnabled&&!owner.SpiritSummonDead&&!owner.SpiritSummonSuspended&&!owner.AtRest&&scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
  void LateUpdate(){if(!active)return;if(!Valid()){CancelCast();return;}if(Time.timeScale<=0)return;float dt=Mathf.Max(0,Time.deltaTime);elapsed+=dt;phaseAge+=dt;
   if(phase==3){actor.Show("attack_A_Lv3",Mathf.Min(elapsed,actor.ClipDuration("attack_A_Lv3")),false,origin,face,owner.SpiritSkeletonUnit,reference,true);effects.Tick(elapsed);if(elapsed>=.3f&&elapsed-dt<=.7f)Hit();if(elapsed>=actor.ClipDuration("attack_A_Lv3")){active=false;effects.Cancel(false);actor.Hide(true);}return;}
   if(phase==0){
    actor.Show("attack_B_fall_start",Mathf.Min(actor.ClipDuration("attack_B_fall_start"),phaseAge),false,origin,face,owner.SpiritSkeletonUnit,reference,false);Vector3 desired=origin+actor.RootDisplacement;Vector3 prior=foot;bool landed=Move(desired,phaseAge>.1f);if(dt>0)velocity=(foot-prior)/dt;
    actor.Show("attack_B_fall_start",Mathf.Min(actor.ClipDuration("attack_B_fall_start"),phaseAge),false,foot,face,owner.SpiritSkeletonUnit,reference,false);effects.Tick(phaseAge);
    if(landed){Land();return;}if(phaseAge>=actor.ClipDuration("attack_B_fall_start")){phase=1;phaseAge=0;actor.BeginSegment("attack_B_fall_loop",0,actor.ClipDuration("attack_B_fall_loop"),0,true);effects.Select("attack_B_fall_loop",0,false);}
   }else if(phase==1){
    float step=Mathf.Min(dt,.2f);bool landed=false;
    while(step>0&&!landed){float t=Mathf.Min(step,1f/120f);Vector2 old=velocity;velocity.y-=GerrodAirMotion.Acceleration*unit*t;landed=Move(foot+(Vector3)((old+velocity)*(.5f*t)),true);step-=t;}
    actor.Show("attack_B_fall_loop",phaseAge%actor.ClipDuration("attack_B_fall_loop"),true,foot,face,owner.SpiritSkeletonUnit,reference,false);
    if(landed){Land();return;}if(elapsed>8){CancelCast();return;}
   }else{
    actor.Show("attack_B_landing_Lv3",Mathf.Min(phaseAge,actor.ClipDuration("attack_B_landing_Lv3")),false,foot,face,owner.SpiritSkeletonUnit,reference,false);effects.Tick(phaseAge);
    if(phaseAge-dt<=.4f)Hit();if(phaseAge>=actor.ClipDuration("attack_B_landing_Lv3")){active=false;effects.Cancel(false);actor.Hide(true);}
   }
  }
  bool Move(Vector3 desired,bool landingAllowed){
   Vector2 from=foot,delta=(Vector2)(desired-foot);float radius=25*unit,distance=delta.magnitude;if(distance<.000001f)return false;var direction=delta/distance;
   terrain.Clear();Physics2D.CircleCast(from+Vector2.up*radius,radius,direction,groundFilter,terrain,distance);terrain.Sort((a,b)=>a.distance.CompareTo(b.distance));
   foreach(var h in terrain){if(h.collider==null)continue;float travel=Mathf.Max(0,h.distance-.001f);Vector2 point=from+direction*travel;foot=new Vector3(point.x,point.y,origin.z);
    if(landingAllowed&&delta.y<0&&h.normal.y>.35f){foot.y=h.point.y+.002f;return true;}
    // Retain vertical travel when a side wall blocks the authored horizontal root motion.
    Vector2 rest=delta-direction*travel;rest-=h.normal*Mathf.Min(0,Vector2.Dot(rest,h.normal));if(rest.sqrMagnitude>.000001f){var next=foot+(Vector3)rest;terrain.Clear();Physics2D.CircleCast((Vector2)foot+Vector2.up*radius,radius,rest.normalized,groundFilter,terrain,rest.magnitude);var nearest=terrain.Where(x=>x.collider!=null).OrderBy(x=>x.distance).FirstOrDefault();if(nearest.collider==null)foot=next;else{foot+=(Vector3)(rest.normalized*Mathf.Max(0,nearest.distance-.001f));if(landingAllowed&&rest.y<0&&nearest.normal.y>.35f){foot.y=nearest.point.y+.002f;return true;}}}
    return false;
   }foot=desired;return false;
  }
  void Land(){phase=2;phaseAge=0;velocity=Vector2.zero;Landings++;actor.BeginSegment("attack_B_landing_Lv3",0,actor.ClipDuration("attack_B_landing_Lv3"),0,true);actor.Show("attack_B_landing_Lv3",0,false,foot,face,owner.SpiritSkeletonUnit,reference,false);effects.Select("attack_B_landing_Lv3",0,true);effects.Tick(0);Hit();}
  readonly Dictionary<int,float> nextEnemy=new Dictionary<int,float>();
  void Hit(){
   var entry=airborne?data["attack"]["LandingAbilityEntry"]:data["ground"]["AbilityTimeline"]["Entries"][0]["AbilityDescription"];var offset=entry["Offset"];var p=offset["Translation"];var size=offset["Scale3D"];Vector2 from=actor.Feet+Vector3.up*25*unit;Vector2 center=actor.Feet+new Vector3(face*(float)p["X"],(float)p["Z"],0)*unit;Vector2 volume=new Vector2((float)size["X"],(float)size["Z"])*100*unit;
   SpiritSceneContacts.ContactArea(this,center,volume,0,from);contacts.Clear();Physics2D.OverlapBox(center,volume,0,enemyFilter,contacts);
   foreach(var c in contacts){var e=EleineBolt.ResolveDamageTarget(c);if(e==null||e.isDead||e.IsInvincible||nextEnemy.TryGetValue(e.GetInstanceID(),out var until)&&elapsed<until)continue;terrain.Clear();Physics2D.Linecast(from,c.ClosestPoint(from),groundFilter,terrain);if(terrain.Any(h=>h.collider!=null))continue;nextEnemy[e.GetInstanceID()]=elapsed+.14f;int before=e.hp;string sound=GerrodImpactAudio.TargetKey(e);int damage=SpiritDamage.LevelSixHit((float)entry["AbilityParameters"]["DamageRate"]);e.Hit(new HitInstance{Source=actor.BodyRenderer.gameObject,AttackType=AttackTypes.Spell,DamageDealt=damage,Direction=c.bounds.center.x>foot.x?0:180,Multiplier=1,MagnitudeMultiplier=1});if(e==null||e.hp<before){SuccessfulHits++;PlayerData.instance.AddMPCharge(7);GerrodImpactAudio.Success(sound,true);}}
  }
  internal void CancelCast(){active=false;effects?.Cancel(true);actor?.Hide();if(actor!=null)OriginalSpiritReturnPose.Clear(actor.BodyRenderer);}
  void OnDisable()=>CancelCast();void OnDestroy()=>CancelCast();
 }
}
