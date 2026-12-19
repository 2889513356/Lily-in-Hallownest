using System;using System.Collections.Generic;using System.IO;using System.Linq;using Newtonsoft.Json.Linq;using UnityEngine;using UnityEngine.SceneManagement;
namespace LilyMod {
 internal static class SiegridData {
  internal const string Id="s5010",DisplayName="守护者西丽德";
  internal const int Uses=13;internal const float Cooldown=4.5f,SkeletonRatio=1.04f/1.196f;
 }
 [DefaultExecutionOrder(80)]
 internal sealed class SiegridCombat:MonoBehaviour {
  sealed class Segment {internal string Clip;internal float Start,End,From,Blend;internal float Duration=>End-Start;}
  sealed class Window {internal float From,To,Rate,X,Y,SX,SY,Angle;internal readonly HashSet<int> Seen=new HashSet<int>();}
  Segment[] ground,air,segments;Window[] groundHits,airHits,windows;
  SiegridActor actor;SiegridEffects effects;LilyActor owner;MeshRenderer reference;
  Vector3 origin;float unit,elapsed,previous;int face,segment,scene;bool active,airborne;
  ContactFilter2D filter=new ContactFilter2D();readonly List<Collider2D> contacts=new List<Collider2D>();
  internal bool Busy=>active;internal bool Airborne=>airborne;internal float Age=>elapsed;
  internal SiegridActor Actor=>actor;internal int SuccessfulHits{get;private set;}
  internal int SoundCues=>effects==null?0:effects.SoundCues;internal int EffectCues=>effects==null?0:effects.EffectCues;
  internal string CurrentClip=>actor==null?null:actor.CurrentAnimation;
  internal void Warm(){
   if(actor!=null)return;actor=SiegridActor.Create(gameObject);effects=new SiegridEffects();SiegridAudio.Warm();SiegridEffects.Warm();
   var j=JObject.Parse(File.ReadAllText(Path.Combine(SiegridMaterial.Root,"actions.json")));
   ground=Segments(j["ground"],false);air=Segments(j["air"],true);
   groundHits=Windows(j["ground"],null);airHits=Windows(j["air"],j["airGlobalOffset"]);
   filter.SetLayerMask(1<<11);filter.useTriggers=true;
  }
  static Segment[] Segments(JToken j,bool air){float at=0;var list=new List<Segment>();
   foreach(var a in j["Animations"]){string clip=(string)a["AnimationName"];float start=(float)a["StartTime"],end=(float)a["EndTime"];
    if(end<=0)end=air?1.6f:1f;list.Add(new Segment{Clip=clip,Start=start,End=end,From=at,Blend=F(a,"BlendIn")});at+=end-start;}
   return list.ToArray();
  }
  static float F(JToken j,string key,float d=0)=>j?[key]==null?d:(float)j[key];
  static Window[] Windows(JToken j,JToken global){var list=new List<Window>();
   foreach(var e in j["AbilityTimeline"]["Entries"]){var d=e["AbilityDescription"];var o=d["Offset"];var p=o["Translation"];var s=o["Scale3D"];var gp=global?["Translation"];var gs=global?["Scale3D"];
    list.Add(new Window{From=(float)e["From"],To=(float)e["To"],Rate=(float)d["AbilityParameters"]["DamageRate"],X=F(gp,"X")+F(p,"X"),Y=F(gp,"Z")+F(p,"Z"),SX=F(s,"X",1)*F(gs,"X",1),SY=F(s,"Z",1)*F(gs,"Z",1),Angle=global==null?12:0});}
   return list.ToArray();
  }
  internal bool Cast(LilyActor lily){
   Warm();if(active||lily==null||!actor.Ready)return false;owner=lily;reference=lily.GetComponentInChildren<MeshRenderer>();
   bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);face=left^right?(right?1:-1):(lily.SpiritFacing<0?-1:1);
   airborne=lily.SpiritAir||lily.SpiritSummonSwimming;segments=airborne?air:ground;windows=airborne?airHits:groundHits;
   foreach(var w in windows)w.Seen.Clear();unit=lily.SpiritSkeletonUnit/(.2f*1.196f);origin=lily.SpiritSkeletonOrigin;
   // Detached spirit owns this starting point and never changes Lily's velocity.
   Vector3 offset=new Vector3(face*(airborne?20:50)*unit,airborne?20*unit:0,0);
   var wall=Physics2D.Linecast(origin+Vector3.up*50*unit,origin+offset+Vector3.up*50*unit,1<<8);
   if(wall.collider==null)origin+=offset;
   elapsed=previous=0;segment=0;scene=lily.gameObject.scene.handle;SuccessfulHits=0;active=true;
   actor.BeginSegment(segments[0].Clip,segments[0].Start,segments[0].End,0,true);
   effects.Begin(actor,face,unit);effects.Select(segments[0].Clip,segments[0].Start);Draw(0);return true;
  }
  void Draw(float age){var s=segments[segment];actor.Show(s.Clip,Mathf.Min(s.End,s.Start+Mathf.Max(0,age-s.From)),false,origin,face,owner.SpiritSkeletonUnit,reference,!airborne);}
  void LateUpdate(){
   if(!active)return;
   if(owner==null||!owner.isActiveAndEnabled||owner.SpiritSummonDead||owner.SpiritSummonSuspended||owner.AtRest||scene!=owner.gameObject.scene.handle){CancelCast();return;}
   if(Time.timeScale<=0)return;previous=elapsed;elapsed+=Mathf.Max(0,Time.deltaTime);
   while(segment<segments.Length-1&&elapsed>=segments[segment].From+segments[segment].Duration){
    var s=segments[segment];Draw(s.From+s.Duration);effects.Tick(s.End);origin=actor.Feet;
    segment++;var next=segments[segment];actor.BeginSegment(next.Clip,next.Start,next.End,next.Blend,false);effects.Select(next.Clip,next.Start);
   }
   Draw(elapsed);effects.Tick(segments[segment].Start+Mathf.Min(segments[segment].Duration,elapsed-segments[segment].From));
   foreach(var w in windows)if(elapsed>=w.From&&previous<=w.To)Hit(w);
   var last=segments[segments.Length-1];if(elapsed>=last.From+last.Duration){active=false;effects.Detach(false);actor.Hide(true);}
  }
  void Hit(Window w){
   Vector3 feet=actor.Feet;Vector2 center=feet+new Vector3(face*w.X*unit,w.Y*unit,0);contacts.Clear();
   Physics2D.OverlapBox(center,new Vector2(100*w.SX,100*w.SY)*unit,w.Angle*face,filter,contacts);
   foreach(var c in contacts){var enemy=EleineBolt.ResolveDamageTarget(c);if(enemy==null||enemy.isDead||enemy.IsInvincible||PlayerData.instance==null)continue;int id=enemy.GetInstanceID();if(w.Seen.Contains(id))continue;
    Vector2 from=(Vector2)feet+Vector2.up*50*unit;if(Physics2D.Linecast(from,c.ClosestPoint(from),1<<8).collider!=null)continue;w.Seen.Add(id);
    int before=enemy.hp;int damage=SpiritDamage.LevelSixHit(w.Rate);
    string sound=GerrodImpactAudio.TargetKey(enemy);enemy.Hit(new HitInstance{Source=actor.BodyRenderer.gameObject,AttackType=AttackTypes.Spell,DamageDealt=damage,Direction=c.bounds.center.x>=feet.x?0:180,Multiplier=1,MagnitudeMultiplier=1});
    if(enemy==null||enemy.hp<before){SuccessfulHits++;PlayerData.instance.AddMPCharge(8);GerrodImpactAudio.Success(sound,false);}
   }
  }
  internal void CancelCast(){active=false;effects?.Detach(true);actor?.Hide();if(actor!=null)OriginalSpiritReturnPose.Clear(actor.BodyRenderer);}
  void OnDisable(){CancelCast();}void OnDestroy(){CancelCast();}
 }
}
