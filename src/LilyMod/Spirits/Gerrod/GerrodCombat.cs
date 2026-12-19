using System;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod
{
    [DefaultExecutionOrder(-8990)]
    internal sealed class GerrodCombat:MonoBehaviour
    {
        readonly GerrodChain chain=new GerrodChain();
        readonly GerrodEffects effects=new GerrodEffects();
        readonly GerrodActionClock spiritClock=new GerrodActionClock();
        readonly GerrodAirGate airGate=new GerrodAirGate();
        internal float GravityFrom=>airGate.ReleasedFrom;
        internal int EffectCues=>effects.EffectCues;
        internal int ShakeCues=>effects.ShakeCues;
        internal int OmittedDistortionEmitters=>effects.OmittedDistortionEmitters;
        readonly HashSet<int> contacted=new HashSet<int>();
        readonly List<Collider2D> contacts=new List<Collider2D>(24);
        readonly SilvaAbilityWindow window=new SilvaAbilityWindow();
        ContactFilter2D filter;
        GerrodActor actor;LilyActor owner;Rigidbody2D body;MeshRenderer lilyRenderer;
        GerrodAttack attack;
        int soundIndex;
        internal int SoundCues {get;private set;}
        float start,unit,commandDuration,dashDuration,formerGravity,rootAge,lastFixed=float.NegativeInfinity;
        Vector3 anchor,dashFrom,hitAnchor;Vector2 rootVelocity;float airVelocity;
        int face,scene,slot,health,bufferSlot=-1,bufferSet,bufferFace;
        float bufferUntil;bool bufferForward,gravityHeld,wasAir,retired,hitAnchorSet;
        internal float Age=>Mathf.Max(0,Time.time-start);
        internal float SpiritAge=>(float)spiritClock.Age(Time.timeAsDouble);
        internal float ActionAge=>Mathf.Max(0,SpiritAge-dashDuration);
        internal bool SpiritHitStopped=>attack!=null&&spiritClock.Stopped(Time.timeAsDouble);
        internal int SuccessfulHits {get;private set;}
        internal int BalanceGeneration {get;private set;}
        internal GerrodAttack Current=>attack;
        internal bool AttackLocked=>attack!=null&&Age<attack.AttackUntil;
        internal bool AllInputLocked=>attack!=null&&Age<attack.AllInputUntil;
        internal bool MoveLocked=>attack!=null&&Age<(attack.Air?.9f:commandDuration);
        internal bool AirExhausted=>chain.AirExhausted;
        internal bool HasPose(LilyActor l)=>attack!=null&&owner==l&&l!=null&&!l.SpiritUnavailable&&!l.AtRest&&!l.PoundActive&&Age<commandDuration;
        internal void Warm(){if(actor==null)actor=GerrodActor.Create(gameObject);GerrodAudio.Warm();GerrodEffects.Warm();GerrodImpact.Warm();}
        void Awake(){filter=new ContactFilter2D();filter.SetLayerMask(1<<11);filter.useTriggers=true;}
        void OnEnable(){UnityEngine.SceneManagement.SceneManager.activeSceneChanged+=SceneChanged;}
        void SceneChanged(UnityEngine.SceneManagement.Scene before,UnityEngine.SceneManagement.Scene after){
            CancelCast();chain.ResetAll();GerrodCascade.ClearAll();GerrodImpact.ClearAll();GerrodAudio.StopPlayback();owner=null;
        }
        static bool Controllable(LilyActor l){var h=HeroController.instance;return l!=null&&h!=null&&h.isActiveAndEnabled&&!h.controlReqlinquished&&!h.cState.transitioning&&!l.SpiritSummonSwimming;}
        static int Health(){var p=PlayerData.instance;return p==null?int.MaxValue:p.health+p.healthBlue;}
        internal bool Begin(LilyActor l,int requestedSlot,bool forward,int requestedFace)
        {
            if(l==null||!l.isActiveAndEnabled||l.AtRest||l.PoundActive||l.SpiritUnavailable||AttackLocked||!Controllable(l))return false;
            Warm();if(actor==null||!actor.Ready)return false;
            bool air=l.SpiritAir;
            if(owner!=l||scene!=l.gameObject.scene.handle){CancelCast();chain.ResetAll();}
            else if(wasAir&&!air)chain.ResetAir();
            var next=chain.Select(Time.time,air,forward);if(next==null)return false;
            float duration=l.GerrodPoseDuration(next.LilyClip)-next.LilyStart;if(duration<=0)return false;
            SetGravity(false);owner=l;scene=l.gameObject.scene.handle;body=l.GetComponentInParent<Rigidbody2D>();lilyRenderer=l.GetComponent<MeshRenderer>();
            face=requestedFace<0?-1:1;unit=l.SpiritSkeletonUnit/(.2f*1.196f);
            if(face>0)HeroController.instance.FaceRight();else HeroController.instance.FaceLeft();
            attack=next;slot=requestedSlot;commandDuration=duration;start=Time.time;wasAir=air;health=Health();
            BalanceGeneration++;
            soundIndex=0;SoundCues=0;
            spiritClock.Reset(Time.timeAsDouble);airGate.Reset();SuccessfulHits=0;
            bufferSlot=-1;hitAnchorSet=false;contacted.Clear();window.Reset();retired=false;dashDuration=0;rootAge=0;lastFixed=float.NegativeInfinity;rootVelocity=Vector2.zero;airVelocity=0;
            anchor=l.SpiritSkeletonOrigin+new Vector3(face*next.SpawnX*unit,0,0);
            if(next==GerrodData.GroundB){
                dashFrom=anchor;anchor=l.SpiritSkeletonOrigin+new Vector3(-face*20*unit,0,0);
                dashDuration=Mathf.Abs(anchor.x-dashFrom.x)/(2000*unit);
            }
            chain.Commit(next,Time.time,duration);
            if(air&&body!=null){body.velocity=Vector2.zero;SetGravity(true);}
            owner.BeginGerrodPose(next,face);
            SampleActor();effects.Begin(next,actor,face,unit);ModLog.Info($"Gerrod begin {next.Branch} face={face} segment={next.Start:F3}-{next.End:F3} dash={dashDuration:F3} duration={duration:F3}");return true;
        }
        internal void Buffer(int requestedSlot,bool forward,int facing)
        {
            bufferSlot=requestedSlot;bufferUntil=Time.time+GerrodData.BufferSeconds;
            bufferSet=SpiritMenu.Instance.Loadout.ActiveSet;bufferForward=forward;bufferFace=facing;
        }
        void Update()
        {
            var l=LilyActor.Instance;
            if(owner!=null&&(l!=owner||scene!=owner.gameObject.scene.handle||!owner.isActiveAndEnabled||owner.AtRest||owner.PoundActive||owner.PogoAttackActive||owner.SpiritUnavailable||!Controllable(owner))){CancelCast();}
            if(l==null||Time.timeScale<=0||SpiritMenu.Instance==null||SpiritMenu.Instance.Open)return;
            if(owner==l){
                if(wasAir&&!l.SpiritAir){if(attack!=null&&attack.Air)CancelCast();chain.ResetAir();}
                wasAir=l.SpiritAir;
            }
            if(attack!=null){
                int hp=Health();if(hp<health)CancelCast();health=hp;
                if(attack!=null){
                    if(attack.Air)airGate.Tick(Age,Time.deltaTime,attack.GravityUntil);
                    SampleActor();
                    TickSounds();
                    if(Age>=dashDuration)effects.Tick(attack,ActionAge);
                    if(Age>=dashDuration&&window.Sample(ActionAge,attack.HitFrom,attack.HitTo))Hit();
                    // Equipped Gerrod owns its source air gravity throughout
                    // the entry; cancellation/end returns the host setting.
                    // Native spirit retirement starts at its own command endpoint.
                    // Lily can retain her longer finishing pose after the spirit fades.
                    if(!retired&&ActionAge>=attack.Duration){effects.Detach(false);actor.Hide(true);retired=true;}
                    if(Age>=commandDuration)SetGravity(false);
                    if(Age>=commandDuration&&ActionAge>=attack.Duration){SetGravity(false);attack=null;chain.Interrupt();}
                }
            }
            if(bufferSlot>=0){
                var menu=SpiritMenu.Instance;
                if(Time.time>bufferUntil||menu.Loadout.ActiveSet!=bufferSet||!menu.GerrodEquipped(bufferSlot))bufferSlot=-1;
                else if(!AttackLocked&&menu.CanDispatch(bufferSlot)){
                    int queued=bufferSlot;bufferSlot=-1;
                    menu.PressGerrod(queued,l,bufferForward,bufferFace);
                }
            }
        }
        void SampleActor()
        {
            if(retired||attack==null)return;
            bool reposition=SpiritAge<dashDuration;
            Vector3 p=reposition?Vector3.Lerp(dashFrom,anchor,SpiritAge/dashDuration):anchor;
            actor.Show(attack.SpiritClip,reposition?0:attack.SampleTime(ActionAge),false,p,face,owner.SpiritSkeletonUnit,lilyRenderer,!reposition);
        }
        internal void SampleLily(){if(attack!=null)owner.SampleGerrodPose(attack,Age,face);}
        void TickSounds()
        {
            if(Age<dashDuration||!GerrodSoundTimeline.Clips.TryGetValue(attack.SpiritClip,out var cues))return;
            float clipTime=attack.SampleTime(ActionAge);
            while(soundIndex<cues.Length&&cues[soundIndex].Time<=clipTime){
                var cue=cues[soundIndex++];if(cue.Time<attack.Start||cue.Time>attack.End)continue;
                if(GerrodAudio.Play(cue.Key,Mathf.Max(0,ActionAge-(cue.Time-attack.Start))))SoundCues++;
            }
        }
        void Hit()
        {
            if(!hitAnchorSet){hitAnchor=actor.Feet;hitAnchorSet=true;}
            Vector3 feet=attack.FollowHitRoot?actor.Feet:hitAnchor;
            Vector2 center=feet+new Vector3(face*attack.HitX*unit,attack.HitY*unit,0);
            Vector2 size=new Vector2(100*attack.HitScaleX,100*attack.HitScaleY)*unit;
            contacts.Clear();Physics2D.OverlapBox(center,size,0,filter,contacts);
            foreach(var collider in contacts){
                var enemy=EleineBolt.ResolveDamageTarget(collider);if(enemy==null||enemy.isDead)continue;
                int id=enemy.GetInstanceID();if(contacted.Contains(id))continue;
                Vector2 from=(Vector2)feet+Vector2.up*50*unit;
                // Host terrain admission follows the existing equipped-spirit adapter.
                if(Physics2D.Linecast(from,collider.ClosestPoint(from),1<<8).collider!=null)continue;
                contacted.Add(id);if(enemy.IsInvincible||PlayerData.instance==null)continue;
                int before=enemy.hp;
                string hitSound=GerrodImpactAudio.TargetKey(enemy);
                var recoil=enemy.GetComponent<Recoil>();bool alreadyRecoiling=recoil!=null&&recoil.IsRecoiling;
                enemy.Hit(new HitInstance{Source=actor.BodyRenderer.gameObject,AttackType=AttackTypes.Spell,DamageDealt=Mathf.Max(1,Mathf.RoundToInt(PlayerData.instance.GetInt("nailDamage")*attack.DamageRate)),Direction=face>0?0:180,Multiplier=1,MagnitudeMultiplier=attack==GerrodData.GroundB?0:1});
                if(enemy==null||enemy.hp<before){
                    SuccessfulHits++;GerrodImpactAudio.Success(hitSound,false);GerrodImpact.Success(enemy,attack,unit,face,alreadyRecoiling);
                    spiritClock.Hold(Time.timeAsDouble,GerrodImpact.StopSeconds(attack));
                }
                ModLog.Info($"Gerrod hit {attack.Branch} hp={before}->{(enemy==null?0:enemy.hp)} action={ActionAge:F4}");
            }
        }
        internal bool ApplyPhysics(object hero)
        {
            if(attack==null||body==null||owner==null||Age>=commandDuration||!ReferenceEquals(hero,HeroController.instance)||!Controllable(owner))return false;
            AttackPatch.ReleaseHover();
            bool fixedTick=Time.inFixedTimeStep&&lastFixed!=Time.fixedTime;
            if(fixedTick){
                lastFixed=Time.fixedTime;float dt=Time.fixedDeltaTime,age=Mathf.Max(0,Time.fixedTime-start);
                float end=Mathf.Max(rootAge,Mathf.Min(age,commandDuration));
                float weight=Mathf.Clamp01(end/GerrodData.LilyBlendSeconds);
                rootVelocity=dt>0?(owner.GerrodRootAt(attack,end,face)-owner.GerrodRootAt(attack,rootAge,face))*(weight/dt):Vector2.zero;
                if(attack.Air)airVelocity=airGate.VelocityTo(end,dt)*unit;
                rootAge=end;
            }
            // LockMoveInput ends at .9, but the source animation still extracts
            // motion until its end. Add this tick's root to normal host movement
            // without locking the input or counting it again in Update hooks.
            if(attack.Air)SetGravity(true);
            if(!MoveLocked){
                var velocity=body.velocity;if(fixedTick)velocity.x+=rootVelocity.x;
                if(attack.Air)velocity.y=airVelocity+rootVelocity.y;body.velocity=velocity;return false;
            }
            body.velocity=new Vector2(rootVelocity.x,attack.Air?airVelocity+rootVelocity.y:body.velocity.y);return true;
        }
        void SetGravity(bool enabled)
        {
            if(body==null){gravityHeld=false;return;}
            if(enabled){if(!gravityHeld){formerGravity=body.gravityScale;gravityHeld=true;}body.gravityScale=0;}
            else if(gravityHeld){if(body.gravityScale==0)body.gravityScale=formerGravity;gravityHeld=false;}
        }
        internal void ResetAirborneBudget(LilyActor l,string source)
        {
            if(owner!=l)return;CancelCast();chain.ResetAir();ModLog.Info("Gerrod air reset "+source);
        }
        internal void CancelCast(){effects.Detach(true);SetGravity(false);bufferSlot=-1;chain.Interrupt();if(actor!=null)actor.Hide();retired=true;attack=null;contacted.Clear();rootVelocity=Vector2.zero;}
        void OnDisable(){UnityEngine.SceneManagement.SceneManager.activeSceneChanged-=SceneChanged;CancelCast();chain.ResetAll();GerrodCascade.ClearAll();GerrodImpact.ClearAll();GerrodAudio.StopPlayback();owner=null;}
        void OnDestroy(){GerrodCascade.ReleaseResources();GerrodMaterial.Release();}
    }
}
