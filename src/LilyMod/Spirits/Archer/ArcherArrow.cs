using System;using System.IO;using System.Linq;using System.Collections.Generic;using Newtonsoft.Json.Linq;using UnityEngine;using UnityEngine.SceneManagement;
namespace LilyMod {
 internal sealed class ArcherArrow:MonoBehaviour {
  static Texture2D texture;static Material material;static Mesh mesh;static readonly HashSet<ArcherArrow> live=new HashSet<ArcherArrow>();
  LilyActor owner;Vector2 velocity,launchDirection;float age,unit;int damage,scene,face;MeshRenderer visual;NewSpiritCascade trail;bool ended;
  internal static int LaunchCount{get;private set;}internal static int SuccessfulHits{get;private set;}internal static int ActiveCount=>live.Count;
  internal static void Warm(){ArcherImpactAudio.Warm();ArcherSourceFx.Warm();if(mesh!=null)return;Texture2D t=null;Material m=null;Mesh body=null;try{
   t=new Texture2D(2,2,TextureFormat.RGBA32,false);if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(Path.Combine(ArcherData.Root,"arrow-atlas.png"))))throw new InvalidDataException("Archer arrow atlas");t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;
   m=new Material(Shader.Find("Sprites/Default")){name="EL original arrow sprite",mainTexture=t};var verts=JObject.Parse(File.ReadAllText(Path.Combine(ArcherData.Root,"arrow-sprite.json")))["BakedRenderData"];
   body=new Mesh{name="EL original arrow baked triangles"};body.vertices=verts.Select(v=>new Vector3((float)v["Y"]-50,-(float)v["X"],0)).ToArray();body.uv=verts.Select(v=>new Vector2((float)v["Z"],1-(float)v["W"])).ToArray();body.triangles=Enumerable.Range(0,verts.Count()).ToArray();body.RecalculateBounds();texture=t;material=m;mesh=body;
  }catch{if(t!=null)Destroy(t);if(m!=null)Destroy(m);if(body!=null)Destroy(body);throw;}}
  internal static void Launch(LilyActor owner,Vector3 source,Vector3 hand,Vector3 point,Vector2 velocity,float unit,float rate,int face,int layer,int order,float lateness){
   Warm();var go=new GameObject("EL_ArcherArrow");go.transform.position=hand;var a=go.AddComponent<ArcherArrow>();a.owner=owner;a.unit=unit;a.velocity=velocity;a.launchDirection=velocity.normalized;a.face=face;a.scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;a.damage=SpiritDamage.LevelSixHit(rate);
   go.transform.localScale=new Vector3(unit,unit,1);go.AddComponent<MeshFilter>().sharedMesh=mesh;a.visual=go.AddComponent<MeshRenderer>();a.visual.sharedMaterial=material;a.visual.sortingLayerID=layer;a.visual.sortingOrder=order;a.Orient();live.Add(a);LaunchCount++;
   // The authored spawn offsets may lie beyond a nearby wall. Sweep from the hand before admitting them.
   var terrain=new ContactFilter2D();terrain.SetLayerMask(1<<8);terrain.useTriggers=false;
   var blocking=new List<RaycastHit2D>();Physics2D.Linecast(source,hand,terrain,blocking);
   var overlaps=new List<Collider2D>();Physics2D.OverlapPoint(source,terrain,overlaps);
   if(blocking.Any(h=>h.collider!=null)||overlaps.Count>0||!a.MoveTo(point)){a.Finish();return;}
   if(LilyPlugin.AttackFx)a.trail=ArcherSourceFx.Create(a.Pose(),()=>a.Pose(),layer,order,Mathf.Max(0,lateness));
   if(lateness>0)a.Tick(lateness);
  }
  // Original AutoMove bends translation under gravity without rotating the
  // actor, sprite, attached trail or local collision box (native run541).
  CrowFxPose Pose(){float pitch=-Mathf.Atan2(launchDirection.y,Mathf.Abs(launchDirection.x))*Mathf.Rad2Deg;return new CrowFxPose(transform.position,CrowFxPose.Rotator(0,face*90,0)*CrowFxPose.Rotator(pitch,0,0),Vector3.one,unit);}
  void Orient()=>transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(launchDirection.y,launchDirection.x)*Mathf.Rad2Deg);
  bool Valid()=>owner!=null&&owner.isActiveAndEnabled&&!owner.SpiritSummonDead&&!owner.SpiritSummonSuspended&&!owner.AtRest&&scene==UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
  void Update(){if(ended)return;if(!Valid()){Finish(true);return;}if(Time.timeScale>0)Tick(Mathf.Max(0,Time.deltaTime));}
  internal void Tick(float delta){
   if(ended||!Valid()){Finish(true);return;}delta=Mathf.Min(delta,.5f-age);while(delta>0&&!ended){float dt=Mathf.Min(delta,1f/120f);var p=(Vector2)transform.position;var v=velocity;v.y-=980*unit*dt;Vector2 dest=p+(velocity+v)*(.5f*dt);velocity=v;if(!MoveTo(dest)){Finish();return;}age+=dt;delta-=dt;}if(trail!=null)trail.Advance(age,Pose());Orient();if(age>=.5f-.000001f)Finish();
  }
  bool MoveTo(Vector2 destination){
   Vector2 from=transform.position,step=destination-from;float distance=step.magnitude;Vector2 direction=distance>0?step/distance:velocity.normalized;var f=new ContactFilter2D();f.SetLayerMask((1<<8)|(1<<11));f.useTriggers=true;var hits=new List<RaycastHit2D>();
   Vector2 boxCenter=from-launchDirection*30*unit;float boxAngle=Mathf.Atan2(launchDirection.y,launchDirection.x)*Mathf.Rad2Deg;
   Physics2D.BoxCast(boxCenter,new Vector2(60*unit,10*unit),boxAngle,direction,f,hits,distance);hits.Sort((a,b)=>a.distance.CompareTo(b.distance));float limit=distance;
   foreach(var h in hits){var c=h.collider;if(c==null)continue;if(c.gameObject.layer==8&&!c.isTrigger){limit=Mathf.Min(limit,h.distance);break;}var enemy=EleineBolt.ResolveDamageTarget(c);if(enemy==null||enemy.isDead)continue;limit=Mathf.Min(limit,h.distance);break;}
   SpiritSceneContacts.ProjectileBox(this,boxCenter,new Vector2(60*unit,10*unit),boxAngle,direction,limit);
   foreach(var h in hits){var c=h.collider;if(c==null||h.distance>limit+.001f)continue;
    if(c.gameObject.layer==8&&!c.isTrigger){transform.position=new Vector3(from.x+direction.x*h.distance,from.y+direction.y*h.distance,transform.position.z);return false;}
    var enemy=EleineBolt.ResolveDamageTarget(c);if(enemy==null||enemy.isDead)continue;if(!enemy.IsInvincible){int before=enemy.hp;string sound=ArcherImpactAudio.TargetKey(enemy);enemy.Hit(new HitInstance{Source=gameObject,AttackType=AttackTypes.Spell,DamageDealt=damage,Direction=face>0?0:180,Multiplier=1,MagnitudeMultiplier=1});if(enemy==null||enemy.hp<before){SuccessfulHits++;PlayerData.instance.AddMPCharge(4);ArcherImpactAudio.Play(sound);}}
    return false;
   }transform.position=new Vector3(destination.x,destination.y,transform.position.z);return true;
  }
  void Finish(bool immediate=false){if(ended)return;ended=true;live.Remove(this);if(trail!=null)trail.Stop(immediate);trail=null;Destroy(gameObject);}
  void OnDisable(){if(!ended)Finish(true);}void OnDestroy(){live.Remove(this);if(trail!=null)trail.Stop(true);}
  internal static void Release(){foreach(var a in live.ToArray())if(a!=null)a.Finish(true);ArcherSourceFx.Release();if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);if(texture!=null)Destroy(texture);mesh=null;material=null;texture=null;}
 }
}
