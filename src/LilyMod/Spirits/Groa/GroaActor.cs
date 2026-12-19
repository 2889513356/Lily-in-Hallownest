using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 // Original motion sampled absolutely; presentation observes the final pose
 // once per rendered frame. Hit-stop holds only the source action clock.
 public sealed class GroaActor : MonoBehaviour {
  Spine.Skeleton skeleton;
  GroaPose pose;
  Mesh mesh;
  MeshRenderer visual;
  Material material;
  OriginalSpiritAppearance bodyFx;
  Texture2D texture;
  GroaData.Profile profile;
  readonly GroaActionClock clock=new GroaActionClock();
  readonly List<Vector3> verts=new List<Vector3>();
  readonly List<Vector2> uvs=new List<Vector2>();
  readonly List<Color> colors=new List<Color>();
  readonly List<int> triangles=new List<int>();
  readonly List<HashSet<HealthManager>> hitTargets=new List<HashSet<HealthManager>>();
  float[] world=new float[8192];
  float age,duration,face,scale;
  Vector3 origin;
  bool ready,playing;
  GroaEvents.Cue[] cues;int nextCue,startedFrame,scene;
  LilyActor owner;
  sealed class Effect {internal GroaCascade FX;internal float Start;}
  readonly List<Effect> effects=new List<Effect>();
  readonly List<WesternMerchantCascade> impacts=new List<WesternMerchantCascade>();
  readonly List<Collider2D> contacts=new List<Collider2D>();
  readonly HashSet<HealthManager> attempted=new HashSet<HealthManager>();
  ContactFilter2D filter;
  internal bool SpiritHitStopped=>playing&&clock.Stopped(Time.timeAsDouble);
  internal int EffectCues {get;private set;}
  internal int SoundCues {get;private set;}
  internal int SuccessfulHits {get;private set;}
  public bool Busy => playing;
  public bool Hover => false;
  public static GroaActor Create(GameObject owner) { return owner.AddComponent<GroaActor>(); }
  void Awake() {
   try {
    string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","groa");
    Spine.SkeletonData data;
    using(var reader=new StreamReader(Path.Combine(dir,"s2092_priest.atlas"))) {
     var atlas=new Spine.Atlas(reader,dir,new LilyActor.NullTextureLoader());
     using(var stream=File.OpenRead(Path.Combine(dir,"s2092_priest.skel")))
      data=new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
    }
    foreach(var p in GroaData.Profiles) {
     if(data.FindAnimation(p.Animation)==null)throw new Exception("Missing Groa animation "+p.Animation);
     foreach(var w in p.Windows)if(data.FindBone(w.Bone)==null)throw new Exception("Missing Groa bone "+w.Bone);
    }
    pose=new GroaPose(data);skeleton=pose.Skeleton;
    texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
    if(!LilyActor.LoadPngStatic(texture,File.ReadAllBytes(Path.Combine(dir,"s2092_priest.png"))))throw new Exception("Groa texture decode failed");
    texture.wrapMode=TextureWrapMode.Clamp;
    var shader=Shader.Find("Sprites/Default");if(shader==null)throw new Exception("Groa shader missing");
    material=new Material(shader){mainTexture=texture};
    var go=new GameObject("GroaSpine");go.transform.SetParent(transform,false);
    mesh=new Mesh();go.AddComponent<MeshFilter>().sharedMesh=mesh;
    visual=go.AddComponent<MeshRenderer>();visual.sharedMaterial=material;visual.enabled=false;
    SpiritWarmAura.Attach(visual);bodyFx=new OriginalSpiritAppearance(visual);
    GroaCascade.Warm();GroaAudio.Warm();GroaImpact.Warm();filter=new ContactFilter2D();filter.NoFilter();
    ready=true;
   } catch(Exception e){ModLog.Error("Groa init: "+e);}
  }
  // Scale and summon anchor must be calibrated by the caller, never copied from Eleine.
  // Damage remains an explicit HK conversion rather than claiming EL absolute HP equivalence.
  int baseDamage;
  public bool Cast(LilyActor lily,int level,float skeletonScale,Vector3 summonOrigin,int hkBaseDamage) {
   if(!ready || playing || lily==null || !lily.isActiveAndEnabled || lily.SpiritUnavailable || lily.SpiritSummonSuspended || lily.AtRest || Time.timeScale<=0)return false;
   if(skeletonScale<=0 || float.IsNaN(skeletonScale) || float.IsInfinity(skeletonScale) || hkBaseDamage<=0)return false;
   var hero=HeroController.SilentInstance;
   if(hero==null||!hero.CanInput()||hero.cState.superDashing)return false;
   profile=GroaData.ForLevel(level,lily.SpiritAir||lily.SpiritSummonSwimming);
   // SpiritMenu dispatches before HeroController refreshes move_input.
   // Resolve this press from the current bound actions, then keep the
   // committed direction through the detached cast.
   bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);
   scale=skeletonScale;origin=summonOrigin;face=left^right?(right?1f:-1f):lily.SpiritFacing;baseDamage=hkBaseDamage;
   duration=pose.Duration(profile.Animation);age=0;owner=lily;startedFrame=Time.frameCount;scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
   cues=GroaEvents.For(profile.Animation);nextCue=0;EffectCues=SoundCues=SuccessfulHits=0;clock.Reset(Time.timeAsDouble);
   hitTargets.Clear();foreach(var w in profile.Windows)hitTargets.Add(new HashSet<HealthManager>());
   var source=lily.GetComponent<MeshRenderer>();
   visual.sortingLayerID=source.sortingLayerID;visual.sortingOrder=source.sortingOrder;
   visual.gameObject.layer=source.gameObject.layer;
   origin.z=source.transform.position.z+SpiritSorting.BehindZ;
   visual.transform.position=origin;
   OriginalSpiritReturnPose.Clear(visual);bodyFx.Reset();
   SpiritWarmAura.StartAppearance(visual,true);bodyFx.Strike(true);
   playing=true;visual.enabled=true;
   // Insertable actor owns only its own timeline; Lily keeps her current action.
   ModLog.Info("Groa cast: "+profile.Animation+" scale="+scale+" duration="+duration);
   pose.Sample(profile.Animation,0);TickPresentation(0);Draw();
   if(LilyPlugin.AttackFx)KnightSpiritTransitionFx.Emit(origin,visual,true);return true;
  }
  CrowFxPose EffectPose(){
   var bone=skeleton.FindBone("Weapon_02");var p=BoneWorld(bone);
   float units=GroaData.WorldUnitsPerSourceUnit(scale);p.x+=10f*units*face;
   p.z+=.001f;
   return new CrowFxPose(p,CrowFxPose.Rotator(0,face*90f,0),Vector3.one,units);
  }
  void TickPresentation(float frameEnd){
   while(nextCue<cues.Length&&age+1e-6f>=cues[nextCue].Time){
    var cue=cues[nextCue++];
    if(cue.Sound){if(GroaAudio.Play(cue.Key,Mathf.Max(0,frameEnd-cue.Time)))SoundCues++;}
    else if(LilyPlugin.AttackFx){
     float firstFrame=Mathf.Max(0,Time.deltaTime);
     var fx=GroaCascade.CreateOnNotify(cue.Key,EffectPose(),visual.sortingLayerID,visual.sortingOrder,firstFrame);
     effects.Add(new Effect{FX=fx,Start=Time.time-firstFrame});EffectCues++;
    }
   }
  }
  void TickEffects(){
   for(int i=effects.Count-1;i>=0;i--){var effect=effects[i];if(effect.FX==null){effects.RemoveAt(i);continue;}if(effect.Start>=0)effect.FX.Advance(Math.Max(effect.FX.Elapsed,Time.time-effect.Start),EffectPose(),false);}
  }
  Vector3 BoneWorld(Spine.Bone bone) {
   // Preserve all animated bone translation. Source root-motion flags alone do not
   // prove displacement: sampled attack clips keep the root bone at (0,0).
   return origin+new Vector3(bone.WorldX*scale*-face,bone.WorldY*scale,0);
  }
  void Update() {
   if(!playing){
    if((effects.Count>0||impacts.Count>0)&&UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle!=scene)ClearEffects(true);
    effects.RemoveAll(e=>e.FX==null);impacts.RemoveAll(e=>e==null);return;
   }
   var lily=LilyActor.Instance;
   // A committed detached cast keeps its own direction and animation while
   // Lily moves, dodges or recoils. Session/owner loss still ends it immediately.
   if(lily==null || lily!=owner || !lily.isActiveAndEnabled || lily.AtRest || lily.SpiritSummonDead || lily.SpiritSummonSuspended || UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle!=scene){CancelCast();return;}
   if(Time.frameCount==startedFrame)return;
   float dt=Time.deltaTime;if(dt<=0)return;bodyFx.Tick(dt);
   // Bounded substeps sample weapon motion and do not skip whole source hit windows.
   float remaining=Mathf.Min(Mathf.Max(0,(float)clock.Age(Time.timeAsDouble)-age),Mathf.Max(0,duration-age));float frameEnd=age+remaining;
   while(remaining>0) {
    float step=Mathf.Min(remaining,1f/120f);remaining-=step;age+=step;
    pose.Sample(profile.Animation,age);
    for(int i=0;i<profile.Windows.Length;i++) {
     var w=profile.Windows[i];if(age<w.From || age>=w.To)continue;
     var bone=skeleton.FindBone(w.Bone);var position=BoneWorld(bone);
     // Source default box half-extent=50cm, command X/Z scale=1.5.
     // Skeleton coordinates inherit the source renderer's 0.2 scale, while
     // hitbox dimensions are source world units. Keep both tied to caller calibration.
     Vector2 size=new Vector2(100f*w.ScaleX,100f*w.ScaleZ)*GroaData.WorldUnitsPerSourceUnit(scale);
     contacts.Clear();attempted.Clear();Physics2D.OverlapBox(position,size,0,filter,contacts);
     foreach(var c in contacts) {
      var hm=EleineBolt.ResolveDamageTarget(c);
      if(hm==null || hm.hp<=0 || hm.IsInvincible || hitTargets[i].Contains(hm))continue;
      if(Physics2D.Linecast(origin,position,1<<8).collider!=null)continue;
      Vector2 contact=c.ClosestPoint(position);if(Physics2D.Linecast(position,contact,1<<8).collider!=null)continue;
      if(!attempted.Add(hm))continue;
      int health=hm.hp;string hitSound=GerrodImpactAudio.TargetKey(hm);
      hm.Hit(new HitInstance{Source=gameObject,AttackType=AttackTypes.Spell,DamageDealt=SpiritDamage.Scale(baseDamage,w.DamageRate),Direction=face>0?0:180,Multiplier=1,MagnitudeMultiplier=1});
      if(hm!=null&&hm.hp>=health)continue;
      hitTargets[i].Add(hm);SuccessfulHits++;
      clock.HoldAt(Time.timeAsDouble,age,GroaImpact.StopSeconds(profile));
      GroaImpact.Success(hm,profile,hitSound,GroaData.WorldUnitsPerSourceUnit(scale));
      if(hm!=null&&!hm.isDead&&hm.hp>0&&LilyPlugin.AttackFx)CreateHitEffect(hm,c);
      ModLog.Info("Groa hit window="+i+" hp="+health+"->"+(hm!=null?hm.hp:0)+" time="+age);
     }
    }
    if(clock.Stopped(Time.timeAsDouble))break;
   }
   // EL notifies see the bone pose on the frame crossing the notification.
   // Collision substeps must not spawn FX at an earlier, invisible pose.
   TickPresentation(age);TickEffects();foreach(var effect in effects)if(effect.FX!=null)effect.FX.RenderCurrent();
   Draw();if(age>=duration)FinishCast();
  }
  void CreateHitEffect(HealthManager enemy,Collider2D contact){
   // Resolve the hurtbox/facing convention once per hit. Follow its position
   // without repeating an enemy FSM scan and diagnostic log on every frame.
   var body=WesternMerchantProjectile.FindAimCollider(enemy)??contact;
   var first=WesternMerchantFx.TargetPose(enemy,body);
   var root=enemy.transform;var firstScale=root.lossyScale;
   var firstEuler=root.eulerAngles.z;
   var fx=WesternMerchantCascade.Create("PS_Liquid02",first,()=>{
    if(enemy==null||root==null||!root.gameObject.activeInHierarchy)throw new MissingReferenceException();
    Vector3 size=root.lossyScale;
    var rotation=Quaternion.AngleAxis(root.eulerAngles.z-firstEuler,Vector3.right)*first.rotation;
    if(Mathf.Sign(size.x)!=Mathf.Sign(firstScale.x))rotation=rotation*CrowFxPose.Rotator(0,180,0);
    return new CrowFxPose(body!=null?body.bounds.center:root.position,rotation,new Vector3(Mathf.Abs(size.z),Mathf.Abs(size.x),Mathf.Abs(size.y)),first.units);
   },visual.sortingLayerID,visual.sortingOrder);
   if(fx!=null)impacts.Add(fx);
  }
  void Draw() {
   verts.Clear();uvs.Clear();colors.Clear();triangles.Clear();
   foreach(var slot in skeleton.DrawOrder) {
    if(slot.Attachment==null || slot.A<=0)continue;
    float[] uv;int[] indices;int count;
    var r=slot.Attachment as Spine.RegionAttachment;var m=slot.Attachment as Spine.MeshAttachment;
    if(r!=null){r.ComputeWorldVertices(slot.Bone,world,0);uv=r.UVs;indices=new[]{0,1,2,0,2,3};count=4;}
    else if(m!=null){count=m.WorldVerticesLength/2;if(world.Length<count*2)world=new float[count*2];m.ComputeWorldVertices(slot,world);uv=m.UVs;indices=m.Triangles;}
    else continue;
    int start=verts.Count;
    for(int k=0;k<count;k++) {
     verts.Add(new Vector3(world[k*2]*scale*-face,world[k*2+1]*scale,0));
     uvs.Add(new Vector2(uv[k*2],1-uv[k*2+1]));colors.Add(new Color(slot.R,slot.G,slot.B,slot.A));
    }
    foreach(int i in indices)triangles.Add(start+i);
   }
   mesh.Clear();mesh.SetVertices(verts);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
   bodyFx?.UpdateBounds(face);
  }
  void ClearEffects(bool immediate){foreach(var e in effects)if(e.FX!=null){e.FX.Stop(immediate);e.Start=-1;}if(immediate){effects.Clear();foreach(var impact in impacts)if(impact!=null)impact.Stop(true);impacts.Clear();}}
  void FinishCast(){ClearEffects(false);if(playing && visual!=null && visual.enabled)OriginalSpiritReturnPose.Begin(visual,visual.transform.position,face,"s2092");EndBody();}
  public void CancelCast(){ClearEffects(true);GroaImpact.ClearAll();GroaAudio.StopPlayback();if(visual!=null)OriginalSpiritReturnPose.Clear(visual);EndBody();}
  void EndBody(){playing=false;hitTargets.Clear();bodyFx?.Reset();if(visual!=null)visual.enabled=false;}
  void OnDisable(){CancelCast();}
  void OnDestroy(){ClearEffects(true);bodyFx?.Dispose();if(visual!=null){OriginalSpiritReturnPose.Clear(visual);Destroy(visual.gameObject);}if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);if(texture!=null)Destroy(texture);}
 }
}
