using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod
{
    // 首轮运行时适配：原始Spine动画；世界比例、伤害与弹体美术尚待实战还原。
    public sealed class EleineActor : MonoBehaviour
    {
        Spine.Skeleton skeleton;
        Spine.AnimationState state;
        Mesh mesh;
        MeshRenderer renderer;
        Material material;
        Texture2D texture;
        float[] world=new float[4096];
        readonly List<Vector3> vertices=new List<Vector3>();
        readonly List<Vector2> uvs=new List<Vector2>();
        readonly List<Color32> colors=new List<Color32>();
        readonly List<int> indices=new List<int>();
        float endAt,fireAt,face;
        bool fired,ready;
        int combo;
        int castStage;
        float castStarted;
        int nextCastEvent;
        readonly List<Vector3> castOffsets=new List<Vector3>();
        readonly List<WitchFx> castEffects=new List<WitchFx>();
        readonly List<GameObject> castAnchors=new List<GameObject>();
        Vector3 HandPosition()
        {
            var bone=skeleton.FindBone("Hand_L");
            if(bone==null) return renderer.transform.position;
            return renderer.transform.position+new Vector3((bone.WorldX-skeleton.RootBone.WorldX)*.0042f*-face,(bone.WorldY-skeleton.RootBone.WorldY)*.0042f,0);
        }
        void ClearCastEffects(bool cancel=false)
        {
            foreach(var fx in castEffects) if(fx!=null)
            {
                if(cancel)fx.Stop(true);
                else fx.transform.SetParent(null,true);
            }
            foreach(var anchor in castAnchors) if(anchor!=null) Destroy(anchor);
            castEffects.Clear();castAnchors.Clear();castOffsets.Clear();
        }
        void PlayCastEffect(FxCastEvent evt,float lateness)
        {
            var anchor=new GameObject(evt.attach?"EleineHandAura":"EleineStaffSwing");
            var offset=new Vector3(evt.offset.x*face,evt.offset.y,0)*.005f;
            anchor.transform.position=HandPosition()+offset;
            // B段原始负X缩放在当前二维UV投影中使光弧扫动与法杖相反。
            // 仅反转B段挥杖光弧，不动蓄能、A/C段或角色朝向。
            float sweepMirror=castStage==1 && evt.system==3?-1f:1f;
            anchor.transform.localScale=new Vector3(evt.scale.x*face*sweepMirror,evt.scale.y,1);
            anchor.transform.rotation=Quaternion.Euler(0,0,evt.rotation*face);
            var fx=WitchFx.Create(anchor.transform,evt.system,renderer,float.PositiveInfinity,lateness);
            if(evt.system==3){
                // Original PS_S5010_A_01 Distortion/MI_Yugami100, not a knight emitter preset.
                // Match the visible swing anchor, handedness, scale and notification age.
                float waveUnits=.005f*LilyPlugin.EleineStaffFxScale;
                var scale=anchor.transform.lossyScale;
                DistortionFx.Spawn("ps_s5010_a_01",anchor.transform.position,
                    new Vector3(scale.x*waveUnits,scale.y*waveUnits,1),anchor.transform.rotation,renderer,lateness);
            }
            castEffects.Add(fx);
            if(evt.attach) { castAnchors.Add(anchor);castOffsets.Add(offset); }
            else { fx.transform.SetParent(null,true);Destroy(anchor); }
        }
        void UpdateCastEffects()
        {
            float elapsed=state.GetCurrent(0)?.TrackTime ?? (Time.time-castStarted+EleineComboData.AnimationStart);
            var events=WitchFxData.CastEvents[castStage];
            while(nextCastEvent<events.Length && elapsed>=events[nextCastEvent].time) {
                var evt=events[nextCastEvent++];
                PlayCastEffect(evt,Mathf.Max(0,elapsed-evt.time));
            }
            for(int i=0;i<castAnchors.Count;i++)
                if(castAnchors[i]!=null)castAnchors[i].transform.position=HandPosition()+castOffsets[i];
        }
        float previousCast=-10;
        float lockUntil, hoverUntil;
        bool castAir;
        int airCasts;
        public bool Busy => ready && Time.time<lockUntil;
        public float HudRecoveryStarted => castStarted;
        public float HudRecoveryReadyAt => lockUntil;
        public bool HudAirExhausted => LilyActor.Instance!=null && LilyActor.Instance.SpiritAir && EleineComboData.AirExhausted(airCasts);
        public bool Hover => ready && castAir && Time.time<hoverUntil;
        public void CancelCast()
        {
            if(renderer!=null) SpiritRetirementFx.Clear(renderer);
            ClearCastEffects(true);
            lockUntil=hoverUntil=endAt=0; fired=true; combo=0;
            if(LilyActor.Instance!=null) LilyActor.Instance.CancelSpiritSummon();
            AttackPatch.ReleaseHover();
            if(renderer!=null) renderer.enabled=false;
        }
        void OnDisable() { CancelCast(); }
        public static EleineActor Create(GameObject owner)
        { return owner.AddComponent<EleineActor>(); }
        void Awake()
        {
            try
            {
                string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","eleine");
                var atlas=new Spine.Atlas(new StreamReader(Path.Combine(dir,"s5040_witch.atlas")),dir,new LilyActor.NullTextureLoader());
                var binary=new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas));
                Spine.SkeletonData data;
                using(var stream=File.OpenRead(Path.Combine(dir,"s5040_witch.skel"))) data=binary.ReadSkeletonData(stream);
                skeleton=new Spine.Skeleton(data); var skin=new Spine.Skin("eleine");
                foreach(var s in data.Skins) skin.AddSkin(s);
                skeleton.SetSkin(skin); skeleton.SetSlotsToSetupPose();
                state=new Spine.AnimationState(new Spine.AnimationStateData(data));
                texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
                if(!LilyActor.LoadPngStatic(texture,File.ReadAllBytes(Path.Combine(dir,"s5040_witch.png")))) throw new Exception("Eleine texture load failed");
                texture.wrapMode=TextureWrapMode.Clamp;
                material=new Material(Shader.Find("Sprites/Default")){mainTexture=texture};
                var visual=new GameObject("EleineSpine"); visual.transform.SetParent(transform,false);
                mesh=new Mesh(); visual.AddComponent<MeshFilter>().sharedMesh=mesh;
                renderer=visual.AddComponent<MeshRenderer>(); renderer.sharedMaterial=material; renderer.enabled=false;
                SpiritWarmAura.Attach(renderer); ready=true;
            }
            catch(Exception e) { ModLog.Error("Eleine init: "+e); }
        }
        public bool Cast(LilyActor lily)
        {
            if(!ready || Busy || Time.timeScale<=0f || lily==null || lily.AtRest || lily.ExclusiveAttackLocked) return false;
            if(lily.SpiritUnavailable) return false;
            bool air=lily.SpiritAir;
            if(!air) airCasts=0;
            // Max-level chain: A,B,A,B,C; one projectile and one use per accepted input.
            // Retain bounded airborne casting, now one full five-step chain.
            if(air && EleineComboData.AirExhausted(airCasts)) return false;
            if(Time.time-previousCast>EleineComboData.ComboResetGap || air!=castAir) combo=0;
            ClearCastEffects();
            int step=combo; combo=(combo+1)%EleineComboData.Count;
            int stage=EleineComboData.Stage(step); previousCast=Time.time;
            castStage=stage;castStarted=Time.time;nextCastEvent=0;
            castAir=air; if(air) airCasts++;
            lockUntil=Time.time+EleineComboData.Recovery(step);
            // .10s between-cast hover bridge is retained host input sampling grace.
            hoverUntil=air?Time.time+EleineComboData.HoverDuration(step,airCasts):0;
            lily.BeginSpiritSummon(stage,air,lockUntil-Time.time);
            face=lily.SpiritFacing;
            SpiritRetirementFx.Reappear(renderer);
            renderer.transform.position=lily.transform.position+new Vector3(.45f*face,.65f,SpiritSorting.BehindZ);
            var source=lily.GetComponent<MeshRenderer>();
            renderer.sortingLayerID=source.sortingLayerID; renderer.sortingOrder=source.sortingOrder;
            var track=state.SetAnimation(0,"s5040_Witch/attack_"+(char)('A'+stage),false);
            track.TrackTime=EleineComboData.AnimationStart;
            state.Apply(skeleton); skeleton.UpdateWorldTransform();
            fireAt=Time.time+EleineComboData.FireDelay(step);
            endAt=Time.time+Mathf.Max(EleineComboData.Recovery(step),track.Animation.Duration-EleineComboData.AnimationStart);
            fired=false; renderer.enabled=true;
            return true;
        }
        void Update()
        {
            if(!ready) return;
            var lily=LilyActor.Instance;
            if(lily==null || lily.SpiritUnavailable) { CancelCast(); return; }
            if(!lily.SpiritAir) { airCasts=0; hoverUntil=0; }
            if(!renderer.enabled) return;
            float audioPrevious=state.GetCurrent(0)?.TrackTime ?? 0f;
            state.Update(Time.deltaTime); state.Apply(skeleton); skeleton.UpdateWorldTransform();
            var audioTrack=state.GetCurrent(0);
            if(audioTrack!=null)SpiritAudio.Tick("witch",audioTrack.Animation.Name.Substring(audioTrack.Animation.Name.LastIndexOf('/')+1),audioPrevious,audioTrack.TrackTime);
            UpdateCastEffects();
            if(!fired && Time.time>=fireAt)
            {
                fired=true;
                float muzzleForward,muzzleUp;
                EleineProjectileMotion.SpawnOffset(castStage,out muzzleForward,out muzzleUp);
                EleineBolt.Spawn(lily.transform.position+new Vector3(muzzleForward*face,muzzleUp,SpiritSorting.BehindZ),face,castStage,renderer.transform.position);
            }
            if(Time.time>=endAt) { SpiritRetirementFx.SoftReturn(renderer,renderer.transform.position,"s5040"); ClearCastEffects(); renderer.enabled=false; return; }
            vertices.Clear(); uvs.Clear(); colors.Clear(); indices.Clear();
            var root=skeleton.RootBone;
            foreach(var slot in skeleton.DrawOrder)
            {
                if(slot.Attachment==null || slot.A<.004f) continue;
                float[] uv; int[] tri; int count;
                var region=slot.Attachment as Spine.RegionAttachment;
                var attachment=slot.Attachment as Spine.MeshAttachment;
                if(region!=null) { region.ComputeWorldVertices(slot.Bone,world,0); uv=region.UVs; tri=new[]{0,1,2,0,2,3}; count=4; }
                else if(attachment!=null)
                { count=attachment.WorldVerticesLength/2; if(world.Length<count*2) world=new float[count*2]; attachment.ComputeWorldVertices(slot,world); uv=attachment.UVs; tri=attachment.Triangles; }
                else continue;
                int start=vertices.Count;
                float alpha=slot.A; // The shared retirement snapshot owns the fade after this cast.
                for(int k=0;k<count;k++)
                {
                    vertices.Add(new Vector3((world[k*2]-root.WorldX)*.0042f*-face,(world[k*2+1]-root.WorldY)*.0042f,0));
                    uvs.Add(new Vector2(uv[k*2],1-uv[k*2+1]));
                    colors.Add(new Color(slot.R,slot.G,slot.B,alpha));
                }
                foreach(int t in tri) indices.Add(start+t);
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetUVs(0,uvs); mesh.SetColors(colors); mesh.SetTriangles(indices,0); mesh.RecalculateBounds();
        }
        void OnDestroy() { if(renderer!=null) {SpiritRetirementFx.Clear(renderer); Destroy(renderer.gameObject);} if(mesh!=null) Destroy(mesh); if(material!=null) Destroy(material); if(texture!=null) Destroy(texture); }
    }
    public sealed class EleineBolt : MonoBehaviour
    {
        Vector2 direction; float speed,age; int stage; HealthManager target;
        Collider2D targetCollider; Rigidbody2D targetBody;
        Vector2 previousTargetPosition; bool targetPositionReady;
        WitchFx effect;
        bool impactPending;
        // Verified against the installed game's GlobalEnums.PhysLayers.
        const int TerrainLayer=8, EnemyLayer=11;
        const int CollisionMask=(1<<TerrainLayer)|(1<<EnemyLayer);
        public static void Spawn(Vector3 position,float facing,int stage,Vector3 invokerPosition)
        {
            var go=new GameObject("EleineHomingBolt"); go.transform.position=position;
            var bolt=go.AddComponent<EleineBolt>();
            bolt.stage=stage; bolt.speed=EleineProjectileMotion.InitialSpeed(stage);
            bolt.direction=new Vector2(facing,0); bolt.Acquire(invokerPosition);
            go.transform.rotation=Quaternion.Euler(0,0,facing<0?180f:0f);
            var lily=LilyActor.Instance;
            // C inherits PS_S5040_A, but retains its independent motion parameters.
            // Source MaxExecutionTime controls movement and emitter deactivation.
            // Launch remains horizontal; source SnapInitRotationToTarget=false.
            bolt.effect=WitchFx.Create(go.transform,0,lily!=null?lily.GetComponent<MeshRenderer>():null,EleineProjectileMotion.Lifetime(stage));
        }
        void Acquire(Vector3 invokerPosition)
        {
            // HomingBase.GetHomingTarget calls GetClosestEnemyOfActor(GetInvoker()).
            // Host mapping: the casting spirit anchor, not the offset projectile.
            float best=EleineProjectileMotion.SearchRange;
            foreach(var hm in FindObjectsOfType<HealthManager>())
            {
                if(hm.hp<=0 || !hm.gameObject.activeInHierarchy || hm.IsInvincible) continue;
                var aimCollider=FindAimCollider(hm);
                if(aimCollider==null)continue;
                Vector2 aim=aimCollider!=null?(Vector2)aimCollider.bounds.center:(Vector2)hm.transform.position;
                Vector2 delta=aim-(Vector2)invokerPosition;
                if(Vector2.Dot(delta,direction)<=0 || delta.magnitude>=best) continue;
                if(Physics2D.Linecast(invokerPosition,aim,1<<8).collider!=null) continue;
                best=delta.magnitude; target=hm;targetCollider=aimCollider;
                targetBody=aimCollider!=null?aimCollider.attachedRigidbody:hm.GetComponent<Rigidbody2D>();
                previousTargetPosition=aim;targetPositionReady=true;
            }
        }
        // Cross-game target-component adapter: prefer a damage collider on the
        // HealthManager itself, then a child damage collider, otherwise root.
        // EL defaults to the enemy root component, but enemy BP may override it.
        static Collider2D FindAimCollider(HealthManager hm)
        {
            var direct=hm.GetComponent<Collider2D>();
            if(ResolveDamageTarget(direct)==hm)return direct;
            Collider2D fallback=null;
            foreach(var c in hm.GetComponentsInChildren<Collider2D>()) {
                if(ResolveDamageTarget(c)!=hm)continue;
                if(!c.isTrigger)return c;
                if(fallback==null)fallback=c;
            }
            return fallback;
        }
        // Real hurtboxes may be triggers. Reject sensor/weapon layers rather
        // than rejecting every trigger under an enemy HealthManager hierarchy.
        internal static HealthManager ResolveDamageTarget(Collider2D collider)
        {
            if(collider==null||!collider.enabled||!collider.gameObject.activeInHierarchy||collider.gameObject.layer!=EnemyLayer)return null;
            var health=collider.GetComponentInParent<HealthManager>();
            return health!=null&&health.hp>0&&health.gameObject.activeInHierarchy?health:null;
        }
        void Update()
        {
            // Keep one rendered contact frame; never sweep or deal damage again.
            if(impactPending){Destroy(gameObject);return;}
            float lifetime=EleineProjectileMotion.Lifetime(stage);
            if(age>=lifetime || LilyActor.Instance==null || LilyActor.Instance.ProjectileOwnerUnavailable) { Destroy(gameObject); return; }
            float dt=Mathf.Min(Time.deltaTime,lifetime-age);
            if(dt<=0f) return;
            age+=dt;
            // Native updates speed before calculating prediction time or movement.
            float distance=EleineProjectileMotion.Advance(stage,ref speed,dt);
            if(target!=null && target.hp>0 && target.gameObject.activeInHierarchy)
            {
                Vector2 aim=targetCollider!=null?(Vector2)targetCollider.bounds.center:(Vector2)target.transform.position;
                Vector2 targetVelocity=targetBody!=null?targetBody.linearVelocity:
                    targetPositionReady?(aim-previousTargetPosition)/Mathf.Max(Time.deltaTime,1e-6f):Vector2.zero;
                previousTargetPosition=aim;targetPositionReady=true;
                Vector2 delta=aim-(Vector2)transform.position;
                float px,py,nx,ny;
                EleineProjectileMotion.PredictedSeparation(delta.x,delta.y,targetVelocity.x,targetVelocity.y,speed,out px,out py);
                EleineProjectileMotion.Turn(direction.x,direction.y,px,py,dt,out nx,out ny);
                direction=new Vector2(nx,ny);
            }
            // This host angle carries forward only. WitchFx reconstructs the
            // source yaw/pitch basis separately so leftward local Z stays up.
            transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(direction.y,direction.x)*Mathf.Rad2Deg);
            if(MoveAndCollide(distance))return;
            if(age>=lifetime) Destroy(gameObject);
        }
        internal bool MoveAndCollide(float distance)
        {
            if(impactPending)return true;
            var hits=Physics2D.CircleCastAll(transform.position,.12f,direction,distance,CollisionMask);
            Array.Sort(hits,(a,b)=>a.distance.CompareTo(b.distance));
            foreach(var hit in hits)
            {
                if(hit.collider==null) continue;
                bool terrain=hit.collider.gameObject.layer==TerrainLayer&&!hit.collider.isTrigger;
                var hm=terrain?null:ResolveDamageTarget(hit.collider);
                if(!terrain&&hm==null)continue;
                // Sweep to the projectile-center contact position, not its old
                // frame origin. Freeze this frame so high-speed bolts visibly
                // reach the body before disappearing on the following Update.
                var contact=hit.centroid;
                transform.position=new Vector3(contact.x,contact.y,transform.position.z);
                impactPending=true;
                PlayImpact(hit.point,hm);
                if(hm!=null)hm.Hit(new HitInstance{Source=gameObject,AttackType=AttackTypes.Spell,DamageDealt=SpiritDamage.Eleine(stage),Direction=direction.x>=0?0:180,Multiplier=1f,MagnitudeMultiplier=1f});
                return true;
            }
            transform.position+=(Vector3)(direction*distance);
            return false;
        }
        void PlayImpact(Vector3 point,HealthManager enemy)
        {
            // Source AE_FXOnTrigger1 = PS_Hit_Sp_Projectile_01.
            // Enemy-only AE_FXOnTrigger_Enemies = PS_Liquid02, attached and aimed at target.
            var anchor=new GameObject("WitchImpactAnchor");anchor.transform.position=point;
            var lily=LilyActor.Instance;var source=lily!=null?lily.GetComponent<MeshRenderer>():null;
            var burst=WitchFx.Create(anchor.transform,4,source,float.PositiveInfinity);
            burst.transform.SetParent(null,true);
            if(enemy!=null&&!enemy.IsInvincible){
                Vector2 aim=enemy.transform.position-point;if(aim.sqrMagnitude<1e-6f)aim=direction;
                anchor.transform.rotation=Quaternion.Euler(0,0,Mathf.Atan2(aim.y,aim.x)*Mathf.Rad2Deg);
                var liquid=WitchFx.Create(anchor.transform,5,source,float.PositiveInfinity);
                liquid.transform.SetParent(enemy.transform,true);
            }
            Destroy(anchor);
        }
        void OnDestroy() { if(effect!=null) effect.Stop(); }
    }
}
