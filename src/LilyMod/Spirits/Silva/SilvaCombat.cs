using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LilyMod
{
    // Input runs after SpiritMenu and before the native hero. No mock hit or native nail swing.
    [DefaultExecutionOrder(-9000)]
    internal sealed class SilvaCombat : MonoBehaviour
    {
        readonly SilvaInputState input=new SilvaInputState();
        readonly SilvaContactCadence cadence=new SilvaContactCadence();
        readonly SilvaAbilityWindow hitWindow=new SilvaAbilityWindow();
        readonly Dictionary<int,HealthManager> contactTargets=new Dictionary<int,HealthManager>();
        readonly List<int> contactIds=new List<int>(24);
        Action<int> deliverContact;
        readonly List<Collider2D> contacts=new List<Collider2D>(24);
        ContactFilter2D enemyFilter;
        SilvaActor actor; LilyActor owner; Rigidbody2D body; Collider2D heroCollider; MeshRenderer lilyRenderer;
        SilvaChargeSpec charge; SilvaReleaseSpec release;
        object releaseToken;
        int slot,face,sceneId,cueIndex,bufferSlot=-1,observedHealth; float start,unit,bufferUntil;
        bool fullFx,wasAir,impactShown,freezeGravity,retired,forward; float formerGravity;
        float forwardElapsed,forwardFixedTime=float.NegativeInfinity,forwardVelocity;
        float airFixedTime=float.NegativeInfinity;Vector2 airVelocity;
        Vector3 anchor,castFoot,hitAnchor;bool hitAnchorSet;
        Transform releaseFeetRoot;
        float Age=>Mathf.Max(0f,Time.time-start);
        internal bool AirExhausted=>input.AirChainExhausted;
        internal bool ResetAirborneBudget(LilyActor lily,string sourceAction){
            if(lily==null || owner!=lily || sceneId!=lily.gameObject.scene.handle || !lily.isActiveAndEnabled)return false;
            bufferSlot=-1;input.Interrupt(Time.time);EndVisual(false);input.ResetAirborneBudget();
            ModLog.Info("Silva airborne budget reset by "+sourceAction);return true;
        }
        internal bool AttackLocked=>charge!=null || (release!=null && Age < Mathf.Max(release.LockAttackSeconds,release.LockAllInputSeconds));
        internal bool MoveLocked=>charge!=null || (release!=null && Age < (release.LockMoveSeconds>0?release.LockMoveSeconds:Mathf.Max(release.LockAttackSeconds,release.LockAllInputSeconds)));
        internal bool HasPose(LilyActor l)=>owner==l && l!=null && !l.SpiritUnavailable && !l.AtRest && !l.PoundActive && (charge!=null || (release!=null && Age<Mathf.Max(release.LockAttackSeconds,release.LockAllInputSeconds)));
        internal void Warm(){if(actor==null)actor=SilvaActor.Create(gameObject); SilvaAudio.Warm(); SilvaEffects.Preload(); SilvaImpact.Warm();}
        void Awake(){deliverContact=DeliverContact;enemyFilter=new ContactFilter2D();enemyFilter.SetLayerMask(1<<11);enemyFilter.useTriggers=true;}
        void OnDisable(){CancelCast();input.ResetAll();owner=null;}
        internal bool Begin(LilyActor l,int requestedSlot)
        {
            if(l==null || l.AtRest || l.PoundActive || l.SpiritUnavailable || AttackLocked || !l.isActiveAndEnabled || !CanControl(l))return false;
            bool air=l.SpiritAir; Warm(); if(actor==null || !actor.Ready)return false;
            if(owner!=l || sceneId!=l.gameObject.scene.handle){CancelCast();input.ResetAll();wasAir=air;}
            else if(wasAir&&!air){input.Land();wasAir=false;}
            var a=input.Begin(Time.time,air,false,requestedSlot==0&&air&&SpiritInput.Read("down",false)); if(!a.Accepted)return false;
            // A buffered B changes the existing spirit's pose without a disappearance/arrival flash.
            SetGravity(false);ClearReleaseFeet();SilvaImpact.Forget(releaseToken);releaseToken=null;release=null;cadence.Reset();retired=false;
            owner=l; sceneId=l.gameObject.scene.handle; body=l.GetComponentInParent<Rigidbody2D>();lilyRenderer=l.GetComponent<MeshRenderer>();
            heroCollider=HeroController.instance.GetComponent<Collider2D>();
            bool left=SpiritInput.Read("left",false),right=SpiritInput.Read("right",false);
            forward=SilvaForward.Select(air,SpiritInput.Read("down",false),left,right);
            // Input is dispatched before the hero's native input tick; select the press direction now.
            if(forward){if(right)HeroController.instance.FaceRight();else HeroController.instance.FaceLeft();}
            face=l.SpiritFacing<0?-1:1; unit=l.SilvaSkeletonUnit/(.2f*1.196f); wasAir=air;
            ResetForwardMotion();
            slot=requestedSlot;bufferSlot=-1;start=Time.time;charge=SilvaData.GetCharge(a.Plane,a.Step);fullFx=false;observedHealth=Health();
            castFoot=l.transform.position; anchor=castFoot+new Vector3(face*(air?50f:0f)*unit,(air?40f:0f)*unit,0);
            if(body!=null && charge.ResetVelocity)body.velocity=Vector2.zero;
            if(air)SetGravity(true);ActorCharge(0);return true;
        }
        static bool CanControl(LilyActor lily){var h=HeroController.instance;return h!=null && h.isActiveAndEnabled && !h.controlReqlinquished && !h.cState.transitioning;}
        static int Health(){var p=PlayerData.instance;return p!=null?p.health+p.healthBlue:int.MaxValue;}
        internal void Buffer(int requestedSlot){if(release==null || !AttackLocked || Mathf.Max(release.LockAttackSeconds,release.LockAllInputSeconds)-Age>SilvaData.InputBufferSeconds)return;bufferSlot=requestedSlot;bufferUntil=Time.time+SilvaData.InputBufferSeconds;}
        void Update()
        {
            var l=LilyActor.Instance;
            if(charge!=null || release!=null){int hp=Health();if(hp<observedHealth){ModLog.Info($"Silva interrupted by damage {observedHealth}->{hp}");CancelCast();}observedHealth=hp;}
            if(owner!=null && (l!=owner || sceneId!=owner.gameObject.scene.handle || !owner.isActiveAndEnabled || owner.AtRest || owner.SpiritUnavailable || owner.PoundActive || !CanControl(owner))){CancelCast();input.ResetAll();owner=null;}
            if(l==null || Time.timeScale<=0 || SpiritMenu.Instance==null || SpiritMenu.Instance.Open)return;
            bool air=l.SpiritAir;
            if(owner==l && wasAir && !air){if(charge!=null || (release!=null&&release.Plane==SilvaPlane.Air))CancelCast();input.Land();}
            if(owner==l)wasAir=air;
            if(charge!=null){
                float t=Age;
                ActorCharge(t);
                if(!fullFx && t+.00001f>=charge.ChargeEffectTimeSeconds){fullFx=true;SilvaEffects.PlayCharge(charge,body!=null?body.transform:l.transform,face,unit,lilyRenderer.sortingLayerID,actor.BodyRenderer.sortingOrder,Mathf.Max(0,t-charge.ChargeEffectTimeSeconds));}
                var act=input.Advance(Time.time,SpiritMenu.SlotHeld(slot));
                if(act.Kind==SilvaInputActionKind.ReleaseNormal || act.Kind==SilvaInputActionKind.ReleaseMax || act.Kind==SilvaInputActionKind.AutoReleaseMax) StartRelease(act);
            }
            if(release!=null)TickRelease();
            if(bufferSlot>=0){if(Time.time>bufferUntil)bufferSlot=-1;else if(!AttackLocked){int queued=bufferSlot;bufferSlot=-1;SpiritMenu.Instance.PressSilva(queued,l);}}
        }
        void ActorCharge(float t){
            bool ground=charge.Plane==SilvaPlane.Ground;float offset=ground?.1f:0f;
            float ahead=ground?Mathf.Min(charge.DirectionDashDistance,t*charge.DirectionDashSpeed):0;
            anchor=castFoot+new Vector3(face*(ground?ahead:50f)*unit,(ground?0:40f)*unit,0);
            bool loop=t+offset>=charge.StartSequenceSeconds;
            actor.Show(loop?charge.SourceSpiritLoop:charge.SourceSpiritStart,loop?t+offset-charge.StartSequenceSeconds:t+offset,loop,anchor,face,owner.SilvaSkeletonUnit,lilyRenderer);
        }
        internal void SampleLily(){
            if(forward){SilvaForward.SampleLily(owner,charge!=null,charge!=null?charge.Step:release.Step,Age);return;}
            if(charge!=null){float t=Age+.2f;float duration=owner.SilvaPoseDuration(charge.SourceLilyStart);bool loop=t>=duration;
                owner.SampleSilvaPose(loop?charge.SourceLilyLoop:charge.SourceLilyStart,loop,loop?t-duration:t);
            }else if(release!=null)owner.SampleSilvaPose(release.SourceLilyAnimation,false,Age);
        }
        void StartRelease(SilvaInputAction a){
            // Charge start and hold use root motion too. The hold has a constant root key,
            // so it adds no delta; retain the start phase's already travelled distance.
            float chargeSample=Mathf.Min(Age+(charge.Plane==SilvaPlane.Ground?.1f:0f),charge.StartSequenceSeconds);
            anchor+=actor.RootMotionOffset(charge.SourceSpiritStart,chargeSample);
            release=SilvaData.Get(a.Plane,a.Step,a.Tier);charge=null;start=Time.time;cueIndex=0;cadence.Reset();impactShown=false;
            hitAnchorSet=false;hitWindow.Reset();
            ClearReleaseFeet();var feet=new GameObject("Silva release feet");feet.layer=actor.BodyRenderer.gameObject.layer;releaseFeetRoot=feet.transform;releaseFeetRoot.position=anchor;
            SilvaImpact.Forget(releaseToken);releaseToken=new object();
            airFixedTime=float.NegativeInfinity;airVelocity=Vector2.zero;
            ResetForwardMotion();
            if(release.LilyResetVelocity && body!=null)body.velocity=Vector2.zero;
            ModLog.Info($"Silva release {a.Plane}/{a.Step}/{a.Tier} anim={release.SourceSpiritAnimation} held={a.ChargeSeconds:F3} face={face} foot={anchor} unit={unit:F5}");
        }
        void TickRelease(){
            float t=Age;
            if(releaseFeetRoot!=null)releaseFeetRoot.position=ReleaseFoot(t);
            if(!retired)actor.Show(release.SourceSpiritAnimation,release.SpiritActionEnd>0?Mathf.Min(t,release.SpiritActionEnd):t,false,anchor,face,owner.SilvaSkeletonUnit,lilyRenderer);
            if(!retired && release.SpiritActionEnd>0 && t>=release.SpiritActionEnd && bufferSlot<0){actor.Hide(true);retired=true;}
            while(cueIndex<release.Events.Count && release.Events[cueIndex].Time<=t){var e=release.Events[cueIndex++];
                if(e.Kind==SilvaEventKind.Audio)SilvaAudio.Play(e.SourceKey,t-e.Time);
                else SilvaEffects.PlayRelease(e,actor.BodyRenderer.transform,releaseFeetRoot,face,unit,lilyRenderer.sortingLayerID,actor.BodyRenderer.sortingOrder,t-e.Time);
            }
            if(hitWindow.Sample(t,release.HitFrom,release.HitTo)){
                if(hitWindow.Started){cadence.Reset();hitAnchorSet=false;}
                HitWindow();
            }
            if(t>=release.IgnoreGravitySeconds)SetGravity(false);
            if(t>=Mathf.Max(release.SpiritSequenceDuration,Mathf.Max(release.LockMoveSeconds,release.HitTo))){if(release.Plane==SilvaPlane.Ground)input.ResetGround();EndVisual(true);}
        }
        void HitWindow(){
            // SpawnBone=Feet, AttachBone=None: snapshot moved feet once at ability creation.
            if(!hitAnchorSet){hitAnchor=ReleaseFoot(Age);hitAnchorSet=true;}
            var p=release;Vector2 center=hitAnchor+new Vector3(face*p.HitOffset.X*unit,p.HitOffset.Z*unit,0f);
            Vector2 size=new Vector2(2*p.HitBaseHalfExtent.X*p.HitScale.X,2*p.HitBaseHalfExtent.Z*p.HitScale.Z)*unit;
            contacts.Clear();contactTargets.Clear();contactIds.Clear();Physics2D.OverlapBox(center,size,0f,enemyFilter,contacts);
            foreach(var c in contacts){var enemy=EleineBolt.ResolveDamageTarget(c);if(enemy==null || enemy.isDead)continue;
                int id=enemy.GetInstanceID();if(contactTargets.ContainsKey(id))continue;
                Vector2 from=(Vector2)hitAnchor+Vector2.up*Mathf.Min(size.y*.25f,50f*unit);Vector2 to=c.ClosestPoint(from);
                if(Physics2D.Linecast(from,to,1<<8).collider!=null)continue;
                // Source contact membership persists even when the host rejects damage.
                // Multiple colliders contribute only one actor contact.
                contactTargets.Add(id,enemy);contactIds.Add(id);
            }
            // The native hitbox tick uses scaled frame delta, including its first active tick.
            cadence.Sample(contactIds,Time.deltaTime,p.HitRetriggerSeconds,deliverContact,p.HitboxIgnoresReentry);
        }
        Vector3 ReleaseFoot(float local){return anchor+(release.SpiritRootMotion?actor.RootMotionOffset(release.SourceSpiritAnimation,
            release.SpiritActionEnd>0?Mathf.Min(local,release.SpiritActionEnd):local):Vector3.zero);}
        void ClearReleaseFeet(){if(releaseFeetRoot!=null)Destroy(releaseFeetRoot.gameObject);releaseFeetRoot=null;}
        void DeliverContact(int id){
            if(!contactTargets.TryGetValue(id,out var enemy) || enemy==null || enemy.IsInvincible || PlayerData.instance==null)return;
            var p=release;int before=enemy.hp;int damage=Mathf.Max(1,Mathf.RoundToInt(PlayerData.instance.GetInt("nailDamage")*p.DamageRate));
            SilvaImpact.Hit(enemy,new HitInstance{Source=actor.BodyRenderer.gameObject,AttackType=AttackTypes.Spell,DamageDealt=damage,Direction=face>0?0:180,Multiplier=1f,MagnitudeMultiplier=1f},releaseToken,p.HitRetriggerSeconds>0,p.Impact,unit,face);
            int after=enemy==null?0:enemy.hp;
            if(after<before){ModLog.Info($"Silva hit {p.SourceSpiritAnimation} target={enemy?.name} hp={before}->{after} t={Age:F3}");if(!impactShown && p.Impact.GroundShakeSeconds>0){impactShown=true;KnightImpactShake.Play("Silva "+p.SourceSpiritAnimation);}}
        }
        // Original Curve_CA_EaseOut_A and Curve_Summon_EaseOut have identical cubic keys.
        internal static float MotionCurve(float u){u=Mathf.Clamp01(u);float k=1f-u;return k*k*((1+2*u)-3.2951722f*u);}
        static float MotionIntegral(float u){u=Mathf.Clamp01(u);const float tangent=-3.2951722f;return u+tangent*u*u*.5f+(-3f-2f*tangent)*u*u*u/3f+(2f+tangent)*u*u*u*u*.25f;}
        internal static float MotionAverage(float age,float delta,float from,float to){
            if(!(delta>0f) || !(to>from) || float.IsNaN(age) || float.IsInfinity(age))return 0f;
            float a=Mathf.Max(from,age),b=Mathf.Min(to,age+delta);if(b<=a)return 0f;
            float duration=to-from;return duration*(MotionIntegral((b-from)/duration)-MotionIntegral((a-from)/duration))/delta;
        }
        internal bool ApplyPhysics(object h){
            if(owner==null || body==null || !ReferenceEquals(h,HeroController.instance) || !MoveLocked || !CanControl(owner))return false;
            AttackPatch.ReleaseHover();
            bool air=charge!=null?charge.Plane==SilvaPlane.Air:release.Plane==SilvaPlane.Air;
            float physicsAge=Time.inFixedTimeStep?Mathf.Max(0f,Time.fixedTime-start):Age;
            if(air && (charge!=null || physicsAge<release.IgnoreGravitySeconds)){
                SetGravity(true);body.velocity=charge!=null?Vector2.zero:AirVelocity();
            }else{SetGravity(false);body.velocity=new Vector2(forward?ForwardVelocity():0,body.velocity.y);}
            return true;
        }
        Vector2 AirVelocity(){
            if(Time.inFixedTimeStep && airFixedTime!=Time.fixedTime){
                airFixedTime=Time.fixedTime;float dt=Time.fixedDeltaTime;
                // The next physics boundary anchors this interval to the release clock. Integrate
                // a clipped interval rather than point-sampling the curve once per render tick.
                float at=Mathf.Max(0f,Time.fixedTime-start);
                float factor=MotionAverage(at,dt,release.LilyMoveFrom,release.LilyMoveTo);
                airVelocity=new Vector2(face*release.LilyMoveVelocity.X,release.LilyMoveVelocity.Z)*unit*factor;
            }
            return airVelocity;
        }
        void ResetForwardMotion(){forwardElapsed=0f;forwardVelocity=0f;forwardFixedTime=float.NegativeInfinity;}
        float ForwardVelocity(){
            // LockMovePostfix also runs on input/update methods. Only one sample per physics step
            // advances the source curve; those other calls preserve the pending physics velocity.
            if(Time.inFixedTimeStep && forwardFixedTime!=Time.fixedTime){
                forwardFixedTime=Time.fixedTime;
                float dt=Time.fixedDeltaTime;
                forwardVelocity=SilvaForward.MoveVelocityAt(charge!=null,forwardElapsed,face,unit,heroCollider,dt);
                forwardElapsed+=dt;
            }
            return forwardVelocity;
        }
        void SetGravity(bool on){if(body==null){freezeGravity=false;return;}if(on){if(!freezeGravity){formerGravity=body.gravityScale;freezeGravity=true;}body.gravityScale=0;}
            else if(freezeGravity){if(body.gravityScale==0)body.gravityScale=formerGravity;freezeGravity=false;}}
        void EndVisual(bool retire){SetGravity(false);ClearReleaseFeet();if((charge!=null||release!=null)&&actor!=null&&!retired)actor.Hide(retire);SilvaImpact.Forget(releaseToken);releaseToken=null;charge=null;release=null;forward=false;ResetForwardMotion();cadence.Reset();}
        internal void CancelCast(){bufferSlot=-1;input.Interrupt(Time.time);input.ResetGround();EndVisual(false);}
    }
}
