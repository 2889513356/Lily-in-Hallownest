using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace LilyMod
{
    // EL s2102: manual summon, BT face/action sequence, and independent released shots.
    public sealed class WesternMerchantActor : MonoBehaviour
    {
        Spine.Skeleton _skeleton, _eventSkeleton;
        Spine.AnimationState _state; Spine.SkeletonData _data;
        WesternMerchantAnimation _rootMotion;
        Mesh _mesh; MeshRenderer _visual; Material _material; Texture2D _texture;
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<Color> _colors = new List<Color>();
        readonly List<int> _triangles = new List<int>();
        readonly List<WesternMerchantProjectile> _projectiles = new List<WesternMerchantProjectile>();
        float[] _world = new float[8192];
        static WesternMerchantActor _instance;
        LilyActor _owner; Spine.Bone _hip, _eventHip, _eventRoot;
        Func<int> _remainingAttacks; Action _consumeAttack;
        float _age, _attackAge, _nextScan, _nextAttack, _scale, _facing = 1f, _attackFacing = 1f;
        float _lastSummonerFacing, _depthPhase, _verticalPhase, _recastAt, _retireRemaining, _opacity, _eventFrameDelta, _eventFrameTail;
        Vector3 _followBase, _frameStartPosition, _frameRootDelta;
        float _motionPreviousTime;
        int _attacksLeft = WesternMerchantData.AttackCount, _level, _projectileIndex, _sceneHandle, _syncFacingFrame = -1;
        bool _ready, _active, _attacking, _launchCueEmitted, _attackTokenAdded, _waitingToAttack, _retiring, _suspended;
        object _volleyToken; HealthManager _target;
        string _idleAnimation = "s2102_Crow/fly_idle";
        const string TurnAnimation = "s2102_Crow/fly_idle_turn";
        public bool Busy => _active;
        internal static bool IsSummoned => _instance != null && _instance._active;
        public bool Hover => false;

        public static WesternMerchantActor Create(GameObject owner)
        {
            var lily = (owner != null ? owner.GetComponent<LilyActor>() : null) ?? LilyActor.Instance;
            if (_instance != null) return _instance;
            var root = new GameObject("WesternMerchantActor"); DontDestroyOnLoad(root);
            _instance = root.AddComponent<WesternMerchantActor>(); _instance._owner = lily; return _instance;
        }
        public void BindAttackBudget(Func<int> remaining, Action consume)
        { _remainingAttacks = remaining; _consumeAttack = consume; RefreshAttackBudget(); }
        void RefreshAttackBudget()
        { if (_remainingAttacks != null) _attacksLeft = Mathf.Clamp(_remainingAttacks(), 0, WesternMerchantData.AttackCount); }
        public static void Shutdown()
        {
            WesternMerchantFx.ClearAll();
            if (_instance == null) return;
            var actor = _instance; _instance = null;
            foreach (var p in actor._projectiles) if (p != null) Destroy(p.gameObject);
            actor._projectiles.Clear(); actor.CancelCast("shutdown"); Destroy(actor.gameObject);
        }

        void Awake()
        {
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "skin", "crow");
                using (var reader = new StreamReader(Path.Combine(dir, "s2102_Crow.atlas")))
                {
                    var atlas = new Spine.Atlas(reader, dir, new LilyActor.NullTextureLoader());
                    using (var stream = File.OpenRead(Path.Combine(dir, "s2102_Crow.skel")))
                        _data = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
                }
                if (_data.FindAnimation(_idleAnimation) == null)
                    _idleAnimation = "s2102_Crow/rest";
                foreach (var a in WesternMerchantData.AttackAnimations)
                    if (_data.FindAnimation(a) == null) throw new InvalidDataException("Missing Crow animation " + a);
                _skeleton = new Spine.Skeleton(_data);
                _eventSkeleton = new Spine.Skeleton(_data);
                _rootMotion = new WesternMerchantAnimation(_data);
                _hip = _skeleton.FindBone("Hip");
                if (_hip == null) throw new InvalidDataException("Crow Hip firing bone missing");
                var skin = new Spine.Skin("crow");
                foreach (var s in _data.Skins) skin.AddSkin(s);
                _skeleton.SetSkin(skin); _skeleton.SetSlotsToSetupPose();
                _eventSkeleton.SetSkin(skin); _eventSkeleton.SetSlotsToSetupPose();
                _eventHip = _eventSkeleton.FindBone("Hip");
                _eventRoot = _eventSkeleton.FindBone("root");
                if (_eventRoot == null) throw new InvalidDataException("Crow root cue bone missing");
                _depthPhase = WesternMerchantFollow.RandomInitialPhaseFromRand(UnityEngine.Random.Range(0, 32768));
                _state = new Spine.AnimationState(new Spine.AnimationStateData(_data));
                _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!LilyActor.LoadPngStatic(_texture, File.ReadAllBytes(Path.Combine(dir, "s2102_Crow.png"))))
                    throw new InvalidDataException("Crow texture decode failed");
                _texture.wrapMode = TextureWrapMode.Clamp;
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) throw new InvalidOperationException("Crow shader missing");
                _material = new Material(shader) { mainTexture = _texture };
                var go = new GameObject("WesternMerchantSpine");
                go.transform.SetParent(transform, false);
                _mesh = new Mesh(); go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _visual = go.AddComponent<MeshRenderer>(); _visual.sharedMaterial = _material; _visual.enabled = false;
                SpiritWarmAura.Attach(_visual);
                _ready = true;
                ModLog.Info("Western Merchant ready: " + _data.Animations.Count + " animations");
            }
            catch (Exception e) { ModLog.Error("Western Merchant init: " + e); }
        }

        public bool Summon(LilyActor lily, int level = WesternMerchantData.DefaultSkillLevel)
        {
            if (!_ready || lily == null || lily.SpiritUnavailable || lily.AtRest || Time.timeScale <= 0f || Time.time < _recastAt) return false;
            RefreshAttackBudget(); if (_attacksLeft <= 0) return false;
            if (_active)
            {
                if (_retiring) return false;
                _recastAt = Time.time + WesternMerchantData.Cooldown; FinishCast(); return true;
            }
            _level = WesternMerchantData.ClampLevel(level); _scale = WesternMerchantData.SkeletonScale; _owner = lily;
            _age = _attackAge = _nextAttack = 0f; _nextScan = UnityEngine.Random.Range(.4f, .6f);
            _target = null; _attacking = _waitingToAttack = _retiring = _suspended = false;
            _projectileIndex = 0; _syncFacingFrame = -1; _opacity = 0f;
            _facing = _lastSummonerFacing = FacingSign(lily.SpiritFacing); _attackFacing = _facing;
            _recastAt = Time.time + WesternMerchantData.Cooldown;
            _state.ClearTracks(); PlayAnimation(_idleAnimation, true);
            CopySorting(lily); SpiritRetirementFx.Reappear(_visual); _visual.enabled = true;
            _active = true; _sceneHandle = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            SnapFollow(lily); SampleAndDraw();
            ModLog.Info($"Western Merchant summon level={_level} attacksLeft={_attacksLeft} facing={_facing} manual=true"); return true;
        }
        void CopySorting(LilyActor lily)
        {
            var source = lily.GetComponent<MeshRenderer>(); if (source == null) return;
            _visual.sortingLayerID = source.sortingLayerID; _visual.sortingOrder = source.sortingOrder + 1;
            _visual.gameObject.layer = source.gameObject.layer;
        }
        void SnapFollow(LilyActor lily)
        {
            // OnAppear/OnResetLocation snap the base but NEVER reset oscillation phases.
            _followBase = FollowAnchor(lily); transform.position = _followBase; _frameStartPosition = _followBase;
            _frameRootDelta = Vector3.zero;
        }
        void Update()
        {
            _projectiles.RemoveAll(p => p == null); if (!_active) return;
            var lily = LilyActor.Instance != null ? LilyActor.Instance : _owner;
            if (lily != null && lily.SpiritSummonDead) { CancelCast("owner-dead"); return; }
            if (lily != null && lily.SpiritSummonSwimming) BeginSwimSoftDisappear();
            var manager = GameManager.instance;
            if (lily == null || !lily.isActiveAndEnabled || lily.SpiritSummonSuspended || manager == null || !manager.IsGameplayScene())
            { _suspended = true; if (_visual != null) _visual.enabled = false; return; }
            if (lily.AtRest) { CancelCast("owner-rest"); return; }
            int scene = UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (_suspended || lily != _owner || scene != _sceneHandle)
            {
                _owner = lily; _sceneHandle = scene; _suspended = false;
                SnapFollow(lily); CopySorting(lily); _visual.enabled = true;
                ModLog.Info($"Western Merchant rebind scene={scene} attacksLeft={_attacksLeft} attacking={_attacking}");
            }
            float dt = Mathf.Max(0f, Time.deltaTime); if (dt <= 0f) return;
            _eventFrameDelta = dt; _age += dt; _frameStartPosition = transform.position - _frameRootDelta;
            _frameRootDelta = Vector3.zero;
            _followBase += (FollowAnchor(lily) - _followBase) * (WesternMerchantData.FollowBlendSpeed * dt);
            float depth = WesternMerchantFollow.Update(ref _depthPhase, dt, WesternMerchantData.FollowDepthFrequency, WesternMerchantData.FollowDepthAmplitude, true);
            float vertical = WesternMerchantFollow.Update(ref _verticalPhase, dt, WesternMerchantData.FollowVerticalFrequency, WesternMerchantData.FollowVerticalAmplitude, false);
            transform.position = _followBase + new Vector3(0f, vertical, depth) * WesternMerchantData.SourceUnitsToHost;
            // A frame crossing the fade deadline must still dispatch earlier
            // notifications (especially the last volley after its .67 token).
            bool retiringAtFrameStart = _retiring;
            float animationDelta = retiringAtFrameStart ? Mathf.Min(dt, Mathf.Max(0f, _retireRemaining)) : dt;
            _eventFrameTail = dt - animationDelta;
            if (retiringAtFrameStart) _retireRemaining -= dt;
            float liveFacing = FacingSign(lily.SpiritFacing);
            bool ownerTurned = liveFacing != _lastSummonerFacing; _lastSummonerFacing = liveFacing;
            if (!_attacking && (ownerTurned || (_syncFacingFrame >= 0 && Time.frameCount >= _syncFacingFrame)))
            { _syncFacingFrame = -1; Face(liveFacing); }
            if (!_retiring)
            {
                _nextScan -= dt;
                if (_nextScan <= 0f) { _target = SelectTarget(lily); _nextScan = UnityEngine.Random.Range(.4f, .6f); }
            }
            if (!_attacking && !_retiring)
            {
                _nextAttack -= dt;
                if (!_waitingToAttack && _nextAttack <= 0f && _attacksLeft > 0 && CanAttackTarget(_target))
                {
                    float targetFace = _target.transform.position.x >= transform.position.x ? 1f : -1f;
                    if (lily.SpiritSpeedSquared < WesternMerchantData.PlayerMovingSpeedSquared && targetFace != _facing)
                    { Face(targetFace); _waitingToAttack = true; }
                    else BeginAttack();
                }
            }
            var beforeUpdate = _state.GetCurrent(0);
            _motionPreviousTime = _attacking && beforeUpdate != null ? beforeUpdate.TrackTime : 0f;
            _state.Update(animationDelta); _skeleton.SetToSetupPose(); _skeleton.ScaleX = -_facing;
            _visual.transform.localPosition = RendererOffset(_facing);
            _state.Apply(_skeleton); WesternMerchantAnimation.StripExtractedTranslation(_skeleton); _skeleton.UpdateWorldTransform();
            var current = _state.GetCurrent(0);
            if (_attacking)
            {
                _attackAge = current != null ? current.TrackTime : _attackAge + dt;
                if (current != null)
                {
                    float dx, dy; _rootMotion.Delta(current.Animation, _motionPreviousTime, _attackAge, out dx, out dy);
                    // Follow is DuringPhysics; Spine is PostUpdateWork. EL
                    // adds this frame's root delta after Follow and overwrites
                    // it with the next frame's independent follow base.
                    _frameRootDelta = MotionToHost(dx, dy); transform.position += _frameRootDelta;
                }
                if (!_launchCueEmitted && _attackAge >= WesternMerchantData.AttackCueTime) { SpawnLaunchCue(); _launchCueEmitted = true; }
                var times = WesternMerchantData.GetProjectileTimes(_level);
                // Interleave .67 attack-token and the shot timeline in source order.
                while (_projectileIndex < times.Length && _attackAge >= times[_projectileIndex])
                {
                    if (!_attackTokenAdded && times[_projectileIndex] >= WesternMerchantData.AttackTokenTime) AddAttackToken();
                    SpawnProjectile(_projectileIndex++);
                }
                if (!_attackTokenAdded && _attackAge >= WesternMerchantData.AttackTokenTime) AddAttackToken();
                if (current == null || _attackAge >= current.Animation.Duration)
                {
                    _attacking = false; _attackAge = 0f; _nextAttack = WesternMerchantData.AttackCooldown;
                    _syncFacingFrame = Time.frameCount + 1; PlayAnimation(_idleAnimation, true);
                    ModLog.Info($"Western Merchant command-end attacksLeft={_attacksLeft} cooldown={_nextAttack:0.000}");
                }
            }
            else if (current != null && !current.Loop && current.TrackTime >= current.Animation.Duration)
            {
                // Soft disappearance stops accepting new AI commands, but an
                // attack command already waiting on its turn animation remains
                // live until the body actually reaches the end of its fade.
                if (_waitingToAttack) { _waitingToAttack = false; BeginAttack(); SampleAndDraw(); }
                else PlayAnimation(_idleAnimation, true);
            }
            _opacity = Mathf.Min(Mathf.Clamp01(_age / WesternMerchantData.FadeTime), _retiring ? Mathf.Clamp01(_retireRemaining / WesternMerchantData.FadeTime) : 1f);
            Draw();
            if (_retiring && _retireRemaining <= 0f) EndBody();
        }
        Vector3 FollowAnchor(LilyActor lily) => lily.transform.position + new Vector3(FacingSign(lily.SpiritFacing) * WesternMerchantData.FollowOffsetX, WesternMerchantData.FollowOffsetZ, 0f) * WesternMerchantData.SourceUnitsToHost;
        static Vector3 RendererOffset(float facing) => new Vector3(-10f * facing, -50f, 0f) * WesternMerchantData.SourceUnitsToHost;
        static float FacingSign(float facing) => facing < 0f ? -1f : 1f;
        Vector3 MotionToHost(float x, float y) => new Vector3(-_attackFacing * x, y, 0f) * _scale;
        void PlayAnimation(string name, bool loop)
        { _skeleton.SetToSetupPose(); _state.SetAnimation(0, name, loop).MixDuration = 0f; }
        void Face(float facing)
        {
            facing = FacingSign(facing); if (facing == _facing) return;
            _facing = facing; _skeleton.ScaleX = -_facing; PlayAnimation(TurnAnimation, false);
            ModLog.Info($"Western Merchant turn facing={_facing} waitingForAttack={_waitingToAttack}");
        }
        void BeginAttack()
        {
            _attacking = true; _waitingToAttack = false; _attackAge = 0f; _projectileIndex = 0;
            _launchCueEmitted = _attackTokenAdded = false; _attackFacing = _facing; _volleyToken = new object();
            PlayAnimation(WesternMerchantData.AttackAnimation(_level), false);
            ModLog.Info($"Western Merchant attack level={_level} attacksLeft={_attacksLeft} facing={_attackFacing} moving={_owner.SpiritSpeedSquared:0.000}");
        }
        void AddAttackToken()
        {
            _attackTokenAdded = true;
            if (_consumeAttack != null) { _consumeAttack(); RefreshAttackBudget(); } else _attacksLeft = Mathf.Max(0, _attacksLeft - 1);
            ModLog.Info($"Western Merchant attack-token time={_attackAge:0.0000} attacksLeft={_attacksLeft}");
            if (_attacksLeft == 0) FinishCast();
        }
        static bool CanAttackTarget(HealthManager target) => target != null && target.hp > 0 && target.gameObject.activeInHierarchy && !WesternMerchantProjectile.IsFullyImmune(target);
        HealthManager SelectTarget(LilyActor lily)
        {
            HealthManager best = null; float bestSq = WesternMerchantData.SearchRange * WesternMerchantData.SearchRange; Vector2 from = transform.position;
            foreach (var hm in FindObjectsOfType<HealthManager>())
            {
                if (hm == null || hm.hp <= 0 || !hm.gameObject.activeInHierarchy || WesternMerchantProjectile.IsFullyImmune(hm)) continue;
                var c = WesternMerchantProjectile.FindAimCollider(hm); if (c == null) continue;
                if (hm.transform == lily.transform || hm.transform.IsChildOf(lily.transform)) continue;
                Vector2 aim = c.bounds.center; float sq = (aim - from).sqrMagnitude;
                if (sq >= bestSq || Physics2D.Linecast(from, aim, WesternMerchantData.TerrainMask).collider != null) continue;
                bestSq = sq; best = hm;
            }
            return best;
        }
        Vector3 EventActorPosition(float time)
        {
            float late = Mathf.Max(0f, _attackAge + _eventFrameTail - time);
            float t = _eventFrameDelta > 0f ? Mathf.Clamp01(1f - late / _eventFrameDelta) : 1f;
            Vector3 position = Vector3.Lerp(_frameStartPosition, transform.position - _frameRootDelta, t);
            if (_attacking)
            {
                float dx, dy;
                _rootMotion.Delta(_data.FindAnimation(WesternMerchantData.AttackAnimation(_level)), _motionPreviousTime, time, out dx, out dy);
                position += MotionToHost(dx, dy);
            }
            return position;
        }
        Vector3 EventBonePosition(float time, bool root)
        {
            _eventSkeleton.SetToSetupPose(); _eventSkeleton.ScaleX = -_attackFacing;
            _data.FindAnimation(WesternMerchantData.AttackAnimation(_level)).Apply(_eventSkeleton, 0f, time, false, null, 1f, Spine.MixBlend.Setup, Spine.MixDirection.In);
            WesternMerchantAnimation.StripExtractedTranslation(_eventSkeleton);
            _eventSkeleton.UpdateWorldTransform();
            var bone = root ? _eventRoot : _eventHip;
            var local = new Vector3(bone.WorldX * _scale, bone.WorldY * _scale, 0f);
            return EventActorPosition(time) + RendererOffset(_attackFacing) + local;
        }
        Vector3 EventHipPosition(float time, int index)
        {
            Vector3 offset = WesternMerchantData.ProjectileSpawnOffset(_level, index); offset.x *= _attackFacing;
            return EventBonePosition(time, false) + offset;
        }
        Vector3 HipWorldPosition(int index) => EventHipPosition(WesternMerchantData.GetProjectileTimes(_level)[index], index);
        void SpawnLaunchCue()
        {
            if (_visual == null || !_visual.enabled) return;
            var pose = LaunchCuePose(EventBonePosition(WesternMerchantData.AttackCueTime, true), _attackFacing);
            float late = Mathf.Max(0f, _attackAge + _eventFrameTail - WesternMerchantData.AttackCueTime);
            // Only the emitter follows Root. Existing world-space particles
            // retain their birth basis, including a late notify's initial age.
            WesternMerchantFx.CreateLaunchCue(pose,
                () => this != null && _ready ? CurrentLaunchCuePose() : pose,
                _visual.sortingLayerID, _visual.sortingOrder + 2, late);
        }
        static CrowFxPose LaunchCuePose(Vector3 rootPosition, float facing)
        {
            Quaternion actorRotation = CrowFxPose.Rotator(0f, facing * 90f, 0f);
            Vector3 offset = actorRotation * new Vector3(30f, 0f, 80f);
            rootPosition += new Vector3(offset.y, offset.z, offset.x) * WesternMerchantData.SourceUnitsToHost;
            return new CrowFxPose(rootPosition, actorRotation * CrowFxPose.Rotator(240f, 0f, 180f), new Vector3(.6f, 1f, 1f));
        }
        CrowFxPose CurrentLaunchCuePose()
        {
            Vector3 bone = new Vector3(_skeleton.RootBone.WorldX * _scale, _skeleton.RootBone.WorldY * _scale, 0f);
            return LaunchCuePose(transform.position + RendererOffset(_facing) + bone, _facing);
        }
        void SpawnProjectile(int index)
        {
            float time = WesternMerchantData.GetProjectileTimes(_level)[index], late = Mathf.Max(0f, _attackAge + _eventFrameTail - time);
            if (late >= WesternMerchantData.ProjectileLifetime(_level)) { ModLog.Warn($"Western Merchant expired-notify index={index} lateness={late:0.000}"); return; }
            var go = new GameObject("WesternMerchantProjectile"); go.transform.position = HipWorldPosition(index);
            var p = go.AddComponent<WesternMerchantProjectile>();
            int damage = SpiritDamage.Merchant(_level, index);
            Vector2 direction = WesternMerchantData.ProjectileDirection(_attackFacing, WesternMerchantData.GetProjectileSpreadAngles(_level)[index]);
            // A direction vector cannot recover the spread quaternion's roll
            // once an entry points past +/-90 degrees. Keep its full launch basis.
            p.SetLaunchSourceRotation(CrowFxPose.Rotator(0f, _attackFacing * 90f, 0f) *
                CrowFxPose.Rotator(WesternMerchantData.GetProjectileSpreadAngles(_level)[index], 0f, 0f));
            p.Launch(_target, _owner != null ? _owner.transform : null, damage, direction, _level, _visual.sortingLayerID, _visual.sortingOrder + 2, transform, late, _volleyToken);
            _projectiles.Add(p);
            ModLog.Info($"Western Merchant notify index={index} sourceTime={time:0.0000} at={_attackAge:0.0000} facing={_attackFacing} origin={go.transform.position}");
        }
        void SampleAndDraw()
        { _skeleton.SetToSetupPose(); _skeleton.ScaleX = -_facing; _visual.transform.localPosition = RendererOffset(_facing); _state.Apply(_skeleton); WesternMerchantAnimation.StripExtractedTranslation(_skeleton); _skeleton.UpdateWorldTransform(); Draw(); }

        void Draw()
        {
            _verts.Clear(); _uvs.Clear(); _colors.Clear(); _triangles.Clear();
            foreach (var slot in _skeleton.DrawOrder)
            {
                if (slot.Attachment == null || slot.A <= 0f) continue;
                float[] uv; int[] indices; int count;
                var region = slot.Attachment as Spine.RegionAttachment;
                var mesh = slot.Attachment as Spine.MeshAttachment;
                if (region != null) { region.ComputeWorldVertices(slot.Bone, _world, 0); uv = region.UVs; indices = new[] { 0, 1, 2, 0, 2, 3 }; count = 4; }
                else if (mesh != null) { count = mesh.WorldVerticesLength / 2; if (_world.Length < count * 2) _world = new float[count * 2]; mesh.ComputeWorldVertices(slot, _world); uv = mesh.UVs; indices = mesh.Triangles; }
                else continue;
                int start = _verts.Count;
                for (int i = 0; i < count; i++) { _verts.Add(new Vector3(_world[i * 2] * _scale, _world[i * 2 + 1] * _scale, 0f)); _uvs.Add(new Vector2(uv[i * 2], 1f - uv[i * 2 + 1])); _colors.Add(new Color(slot.R, slot.G, slot.B, slot.A * _opacity)); }
                foreach (int i in indices) _triangles.Add(start + i);
            }
            _mesh.Clear(); _mesh.SetVertices(_verts); _mesh.SetUVs(0, _uvs); _mesh.SetColors(_colors); _mesh.SetTriangles(_triangles, 0); _mesh.RecalculateBounds();
        }

        public void CancelCast() { CancelCast("external"); }
        internal void RequestSoftDisappear(string reason)
        {
            if (!_active || _retiring) return;
            ModLog.Info("Western Merchant unsummon reason=" + reason);
            FinishCast();
        }
        void CancelCast(string reason)
        {
            if (_active) ModLog.Warn($"Western Merchant cancel reason={reason} age={_age:0.000} attacksLeft={_attacksLeft}");
            if (_visual != null) SpiritRetirementFx.Clear(_visual); EndBody();
        }
        void FinishCast()
        {
            if (!_active || _retiring) return;
            // Do not discard a command already queued behind FaceTarget. The
            // normal Update gate prevents new commands while retiring, and
            // EndBody clears any unfinished command when the fade completes.
            _retiring = true;
            _retireRemaining = WesternMerchantData.FadeTime - (_attackTokenAdded && _attacksLeft == 0 ? Mathf.Max(0f, _attackAge - WesternMerchantData.AttackTokenTime) : 0f);
            SpiritWarmAura.FreezeAppearance(_visual);
            if (LilyPlugin.AttackFx) KnightSpiritTransitionFx.Emit(transform.position, _visual, false);
            ModLog.Info($"Western Merchant soft-disappear age={_age:0.000} attacksLeft={_attacksLeft} attacking={_attacking} fade={_retireRemaining:0.000}");
        }
        void BeginSwimSoftDisappear()
        {
            if (!_active || _retiring) return;
            // EL's Crow takes the 0.5s soft-disappear path while its summoner swims.
            // Keep an already-started attack command intact so its queued release events
            // can run inside this fade; death still takes the hard-cancel path above.
            _retiring = true;
            _retireRemaining = WesternMerchantData.FadeTime;
            SpiritWarmAura.FreezeAppearance(_visual);
            if (LilyPlugin.AttackFx) KnightSpiritTransitionFx.Emit(transform.position, _visual, false);
            ModLog.Info($"Western Merchant swim-soft-disappear age={_age:0.000} attacksLeft={_attacksLeft} attacking={_attacking} waiting={_waitingToAttack} fade={_retireRemaining:0.000}");
        }
        void EndBody()
        {
            _active = _attacking = _waitingToAttack = _retiring = false; _target = null; _volleyToken = null;
            _state?.ClearTracks(); if (_visual != null) _visual.enabled = false;
        }
        void OnDisable() { CancelCast("disabled"); }
        void OnDestroy()
        {
            CancelCast("destroyed"); if (_instance == this) _instance = null;
            if (_mesh != null) Destroy(_mesh); if (_material != null) Destroy(_material); if (_texture != null) Destroy(_texture);
        }
    }
}
