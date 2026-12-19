using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 // Isolated executor. Registration is deferred until target/FX parity is verified.
 public sealed class ShadowActor : MonoBehaviour {
  Spine.Skeleton skeleton; Spine.AnimationState state;
  Mesh mesh; MeshRenderer visual; Material material; Texture2D texture;
  readonly List<Vector3> vertices=new List<Vector3>();
  readonly List<Vector2> uvs=new List<Vector2>();
  readonly List<Color> colors=new List<Color>();
  readonly List<int> indices=new List<int>();
  readonly HashSet<HealthManager> hit=new HashSet<HealthManager>();
  float[] world=new float[8192];
  float age,face,scale,units,duration,warpTime;int baseDamage;
  Vector3 anchor,origin; bool ready,playing,air;
  bool[] cues=new bool[ShadowData.Effects.Length];
  float castEnd;
  public bool Busy=>playing && Time.time<castEnd;
  public bool Hover=>false; // Independent spirit: never suspend Lily's physics.
  // The presentation subscribes once; source notify time and transform remain separate.
  internal event Action<ShadowData.Effect,Vector3,float,float> EffectCue;
  void Awake() {
   try {
    string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","shadow");
    Spine.SkeletonData data;
    using(var r=new StreamReader(Path.Combine(dir,"s2182_shadow.atlas"))) {
     var atlas=new Spine.Atlas(r,dir,new LilyActor.NullTextureLoader());
     using(var stream=File.OpenRead(Path.Combine(dir,"s2182_shadow.skel")))data=new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
    }
    if(data.FindAnimation("s2182_Shadow/"+ShadowData.Animation)==null)throw new Exception("Missing source attack_B");
    skeleton=new Spine.Skeleton(data);var skin=new Spine.Skin("shadow");foreach(var s in data.Skins)skin.AddSkin(s);
    skeleton.SetSkin(skin);skeleton.SetSlotsToSetupPose();state=new Spine.AnimationState(new Spine.AnimationStateData(data));
    texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
    if(!LilyActor.LoadPngStatic(texture,File.ReadAllBytes(Path.Combine(dir,"s2182_shadow.png"))))throw new Exception("Shadow PNG failed");
    texture.wrapMode=TextureWrapMode.Clamp;
    var shader=Shader.Find("Sprites/Default");if(shader==null)throw new Exception("Missing sprite shader");
    material=new Material(shader){mainTexture=texture};
    var go=new GameObject("ShadowSpine");go.transform.SetParent(transform,false);
    mesh=new Mesh();go.AddComponent<MeshFilter>().sharedMesh=mesh;
    visual=go.AddComponent<MeshRenderer>();visual.sharedMaterial=material;visual.enabled=false;
    SpiritWarmAura.Attach(visual);
    ShadowSourceFx.Warm();EffectCue+=PlayEffect;ready=true;
   }catch(Exception e){ModLog.Error("Shadow init: "+e);}
  }
  // Range and facing are explicit because HK enemy scale signs are not uniform.
  public static Collider2D SelectTarget(Vector2 from,Vector2 facing,float range) {
   if(range<=0 || float.IsNaN(range) || float.IsInfinity(range))return null;
   Collider2D best=null;float bestDistance=float.PositiveInfinity;
   foreach(var c in Physics2D.OverlapCircleAll(from,range)) {
    if(!c.enabled || !c.gameObject.activeInHierarchy)continue;
    var hm=c.GetComponentInParent<HealthManager>();
    if(hm==null || hm.hp<=0 || hm.IsInvincible)continue;
    Vector2 delta=(Vector2)c.bounds.center-from;
    if(Vector2.Dot(delta,facing)<0)continue;
    if(Physics2D.Linecast(from,c.bounds.center,1<<8).collider!=null)continue;
    if(delta.sqrMagnitude>=bestDistance)continue;
    bestDistance=delta.sqrMagnitude;best=c;
   }
   return best;
  }
  // Resolve authored facing conventions, never infer facing from Lily's location.
  static object Member(object obj,string name) {
   if(obj==null)return null;
   var t=obj.GetType();const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.Public|System.Reflection.BindingFlags.NonPublic;
   var f=t.GetField(name,flags);if(f!=null)return f.GetValue(obj);
   var p=t.GetProperty(name,flags);return p!=null?p.GetValue(obj,null):null;
  }
  public static bool TryTargetFacing(Collider2D target,out float direction) {
   direction=0;var hm=target!=null?target.GetComponentInParent<HealthManager>():null;if(hm==null)return false;
   var walker=hm.GetComponent<Walker>();
   if(walker!=null) {
    var right=Member(walker,"rightScale");
    if(right is float && Mathf.Abs((float)right)>.0001f) {
     direction=Mathf.Sign(walker.transform.localScale.x/(float)right);
     if(walker.transform.parent!=null)direction*=Mathf.Sign(walker.transform.parent.lossyScale.x);
     return true;
    }
   }
   // Verified in local level58 Zombie Guard prefab: Start/Turn Right sets
   // root scale.x=+1; Start/Turn Left sets -1. This enemy has no Walker or
   // FaceObject action. Scope the convention to its authored controller,
   // never apply this sign convention to unrelated enemy prefabs.
   foreach(var controller in hm.GetComponents<PlayMakerFSM>()) {
    if(controller.FsmName!="Zombie Guard" || controller.FsmVariables.FindFsmBool("Facing Right")==null)continue;
    float x=hm.transform.lossyScale.x;
    if(Mathf.Abs(x)>.0001f){direction=Mathf.Sign(x);return true;}
   }
   // FaceObject/FaceDirection carry each prefab's native sprite orientation.
   foreach(var component in hm.GetComponentsInChildren<MonoBehaviour>()) {
    if(component==null || component.GetType().Name!="PlayMakerFSM")continue;
    var states=Member(Member(component,"Fsm"),"States") as System.Collections.IEnumerable;if(states==null)continue;
    foreach(var state in states) {
     var actions=Member(state,"Actions") as System.Collections.IEnumerable;if(actions==null)continue;
     foreach(var action in actions) {
      string n=action.GetType().Name;if(n!="FaceObject" && n!="FaceDirection")continue;
      var actor=Member(Member(action,n=="FaceObject"?"objectA":"target"),"Value") as GameObject;
      if(actor==null && n=="FaceDirection") {
       var ownerDefault=Member(action,"gameObject") as HutongGames.PlayMaker.FsmOwnerDefault;
       var native=action as HutongGames.PlayMaker.FsmStateAction;
       if(ownerDefault!=null && native!=null)actor=native.Fsm.GetOwnerDefaultTarget(ownerDefault);
      }
      if(actor==null || (actor!=hm.gameObject && !actor.transform.IsChildOf(hm.transform)))continue;
      var right=Member(Member(action,"spriteFacesRight"),"Value");if(!(right is bool))continue;
      // Native OnEnter stores abs(scale.x). Its magnitude cancels from the
      // sign calculation; unvisited actions have xScale=0 and are still valid metadata.
      if(Mathf.Abs(actor.transform.localScale.x)<.0001f)continue;
      direction=Mathf.Sign(actor.transform.localScale.x)*((bool)right?1:-1);
      if(actor.transform.parent!=null)direction*=Mathf.Sign(actor.transform.parent.lossyScale.x);
      return true;
     }
    }
   }
   // Caller now uses the user-approved relative-position fallback.
   return false;
  }
  // Caller calibrates EL-world -> HK-world conversion and selects a valid target.
  // No hidden hard-coded search radius or copied enemy-facing convention.
  public bool Cast(LilyActor lily,Collider2D target,float targetFacing,float skeletonScale,int hkBaseDamage) {
   if(playing && Time.time>=castEnd)FinishCast();
   if(!ready || playing || lily==null || lily.SpiritUnavailable || lily.AtRest || Time.timeScale<=0)return false;
   if(skeletonScale<=0 || float.IsNaN(skeletonScale) || float.IsInfinity(skeletonScale) || hkBaseDamage<=0)return false;
   scale=skeletonScale;units=scale/.2f;baseDamage=hkBaseDamage;face=lily.SpiritFacing;air=lily.SpiritAir;
   bool hasTarget=target!=null && target.enabled && target.gameObject.activeInHierarchy;
   if(hasTarget) {
    var hm=target.GetComponentInParent<HealthManager>();
    hasTarget=hm!=null && hm.hp>0 && !hm.IsInvincible;
   }
   anchor=lily.transform.position+new Vector3(face*40*units,90*units,-.01f);
   warpTime=hasTarget || air?ShadowData.WarpDuration:0;
   if(hasTarget) {
    if(targetFacing!=1 && targetFacing!=-1)return false;
    var center=target.bounds.center;
    // Target-local rear offset, followed by facing the target. Keep body and invoker separate.
    anchor=new Vector3(center.x+ShadowData.WarpX*targetFacing*units,center.y+ShadowData.WarpZ*units,lily.transform.position.z-.01f);
    face=center.x>=anchor.x?1:-1;
   }
   // Reject obstructed destination before spending a charge or starting the summon.
   if(Physics2D.OverlapPoint(anchor,1<<8)!=null)return false;
   origin=anchor;age=0;duration=ShadowData.AnimationDuration-ShadowData.AnimationStart;
   castEnd=Time.time+duration+warpTime;
   var bodySource=lily.GetComponent<MeshRenderer>();
   if(bodySource!=null && bodySource.sharedMaterial!=null && material.shader!=bodySource.sharedMaterial.shader) {
    Destroy(material);material=new Material(bodySource.sharedMaterial){mainTexture=texture};visual.sharedMaterial=material;
   }
   if(material.HasProperty("_FlashAmount"))material.SetFloat("_FlashAmount",0);
   if(material.HasProperty("_FlashColor"))material.SetColor("_FlashColor",Color.clear);
   if(material.HasProperty("_Color"))material.SetColor("_Color",Color.white);
   Array.Clear(cues,0,cues.Length);hit.Clear();skeleton.SetToSetupPose();state.ClearTracks();
   var entry=state.SetAnimation(0,"s2182_Shadow/"+ShadowData.Animation,false);entry.MixDuration=0;
   entry.TrackTime=warpTime>0?0:ShadowData.AnimationStart;
   var source=lily.GetComponent<MeshRenderer>();visual.sortingLayerID=source.sortingLayerID;visual.sortingOrder=source.sortingOrder;visual.gameObject.layer=source.gameObject.layer;
   // Do not replace Lily's locomotion animation or acquire a shared summon lock.
   SpiritRetirementFx.Reappear(visual);
   playing=true;visual.enabled=true;
   state.Apply(skeleton);skeleton.UpdateWorldTransform();Draw();return true;
  }
  void Update() {
   if(!playing)return;var lily=LilyActor.Instance;
   if(lily==null || !lily.isActiveAndEnabled || lily.SpiritUnavailable || lily.AtRest){CancelCast();return;}
   // Absolute clock is the completion authority; substep float accumulation can stop
   // one ULP short of the duration and otherwise retain Busy/FreezePositionY forever.
   if(Time.time>=castEnd){FinishCast();return;}
   float remaining=Mathf.Min(Time.deltaTime,Mathf.Max(0,duration+warpTime-age));
   while(remaining>0) {
    float step=Mathf.Min(remaining,1f/120f);remaining-=step;float previous=age;age+=step;
    float commandAge=Mathf.Max(0,age-warpTime);
    float audioPrevious=state.GetCurrent(0).TrackTime;
    state.GetCurrent(0).TrackTime=age<warpTime?age:ShadowData.AnimationStart+commandAge;
    SpiritAudio.Tick("shadow",ShadowData.Animation,audioPrevious,state.GetCurrent(0).TrackTime);
    state.Apply(skeleton);skeleton.UpdateWorldTransform();
    origin=anchor;
    if(age>=warpTime) {
     foreach(var move in ShadowData.Moves) {
      // To=0 is treated as command end here, pending native timeline semantic verification.
      float end=move.To>0?move.To:duration;
      float amount=ShadowMotion.PhaseDistance(move,commandAge,end)*units;
      origin+=new Vector3(move.X*amount*face,move.Z*amount,0);
     }
     float animationAge=ShadowData.AnimationStart+commandAge;
     for(int i=0;i<cues.Length;i++)if(!cues[i] && animationAge>=ShadowData.Effects[i].Time) {
      cues[i]=true;var cue=ShadowData.Effects[i];
      float cueCommandAge=cue.Time-ShadowData.AnimationStart;
      Vector3 cueOrigin=anchor;
      foreach(var move in ShadowData.Moves) {
       float end=move.To>0?move.To:duration;
       float distance=ShadowMotion.PhaseDistance(move,cueCommandAge,end)*units;
       cueOrigin+=new Vector3(move.X*distance*face,move.Z*distance,0);
      }
      float lateness=ShadowMotion.EffectLateness(Time.time,castEnd,duration,ShadowData.AnimationStart,cue.Time);
      EffectCue?.Invoke(cue,cueOrigin+new Vector3(face*cue.X*units,cue.Z*units,0),face,lateness);
     }
     if(ShadowMotion.InHitWindow(commandAge))Damage();
    }
   }
   Draw();if(age>=duration+warpTime)FinishCast();
  }
  void PlayEffect(ShadowData.Effect cue,Vector3 position,float direction,float lateness) {
   if(LilyPlugin.AttackFx)ShadowSourceFx.Spawn(position,direction,units,cue,visual,lateness);
  }
  void LateUpdate() {
   if(playing && Time.time>=castEnd){FinishCast();return;}
   if(playing && LilyActor.Instance!=null)SpiritSorting.Apply(visual,LilyActor.Instance.GetComponent<MeshRenderer>());
  }
  void Damage() {
   var center=origin+new Vector3(face*ShadowData.HitOffsetX*units,ShadowData.HitOffsetZ*units,0);
   var size=new Vector2(ShadowData.HitScaleX,ShadowData.HitScaleZ)*100*units;
   foreach(var collider in Physics2D.OverlapBoxAll(center,size,0)) {
    var hm=collider.GetComponentInParent<HealthManager>();
    if(hm==null || hm.hp<=0 || hm.IsInvincible || hit.Contains(hm))continue;
    // Keep attacks from damaging through HK terrain; this is a host-engine safety adaptation.
    if(Physics2D.Linecast(origin,collider.bounds.center,1<<8).collider!=null)continue;
    hit.Add(hm);
    hm.Hit(new HitInstance{Source=gameObject,AttackType=AttackTypes.Spell,DamageDealt=baseDamage,Direction=face>0?0:180,Multiplier=1,MagnitudeMultiplier=1});
   }
  }
  void Draw() {
   visual.transform.position=origin;
   vertices.Clear();uvs.Clear();colors.Clear();indices.Clear();
   foreach(var slot in skeleton.DrawOrder) {
    if(slot.Attachment==null || slot.A<=0)continue;
    float[] uv;int[] tri;int count;
    var r=slot.Attachment as Spine.RegionAttachment;var m=slot.Attachment as Spine.MeshAttachment;
    if(r!=null){r.ComputeWorldVertices(slot.Bone,world,0);uv=r.UVs;tri=new[]{0,1,2,0,2,3};count=4;}
    else if(m!=null){count=m.WorldVerticesLength/2;if(world.Length<count*2)world=new float[count*2];m.ComputeWorldVertices(slot,world);uv=m.UVs;tri=m.Triangles;}
    else continue;
    int start=vertices.Count;
    for(int k=0;k<count;k++){vertices.Add(new Vector3(-face*world[k*2]*scale,world[k*2+1]*scale,0));uvs.Add(new Vector2(uv[k*2],1-uv[k*2+1]));colors.Add(new Color(slot.R*.90f,slot.G*.90f,slot.B*.90f,slot.A));}
    foreach(int i in tri)indices.Add(start+i);
   }
   mesh.Clear();mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.SetTriangles(indices,0);mesh.RecalculateBounds();
  }
  // Own state only: a concurrent knight/mage cast owns its own animation and hover.
  void FinishCast(){if(playing && visual!=null && visual.enabled)SpiritRetirementFx.SoftReturn(visual,visual.transform.position,"s2182");EndBody();}
  public void CancelCast(){if(visual!=null)SpiritRetirementFx.Clear(visual);EndBody();}
  void EndBody(){playing=false;hit.Clear();if(visual!=null)visual.enabled=false;}
  void OnDisable(){CancelCast();}
  void OnDestroy(){if(visual!=null){SpiritRetirementFx.Clear(visual);Destroy(visual.gameObject);}if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);if(texture!=null)Destroy(texture);}
 }
}
