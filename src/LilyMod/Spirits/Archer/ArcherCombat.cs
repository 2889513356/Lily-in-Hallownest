using System;using System.IO;using System.Linq;using Newtonsoft.Json.Linq;using UnityEngine;using UnityEngine.SceneManagement;
namespace LilyMod {
 internal static class ArcherData {
  internal const string Id="s2022",Name="堕落的弓兵";internal const int Uses=16;internal const float Cooldown=3.5f;
  internal static string Root=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","spirits",Id);
 }
 [DefaultExecutionOrder(80)] internal sealed class ArcherCombat:MonoBehaviour {
  SourceSpiritActor actor;LilyActor owner;MeshRenderer reference;JObject data;float elapsed,unit;int face,scene;Vector3 origin;bool active,sent,sounded;string clip;
  NewSpiritCascade flash;
  internal bool Busy=>active;internal bool Airborne{get;private set;}internal float Age=>elapsed;internal SourceSpiritActor Actor=>actor;
  internal int LaunchedVolleys{get;private set;}
  internal void Warm(){if(actor!=null)return;actor=SourceSpiritActor.Create(gameObject,ArcherData.Id,"s2022_soldier","s2022_Soldier",1.02f);data=JObject.Parse(File.ReadAllText(Path.Combine(ArcherData.Root,"actions.json")));NewSpiritCascade.MaterialResolver=NewSpiritMaterial.Get;NewSpiritCascade.WarmRenderResources();ArcherArrow.Warm();NewSpiritAudio.Warm();}
  internal bool Cast(LilyActor lily){
   Warm();if(active||lily==null||!actor.Ready)return false;owner=lily;reference=lily.GetComponentInChildren<MeshRenderer>();
   bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);face=left^right?(right?1:-1):(lily.SpiritFacing<0?-1:1);
   Airborne=lily.SpiritAir||lily.SpiritSummonSwimming;clip=Airborne?"attack_B":"attack_A";unit=lily.SpiritSkeletonUnit/(.2f*1.196f);origin=lily.SpiritSkeletonOrigin;
   var offset=Vector3.right*(face*30*unit);if(Physics2D.Linecast(origin+Vector3.up*40*unit,origin+offset+Vector3.up*40*unit,1<<8).collider==null)origin+=offset;
   elapsed=0;sent=sounded=false;active=true;scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   actor.BeginSegment(clip,0,actor.ClipDuration(clip),0,true);Draw(0);return true;
  }
  void Draw(float t)=>actor.Show(clip,t,false,origin,face,owner.SpiritSkeletonUnit,reference,true);
  void LateUpdate(){
   if(!active)return;if(owner==null||!owner.isActiveAndEnabled||owner.SpiritSummonDead||owner.SpiritSummonSuspended||owner.AtRest||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){CancelCast();return;}if(Time.timeScale<=0)return;
   float previous=elapsed;elapsed+=Mathf.Max(0,Time.deltaTime);
   if(!sounded&&elapsed>=.017091878f){NewSpiritAudio.Play("s2022-attackA-shoot",elapsed-.017091878f);sounded=true;}
   if(!sent&&elapsed>=.03f){
    Draw(.03f);Vector3 hand;if(!actor.TryBoneWorld("Hand_R",out hand))hand=actor.Feet+Vector3.up*80*unit;
    ArcherVolley.Create(owner,actor.Feet+Vector3.up*40*unit,hand,actor.CaptureBoneSampler("Hand_R"),face,unit,reference,(JArray)data["volley"],elapsed-.03f);LaunchedVolleys++;sent=true;
   }
   Draw(Mathf.Min(elapsed,actor.ClipDuration(clip)));
   if(previous<.033333335f&&elapsed>=.033333335f&&LilyPlugin.AttackFx){
    flash=NewSpiritCascade.Create("PS_S2022_A_02",FlashPose(),null,reference.sortingLayerID,reference.sortingOrder,Mathf.Max(0,elapsed-.033333335f),false);
   }
   if(flash!=null)flash.Advance(elapsed-.033333335f,FlashPose());
   if(elapsed>=actor.ClipDuration(clip)){active=false;if(flash!=null)flash.ReleaseToCompletion();flash=null;actor.Hide(true);}
  }
  CrowFxPose FlashPose(){actor.TryBoneWorld("Hand_R",out var hand);actor.TrySourceBoneRotation("Hand_R",out var rotation);var offset=rotation*new Vector3(10,0,0);return new CrowFxPose(hand+new Vector3(offset.y,offset.z,offset.x)*unit,rotation*CrowFxPose.Rotator(90,0,0),Vector3.one,unit);}
  internal void CancelCast(){active=false;if(flash!=null)flash.Stop(true);flash=null;actor?.Hide();if(actor!=null)OriginalSpiritReturnPose.Clear(actor.BodyRenderer);}
  void OnDisable()=>CancelCast();void OnDestroy()=>CancelCast();
 }
 internal sealed class ArcherVolley:MonoBehaviour {
  LilyActor owner;Vector3 source,point;Func<float,Vector3> sampleHand;int face,scene,layer,order,next;float unit,age;JArray shots;
  internal static void Create(LilyActor owner,Vector3 source,Vector3 point,Func<float,Vector3> sampleHand,int face,float unit,MeshRenderer reference,JArray shots,float lateness){
   var go=new GameObject("EL_ArcherVolley");var v=go.AddComponent<ArcherVolley>();v.owner=owner;v.source=source;v.point=point;v.sampleHand=sampleHand;v.face=face;v.unit=unit;v.shots=shots;v.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;v.layer=reference.sortingLayerID;v.order=reference.sortingOrder;v.Tick(Mathf.Max(0,lateness));
  }
  internal void Tick(float delta){
   if(owner==null||!owner.isActiveAndEnabled||owner.SpiritSummonDead||owner.AtRest||owner.SpiritSummonSuspended||scene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){Destroy(gameObject);return;}
   age+=delta;while(next<shots.Count&&(float)shots[next]["From"]<=age){
    var s=shots[next++];var o=s["AbilityDescription"]["Offset"];var p=o["Translation"];var q=o["Rotation"];float angle=-2*Mathf.Atan2((float)q["Y"],(float)q["W"]);
    var hand=sampleHand!=null?sampleHand(.03f+(float)s["From"]):point;
    var position=hand+new Vector3(face*(float)p["X"],(float)p["Z"],0)*unit;
    // Each source arrow has its own damage and .5s lifetime. A late frame sweeps the missed flight.
    ArcherArrow.Launch(owner,source,hand,position,new Vector2(face*Mathf.Cos(angle),Mathf.Sin(angle))*2400*unit,unit,(float)s["AbilityDescription"]["AbilityParameters"]["DamageRate"],face,layer,order,age-(float)s["From"]);
   }if(next==shots.Count)Destroy(gameObject);
  }
  void Update(){if(Time.timeScale>0)Tick(Mathf.Max(0,Time.deltaTime));}
 }
}
