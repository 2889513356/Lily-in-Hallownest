using System;
using System.Collections.Generic;
using GlobalEnums;
using HarmonyLib;
using HutongGames.PlayMaker;
using HutongGames.PlayMaker.Actions;
using UnityEngine;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace LilyMod
{
    public partial class LilyActor
    {
        const string PoundCharge = "ATTACKS/attack_pound_charge";
        const string PoundFall = "ATTACKS/attack_pound_fall_loop";
        const string PoundLand = "ATTACKS/attack_pound_landing";
        const string GiantPound = "s5050_Giant/attack_pound_";
        const int PoundTerrain = 1 << 8, PoundTargets = (1 << 11) | (1 << SpiritSceneContacts.GrubBottleLayer);
        // Host mapping, also used to calibrate Eleine's world travel. The original
        // geometry and speed below are kept in source cm before conversion.
        const float PoundWorldUnits = 0.021f;
        const float GerrodNativeScaleCorrection = 1f / 1.196f;

        internal static float GerrodScale(float lilyScale) => lilyScale * GerrodNativeScaleCorrection;
        const float GroundContactSlop = 0.05f;
        readonly LilyPoundTimeline _pound = new LilyPoundTimeline();
        readonly LilyPoundFloorLease _poundFloors = new LilyPoundFloorLease();
        readonly TraversalPhysicsLease _poundPhysics = new TraversalPhysicsLease();
        readonly List<ContactPoint2D> _poundContacts = new List<ContactPoint2D>(8);
        readonly List<RaycastHit2D> _poundSolidHits = new List<RaycastHit2D>(8);
        readonly List<RaycastHit2D> _poundSweeps = new List<RaycastHit2D>(16);
        readonly List<Collider2D> _poundOverlaps = new List<Collider2D>(16);
        readonly HashSet<HealthManager> _poundFallHits = new HashSet<HealthManager>();
        readonly HashSet<HealthManager> _poundLandHits = new HashSet<HealthManager>();
        HeroController _poundHero;
        Rigidbody2D _poundBody;
        Collider2D _poundCollider;
        CollisionDetectionMode2D _poundPreviousCollisionMode;
        CameraTarget _poundCamera;
        PoundSpiritActor _poundSpirit;
        PoundPresentation _poundFx;
        bool _poundFxBegun, _poundFxFailed;
        int _poundScene;
        float _poundFace, _poundChargeRise, _poundCastFeetY;
        double _poundRequestUntil = double.NegativeInfinity;
        int _poundRequestFrame = -1, _poundRequestScene, _poundCastReleaseFrame = -1;
        bool _poundCastHeld;
        static bool poundHooksInstalled, poundHooksFailed;
        Vector2 _poundLastFeet;
        Vector3 _poundLandingAnchor;
        double _poundVisualLandAt;
        int _poundVisualLevel;
        bool _poundDroveDive, _poundOwnsControl, _poundChangedCollisionMode;
        bool _poundLandVisual, _poundResumeLilyPose;

        internal bool PoundActive => _pound.Active;
        internal bool PoundIgnoresBodyContact => PoundActive;

        static void InstallPoundHooks()
        {
            if (poundHooksInstalled || poundHooksFailed) return;
            var patches = new Harmony("com.lilymod.innate-pound");
            try
            {
                HarmonyMethod Hook(string name, int priority = Priority.Normal) =>
                    new HarmonyMethod(typeof(LilyActor), name) { priority = priority };
                patches.Patch(AccessTools.DeclaredMethod(typeof(HeroController), "Update"),
                    prefix: Hook(nameof(PoundHeroUpdatePrefix)));
                // Write the authored velocity after the host's own motion/conveyor code.
                // Don't set spellQuake: vanilla scene entry would then start a vanilla quake FSM.
                patches.Patch(AccessTools.DeclaredMethod(typeof(HeroController), "FixedUpdate"),
                    postfix: Hook(nameof(PoundHeroFixedPostfix), Priority.Last));
                patches.Patch(AccessTools.DeclaredMethod(typeof(HeroController), "LeaveScene", new[] { typeof(GatePosition?) }),
                    prefix: Hook(nameof(PoundSceneTransitionPrefix), Priority.First));
                patches.Patch(AccessTools.DeclaredMethod(typeof(HeroController), "DoEnterSceneDreamGate", Type.EmptyTypes),
                    prefix: Hook(nameof(PoundSceneTransitionPrefix), Priority.First));
                patches.Patch(AccessTools.DeclaredMethod(typeof(ListenForCast), "CheckForInput"),
                    prefix: Hook(nameof(PoundNativeCastPrefix)));
                patches.Patch(AccessTools.DeclaredMethod(typeof(ListenForQuickCast), "OnUpdate"),
                    prefix: Hook(nameof(PoundNativeQuickCastPrefix)));
                poundHooksInstalled = true;
                ModLog.Info("EL innate pound installed (airborne down + cast/quick cast)");
            }
            catch (Exception e)
            {
                patches.UnpatchSelf();
                poundHooksFailed = true;
                ModLog.Error("EL innate pound hooks unavailable: " + e);
            }
        }

        static LilyActor ActivePoundOwner()
        {
            var actor = Instance;
            return poundHooksInstalled && actor != null && actor.isActiveAndEnabled ? actor : null;
        }

        static void PoundHeroUpdatePrefix(HeroController __instance)
        {
            var actor = ActivePoundOwner();
            if (actor != null && ReferenceEquals(actor.Obj(), __instance)) actor.UpdatePound();
        }

        static void PoundHeroFixedPostfix(HeroController __instance)
        {
            var actor = ActivePoundOwner();
            if (actor != null && ReferenceEquals(actor._poundHero, __instance)) actor.FixedUpdatePound();
        }

        static void PoundSceneTransitionPrefix(HeroController __instance)
        {
            var actor = ActivePoundOwner();
            if (actor != null && ReferenceEquals(actor.Obj(), __instance)) actor.ResetPound();
        }

        static bool PoundNativeCastPrefix(FsmStateAction __instance) => AllowNativePoundInput(__instance, true);
        static bool PoundNativeQuickCastPrefix(FsmStateAction __instance) => AllowNativePoundInput(__instance, false);

        static bool AllowNativePoundInput(FsmStateAction action, bool normalCast)
        {
            var actor = ActivePoundOwner();
            if (actor == null || action.Fsm?.Name != "Spell Control" || actor._hero == null ||
                action.Owner != actor._hero.gameObject) return true;
            // The Spell Control listener can run before HeroController.Update.
            // Resolve our chord before the listener sees the same button press.
            if (!actor.PoundActive) actor.UpdatePound();
            if (actor.PoundActive)
            {
                if (normalCast && SpiritInput.Read("cast", false)) actor._poundCastHeld = true;
                return false;
            }
            if (!normalCast) return true;
            if (actor._poundCastHeld)
            {
                // A held pound button or its release is not a queued flower heal.
                if (SpiritInput.Read("cast")) actor._poundCastHeld = false; // a new press
                else
                {
                    if (!SpiritInput.Read("cast", false))
                    {
                        actor._poundCastHeld = false;
                        actor._poundCastReleaseFrame = Time.frameCount;
                    }
                    return false;
                }
            }
            return actor._poundCastReleaseFrame != Time.frameCount;
        }

        static ContactFilter2D PoundFilter(int mask, bool triggers)
        {
            var filter = new ContactFilter2D { useTriggers = triggers };
            filter.SetLayerMask(mask);
            return filter;
        }

        static bool PoundSceneUsable(HeroController hero)
        {
            return hero != null && hero.isActiveAndEnabled && hero.cState != null &&
                hero.transitionState == HeroTransitionState.WAITING_TO_TRANSITION &&
                !hero.cState.transitioning && !hero.cState.dead &&
                !hero.cState.hazardDeath && !hero.cState.hazardRespawning;
        }

        bool PoundInterrupted(HeroController hero)
        {
            return !isActiveAndEnabled || !PoundSceneUsable(hero) || hero.cState.recoiling ||
                hero.cState.recoilFrozen || hero.cState.dashing || hero.cState.shadowDashing ||
                hero.cState.backDashing || hero.cState.superDashing || hero.cState.swimming ||
                hero.cState.inAcid || hero.cState.wallSliding || TraversalOwnsMovement ||
                HealingActive || hero.cState.focusing || IsSitting();
        }

        bool PoundStillOwnsMovement()
        {
            return !PoundInterrupted(_poundHero) && UnitySceneManager.GetActiveScene().handle == _poundScene &&
                _poundBody != null && _poundBody.simulated && _poundBody.bodyType == RigidbodyType2D.Dynamic &&
                _poundCollider != null && _poundCollider.enabled && _poundHero.controlReqlinquished &&
                !_poundHero.acceptingInput && !_poundHero.cState.spellQuake;
        }

        void UpdatePound()
        {
            try
            {
                if (PoundActive)
                {
                    if (!PoundStillOwnsMovement()) EndPound(false);
                    else if (SpiritInput.Read("cast", false)) _poundCastHeld = true;
                    return;
                }
                if (Time.deltaTime <= 0f || _data == null) return;
                var hero = Obj() as HeroController;
                var menu = SpiritMenu.Instance;
                if (!PoundSceneUsable(hero) || hero.cState.onGround || (menu != null && menu.Open))
                {
                    _poundRequestUntil = double.NegativeInfinity;
                    return;
                }
                int scene = UnitySceneManager.GetActiveScene().handle;
                double now = Time.timeAsDouble;
                // The new chord uses real HK bindings. Down + nail attack still pogos.
                if (_poundRequestFrame != Time.frameCount && SpiritInput.Read("down", false) &&
                    (SpiritInput.Read("quickCast") || SpiritInput.Read("cast")))
                {
                    _poundRequestFrame = Time.frameCount;
                    _poundRequestScene = scene;
                    _poundRequestUntil = now + LilyPoundTimeline.InputBufferTime;
                }
                if (now > _poundRequestUntil || scene != _poundRequestScene ||
                    PoundInterrupted(hero) || hero.cState.spellQuake || hero.cState.casting ||
                    hero.controlReqlinquished || !hero.CanCast() || AttackWindowActive ||
                    _spiritSummonUntil > Time.time || (menu != null && menu.SpiritBusy)) return;
                var body = hero.GetComponent<Rigidbody2D>();
                var collider = hero.GetComponent<BoxCollider2D>();
                if (body == null || collider == null || !collider.enabled || !body.simulated ||
                    body.bodyType != RigidbodyType2D.Dynamic || body.gravityScale <= 0f ||
                    (body.constraints & RigidbodyConstraints2D.FreezePosition) != 0) return;
                if (_data.FindAnimation(PoundCharge) == null || _data.FindAnimation(PoundFall) == null ||
                    _data.FindAnimation(PoundLand) == null) return;
                _poundRequestUntil = double.NegativeInfinity;
                BeginPound(hero, body, collider);
            }
            catch (Exception e)
            {
                EndPound(false);
                ModLog.Error("EL innate pound stopped: " + e);
            }
        }

        void BeginPound(HeroController hero, Rigidbody2D body, Collider2D collider)
        {
            // Retry a failed or destroyed actor once on the next input, never every render frame.
            if (_poundSpirit != null && !_poundSpirit.Ready) ReleasePoundSpirit();
            if (_poundSpirit == null) _poundSpirit = PoundSpiritActor.Create(gameObject);
            _poundLandVisual = _poundResumeLilyPose = false;
            if (_poundSpirit != null) _poundSpirit.Hide();
            SpiritSceneContacts.BeginAttack(this);
            _poundFallHits.Clear();
            _poundLandHits.Clear();
            _poundFace = SpiritFacing;
            _poundScene = UnitySceneManager.GetActiveScene().handle;
            _poundHero = hero;
            _poundBody = body;
            _poundCollider = collider;
            _poundDroveDive = false;
            _poundChargeRise = 0f;
            _pound.Begin(Time.timeAsDouble);
            _poundLastFeet = PoundFeet();
            _poundCastFeetY = _poundLastFeet.y;
            _curAnim = null;
            _landTimer = 0f;
            _lungeRemain = _airHoverUntil = 0f;
            CancelKnightStrike();
            AttackPatch.ReleaseHover();
            // CanCast is the host control/dialogue gate and does not check spell level or SOUL.
            _poundOwnsControl = true;
            hero.RelinquishControl();
            if (!hero.controlReqlinquished || hero.acceptingInput) { EndPound(false); return; }
            // RelinquishControl resets the dash and restores gravity. Take the
            // physics lease afterwards so native motion cleanup cannot overwrite it.
            _poundPhysics.Acquire(body, RigidbodyConstraints2D.FreezePositionX, true);
            _poundPreviousCollisionMode = body.collisionDetectionMode;
            _poundChangedCollisionMode = _poundPreviousCollisionMode != CollisionDetectionMode2D.Continuous;
            if (_poundChangedCollisionMode) body.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
            hero.OnTakenDamage += PoundTookDamage;
            _poundCastHeld |= SpiritInput.Read("cast", false);
            body.linearVelocity = Vector2.zero;
        }

        void PoundTookDamage()
        {
            // The host invokes this after accepted damage, before it starts recoil or death.
            EndPound(false);
        }

        Vector2 PoundFeet()
        {
            var bounds = _poundCollider.bounds;
            return new Vector2(bounds.center.x, bounds.min.y);
        }

        static bool IsPoundSurface(Collider2D surface)
        {
            return surface != null && surface.enabled && !surface.isTrigger &&
                ((PoundTerrain & (1 << surface.gameObject.layer)) != 0 || surface.CompareTag("HeroWalkable"));
        }

        bool TryPoundSupport(Vector2 feet, out Vector2 point)
        {
            point = feet;
            if (!_poundDroveDive) return false;
            var solids = PoundFilter(Physics2D.AllLayers, false);
            _poundCollider.GetContacts(solids, _poundContacts);
            foreach (ContactPoint2D contact in _poundContacts)
            {
                // GetContacts returns the normal towards the queried hero collider.
                if (contact.normal.y < 0.5f || contact.point.y > feet.y + GroundContactSlop) continue;
                var surface = contact.collider == _poundCollider ? contact.otherCollider : contact.collider;
                if (!IsPoundSurface(surface)) continue;
                point = contact.point;
                return true;
            }
            // Host's grounded flag can be reported by its tilemap check rather than a
            // persistent contact. Require stopped descent and a walkable surface at
            // contact distance as well, never a projected collision one step ahead.
            if (!_poundHero.cState.onGround || Mathf.Abs(_poundBody.linearVelocity.y) > 0.2f) return false;
            float width = _poundCollider.bounds.extents.x * 0.8f;
            for (int i = -1; i <= 1; i++)
            {
                Physics2D.Raycast(feet + new Vector2(i * width, GroundContactSlop), Vector2.down,
                    solids, _poundSolidHits, GroundContactSlop + 0.02f);
                foreach (var hit in _poundSolidHits)
                {
                    if (hit.fraction == 0f || hit.normal.y < 0.5f || !IsPoundSurface(hit.collider)) continue;
                    point = hit.point;
                    return true;
                }
            }
            return false;
        }

        void FixedUpdatePound()
        {
            if (!PoundActive) return;
            try
            {
                if (!PoundStillOwnsMovement())
                {
                    EndPound(false);
                    return;
                }
                // Let the host observe normal ground contact without applying its long-fall landing.
                _poundHero.ResetHardLandingTimer();
                double now = Time.fixedTimeAsDouble;
                if (_pound.TryDive(now))
                {
                    _poundFloors.Acquire(_poundScene);
                    if (!PoundActive) return;
                    var camera = GameCameras.instance?.cameraTarget;
                    if (camera != null && !camera.quaking)
                    {
                        _poundCamera = camera;
                        camera.SetQuake(true);
                    }
                }
                if (_pound.Stage == LilyPoundTimeline.Phase.Charge)
                {
                    float rise = LilyPoundTimeline.SourceChargeRise(_pound.Age(now)) * PoundWorldUnits;
                    _poundBody.linearVelocity = Vector2.up * ((rise - _poundChargeRise) / Time.fixedDeltaTime);
                    _poundChargeRise = rise;
                    return;
                }
                if (_pound.Stage == LilyPoundTimeline.Phase.Dive)
                {
                    var feet = PoundFeet();
                    if (TryPoundSupport(feet, out Vector2 ground))
                    {
                        // A separate sweep covers the last step down to contact before
                        // opening the independent ground hitbox at its native offset.
                        HitPoundFall(feet);
                        if (PoundActive && _pound.TryLand(now, true)) BeginPoundLanding(feet, ground, now);
                        return;
                    }
                    if (_pound.DiveExpired(now)) { EndPound(false); return; }
                    HitPoundFall(feet);
                    if (!PoundActive) return; // A hit can end the scene or trigger a reaction.
                    _poundBody.linearVelocity = Vector2.down * (LilyPoundTimeline.SourceDiveSpeed * PoundWorldUnits);
                    _poundDroveDive = true;
                    return;
                }
                if (_pound.Recovered(now)) { EndPound(true); return; }
                // With gravity suppressed we still let the floor solve contact naturally.
                _poundBody.linearVelocity = Vector2.down * 0.5f;
                if (_pound.HasImpact(now)) HitPoundLanding();
            }
            catch (Exception e)
            {
                EndPound(false);
                ModLog.Error("EL innate pound physics stopped: " + e);
            }
        }

        void BeginPoundLanding(Vector2 feet, Vector2 ground, double now)
        {
            _poundFloors.Release();
            ReleasePoundCamera();
            _poundBody.linearVelocity = Vector2.zero;
            _poundLandingAnchor = new Vector3(feet.x, ground.y, transform.position.z);
            _poundVisualLandAt = now;
            _poundVisualLevel = _pound.LandLevel;
            _poundLandVisual = _poundResumeLilyPose = true;
            _airAttacksLeft = LilyPlugin.AirAttackCount;
            _airComboIdx = -1;
            _wasAirborne = false;
            _landTimer = 0f;
            if (_poundVisualLevel >= 2) KnightImpactShake.Play("Gerrod's ground impact");
            NotifyNativePoundLanding();
            ModLog.Info(FormattableString.Invariant($"EL innate pound landed at Lv{_poundVisualLevel} (cast-to-contact={_pound.ExecutionAge(now):F3}s, cast feet to floor={_poundCastFeetY - ground.y:F2} world units)"));
        }

        void NotifyNativePoundLanding()
        {
            // The installed game has these two additional landing listeners. They
            // keep their own range/state checks; cancellation never fires them.
            foreach (var fsm in PlayMakerFSM.FsmList.ToArray())
            {
                if (fsm == null || !fsm.isActiveAndEnabled || fsm.gameObject.scene.handle != _poundScene) continue;
                string state = fsm.ActiveStateName;
                if ((fsm.FsmName == "Quake Detect" && fsm.gameObject.name == "Maskmaker NPC" && state == "Idle") ||
                    (fsm.FsmName == "Dung Defender" && (state == "Tunneling L" || state == "Tunneling R")))
                    fsm.SendEvent("QUAKE FALL END");
            }
        }

        void HitPoundFall(Vector2 feet)
        {
            // AbilityHitbox_Default box (100cm on each axis) with CA scale (2,1,1).
            // Sweep only the distance already travelled by the real collider.
            Vector2 size = new Vector2(200f, 100f) * PoundWorldUnits;
            Vector2 motion = feet - _poundLastFeet;
            var filter = PoundFilter(PoundTargets, true);
            if (_poundDroveDive && motion.sqrMagnitude > 0.000001f)
            {
                Physics2D.BoxCast(_poundLastFeet, size, 0f, motion.normalized, filter, _poundSweeps, motion.magnitude);
                foreach (var hit in _poundSweeps)
                {
                    if (!PoundActive) return;
                    HitPoundTarget(hit.collider, hit.centroid, LilyPoundTimeline.FallRate, _poundFallHits);
                }
            }
            _poundLastFeet = feet;
            Physics2D.OverlapBox(feet, size, 0f, filter, _poundOverlaps);
            foreach (var hit in _poundOverlaps)
            {
                if (!PoundActive) return;
                HitPoundTarget(hit, feet, LilyPoundTimeline.FallRate, _poundFallHits);
            }
        }

        void HitPoundLanding()
        {
            // Source Feet offset (50 cm forward, 150 cm up). Native width changes with level.
            int level = _pound.LandLevel;
            Vector2 ground = _poundLandingAnchor;
            Vector2 center = ground + new Vector2(50f * _poundFace, 150f) * PoundWorldUnits;
            Vector2 size = new Vector2(LilyPoundTimeline.GroundWidth(level), 300f) * PoundWorldUnits;
            Physics2D.OverlapBox(center, size, 0f, PoundFilter(PoundTargets, true), _poundOverlaps);
            foreach (var hit in _poundOverlaps)
            {
                if (!PoundActive) return;
                HitPoundTarget(hit, ground + Vector2.up * GroundContactSlop,
                    LilyPoundTimeline.GroundRate(level), _poundLandHits);
            }
        }

        void HitPoundTarget(Collider2D hit, Vector2 origin, float rate, HashSet<HealthManager> hits)
        {
            if (SpiritSceneContacts.TryHitGrubBottle(this, hit, origin)) return;
            var enemy = EleineBolt.ResolveDamageTarget(hit);
            if (enemy == null || enemy.IsInvincible || hits.Contains(enemy) || PlayerData.instance == null) return;
            Vector2 edge = hit.ClosestPoint(origin);
            // Never let the large, real impact area connect through a solid floor or wall.
            if ((edge - origin).sqrMagnitude > 0.000001f)
            {
                if (Physics2D.Linecast(origin, edge, PoundFilter(PoundTerrain, false), _poundSolidHits) > 0) return;
            }
            if (!hits.Add(enemy)) return;
            // Host balance maps Gerrod's base to twice nail damage, then applies the native rates.
            int damage = Mathf.Max(1, Mathf.RoundToInt(2f * PlayerData.instance.GetInt("nailDamage") * rate));
            enemy.Hit(new HitInstance { Source = gameObject, AttackType = AttackTypes.Spell,
                DamageDealt = damage, Direction = hit.bounds.center.x < origin.x ? 180f : 0f,
                Multiplier = 1f, MagnitudeMultiplier = 1f });
        }

        static string PoundLevelSuffix(int level) => level > 1 ? "_LV" + level : "";

        // Called before the normal locomotion animator selects a clip. The remainder
        // of the landing pose can play as long as no input asks for another move.
        bool TrySelectPoundPose()
        {
            if (PoundActive || ContinuePoundLandingPose())
            {
                string anim = _pound.Stage == LilyPoundTimeline.Phase.Charge ? PoundCharge :
                    _pound.Stage == LilyPoundTimeline.Phase.Dive ? PoundFall : PoundLand;
                Play(anim, anim == PoundFall);
                _state.TimeScale = 1f;
                return true;
            }
            return false;
        }

        bool ContinuePoundLandingPose()
        {
            if (!_poundResumeLilyPose) return false;
            var hero = Obj() as HeroController;
            if (UnitySceneManager.GetActiveScene().handle != _poundScene || PoundInterrupted(hero) ||
                !hero.cState.onGround || Mathf.Abs(MoveInput()) > 0.05f || AttackWindowActive ||
                hero.cState.attacking || _spiritSummonUntil > Time.time ||
                Time.timeAsDouble - _poundVisualLandAt >= _data.FindAnimation(PoundLand).Duration)
                _poundResumeLilyPose = false;
            return _poundResumeLilyPose;
        }

        void SyncPoundPose()
        {
            if (!PoundActive && !_poundResumeLilyPose) return;
            var track = _state.GetCurrent(0);
            if (track == null) return;
            track.MixDuration = 0f;
            track.TrackTime = (float)(_curAnim == PoundLand ?
                Math.Max(0.0, Time.timeAsDouble - _poundVisualLandAt) : _pound.Age(Time.timeAsDouble));
        }

        void ReleasePoundSpirit()
        {
            if (_poundSpirit != null)
            {
                _poundSpirit.Dispose();
                Destroy(_poundSpirit);
            }
            _poundSpirit = null;
        }

        void DrawPoundSpirit()
        {
            if (_poundSpirit == null || !_poundSpirit.Ready) return;
            try
            {
                var stage = _pound.Stage;
                if (stage == LilyPoundTimeline.Phase.Charge || stage == LilyPoundTimeline.Phase.Dive)
                {
                    bool dive = stage == LilyPoundTimeline.Phase.Dive;
                    string clip = GiantPound + (dive ? "loop" + PoundLevelSuffix(_pound.Level(Time.timeAsDouble)) : "charge");
                    _poundSpirit.Show(clip, (float)_pound.Age(Time.timeAsDouble), dive,
                        transform.position + Vector3.forward * SpiritSorting.BehindZ,
                        _poundFace, GerrodScale(UnitsPerSkeleton * _scale), _renderer);
                }
                else if (_poundLandVisual)
                {
                    string clip = GiantPound + "landing" + PoundLevelSuffix(_poundVisualLevel);
                    float age = (float)Math.Max(0.0, Time.timeAsDouble - _poundVisualLandAt);
                    bool sameRoom = UnitySceneManager.GetActiveScene().handle == _poundScene && PoundSceneUsable(Obj() as HeroController);
                    if (sameRoom && age < _poundSpirit.Duration(clip))
                        _poundSpirit.Show(clip, age, false, _poundLandingAnchor + Vector3.forward * SpiritSorting.BehindZ,
                            _poundFace, GerrodScale(UnitsPerSkeleton * _scale), _renderer);
                    else
                    {
                        _poundLandVisual = false;
                        _poundSpirit.Hide(sameRoom);
                    }
                }
            }
            catch (Exception e)
            {
                _poundLandVisual = false;
                ReleasePoundSpirit();
                ModLog.Warn("Gerrod pound visual failed this cast; retrying on next cast: " + e);
            }
        }

        void DrawPoundEffects()
        {
            if (_poundFxFailed || (!PoundActive && _poundFx == null)) return;
            try
            {
                if (UnitySceneManager.GetActiveScene().handle != _poundScene || !PoundSceneUsable(Obj() as HeroController))
                {
                    if (_poundFx != null) _poundFx.Clear();
                    _poundFxBegun = false;
                    return;
                }
                if (PoundActive && !_poundFxBegun)
                {
                    if (_poundFx == null) _poundFx = PoundPresentation.Create(gameObject);
                    _poundFx.Begin(_poundFace, _renderer, PoundWorldUnits);
                    _poundFxBegun = true;
                }
                if (!_poundFxBegun) return;
                double now = Time.timeAsDouble;
                if (_pound.Stage == LilyPoundTimeline.Phase.Dive)
                {
                    var feet = PoundFeet();
                    _poundFx.Fall(new Vector3(feet.x, feet.y, transform.position.z), _pound.Level(now));
                }
                else if (_pound.Stage == LilyPoundTimeline.Phase.Land || !PoundActive)
                {
                    _poundFx.Land(_poundLandingAnchor, (float)Math.Max(0.0, now - _poundVisualLandAt), _poundVisualLevel);
                }
                if (!PoundActive)
                {
                    _poundFx.End();
                    _poundFxBegun = false;
                }
            }
            catch (Exception e)
            {
                _poundFxBegun = false;
                _poundFxFailed = true;
                if (_poundFx != null) _poundFx.enabled = false;
                ModLog.Warn("Gerrod pound effects disabled: " + e);
            }
        }

        void ReleasePoundCamera()
        {
            var camera = _poundCamera;
            _poundCamera = null;
            if (camera != null && camera.quaking) camera.SetQuake(false);
        }

        void EndPound(bool recovered)
        {
            var hero = _poundHero;
            var body = _poundBody;
            bool ownedControl = _poundOwnsControl && hero != null && hero.controlReqlinquished;
            bool canReturnInput = ownedControl && PoundSceneUsable(hero) &&
                UnitySceneManager.GetActiveScene().handle == _poundScene && !hero.acceptingInput &&
                !hero.cState.recoiling && !hero.cState.recoilFrozen;
            if (hero != null) hero.OnTakenDamage -= PoundTookDamage;
            if (_pound.Active && !recovered) _curAnim = null;
            _pound.Clear();
            _poundHero = null;
            _poundBody = null;
            _poundCollider = null;
            _poundOwnsControl = _poundDroveDive = false;
            _poundFloors.Release();
            ReleasePoundCamera();
            _poundPhysics.Release();
            if (body != null && _poundChangedCollisionMode && body.collisionDetectionMode == CollisionDetectionMode2D.Continuous)
                body.collisionDetectionMode = _poundPreviousCollisionMode;
            _poundChangedCollisionMode = false;
            if (!recovered)
            {
                _poundLandVisual = _poundResumeLilyPose = false;
                if (_poundSpirit != null) _poundSpirit.Hide();
                _poundFxBegun = false;
                if (_poundFx != null) _poundFx.Clear();
            }
            _poundFallHits.Clear();
            _poundLandHits.Clear();
            if (canReturnInput) hero.RegainControl();
            // Late cancellation must drop our flag without changing native transition or recoil input.
            else if (ownedControl) hero.controlReqlinquished = false;
        }

        void ResetPound()
        {
            EndPound(false);
            _poundRequestUntil = double.NegativeInfinity;
            _poundCastHeld = false;
            _poundCastReleaseFrame = -1;
        }
    }
}
