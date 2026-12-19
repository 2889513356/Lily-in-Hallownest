using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;
using HostPhase = LilyMod.HostActionPhase;

namespace LilyMod
{
    public partial class LilyActor
    {
        readonly PogoActionState _hostPogo = new PogoActionState();
        Bounds _hostPogoLastBounds;
        bool _hostPogoHasBounds;
        NativeDreamAction _hostDream;
        HostPhase _hostPhase;
        float _hostAge, _hostProgress, _hostMotionAge;
        bool _hostPoseAppliedLastFrame;
        bool _hostDreamNeedsFreshAction;
        HostPogoFx _hostPogoFx;
        HostDreamFx _hostDreamFx;
        bool _hostEffectsBlocked;
        float _hostFxRetryAt;
        Spine.Slot _hostHandSlot;
        readonly float[] _hostHandVertices = new float[8];
        Vector3 _hostHandWorld, _hostContactWorld;
        bool _hostContactCaptured;
        Collider2D _hostDownSlashCollider;
        static bool hostActionHooksInstalled;

        // Read-only runtime diagnostics. These clocks never drive host gameplay.
        public string HostActionPhase => _hostPhase.ToString();
        public float HostActionAge => _hostAge;
        public float HostActionProgress => _hostProgress;
        public bool HostActionActive => _hostPhase != HostPhase.None;
        internal bool PogoEffectsActive => _hostPogo.Active && _hostPogoFx != null && _hostPogoFx.Ready;
        public Vector3 HostActionHandWorld => _hostHandWorld;
        public Vector3 HostActionContactWorld => _hostContactWorld;

        static void InstallHostActionHooks()
        {
            if (hostActionHooksInstalled) return;
            var hooks = new Harmony("com.lilymod.host-action-poses");
            try
            {
                foreach (string name in new[] { "Bounce", "BounceHigh", "ShroomBounce" })
                {
                    var method = AccessTools.DeclaredMethod(typeof(HeroController), name, Type.EmptyTypes);
                    if (method == null) throw new MissingMethodException(typeof(HeroController).Name, name);
                    hooks.Patch(method,
                        prefix: new HarmonyMethod(typeof(LilyActor), nameof(HostBouncePrefix)),
                        postfix: new HarmonyMethod(typeof(LilyActor), nameof(HostBouncePostfix)));
                }
                var hit = AccessTools.DeclaredMethod(typeof(HealthManager), "Hit", new[] { typeof(HitInstance) });
                if (hit != null) hooks.Patch(hit,
                    prefix: new HarmonyMethod(typeof(LilyActor), nameof(HostPogoHitPrefix)),
                    postfix: new HarmonyMethod(typeof(LilyActor), nameof(HostPogoHitPostfix)));
                hostActionHooksInstalled = true;
                ModLog.Info("Host action poses: native bounce observation installed");
            }
            catch (Exception e)
            {
                hooks.UnpatchSelf();
                ModLog.Warn("Host bounce pose observer unavailable: " + e.Message);
            }
        }

        static void HostBouncePrefix(HeroController __instance, MethodBase __originalMethod, out bool __state)
        {
            var lily = Instance;
            __state = lily != null && lily.isActiveAndEnabled && ReferenceEquals(lily.Obj(), __instance) &&
                lily._hostPogo.Active &&
                (__originalMethod.Name == "ShroomBounce" ||
                    (!__instance.cState.bouncing &&
                        (__originalMethod.Name == "BounceHigh" || !__instance.cState.shroomBouncing)));
        }

        static void HostBouncePostfix(HeroController __instance, bool __state, bool __runOriginal)
        {
            // Harmony postfixes also run after rejected originals. A refused bounce
            // or an unrelated mushroom launch must not invent a hit animation.
            if (!__state || !__runOriginal || (!__instance.cState.bouncing && !__instance.cState.shroomBouncing)) return;
            var lily = Instance;
            if (lily != null && lily.isActiveAndEnabled && ReferenceEquals(lily.Obj(), __instance))
            {
                if (lily._hostPogo.NotifyBounce(Time.timeAsDouble) && !lily._hostContactCaptured)
                    lily.CapturePogoContact(null);
            }
        }

        static void HostPogoHitPrefix(HealthManager __instance, out int __state) => __state = __instance.hp;

        static void HostPogoHitPostfix(HealthManager __instance, HitInstance __0, int __state, bool __runOriginal)
        {
            var lily = Instance;
            if (!__runOriginal || lily == null || !lily.isActiveAndEnabled || !lily._hostPogo.Active ||
                __state <= __instance.hp || __0.Source == null || __0.Source.name != "DownSlash" ||
                !__0.Source.transform.IsChildOf(lily._hero)) return;
            lily.CapturePogoContact(__instance.GetComponent<Collider2D>());
        }

        void CapturePogoContact(Collider2D target)
        {
            if (_hostDownSlashCollider == null)
            {
                var slash = _hero.Find("Attacks/DownSlash");
                if (slash != null) _hostDownSlashCollider = slash.GetComponent<Collider2D>();
            }
            Vector3 at = _hero.position + Vector3.down * 1.25f;
            if (_hostDownSlashCollider != null && _hostDownSlashCollider.enabled)
            {
                var bounds = _hostDownSlashCollider.bounds;
                if (bounds.size.x > .1f && bounds.size.y > .1f)
                { _hostPogoLastBounds = bounds; _hostPogoHasBounds = true; }
                at = new Vector3(bounds.center.x, bounds.min.y, _hero.position.z);
            }
            if (target != null)
            {
                Vector2 point = target.ClosestPoint(_hero.position);
                at = new Vector3(point.x, point.y, _hero.position.z);
            }
            _hostContactWorld = at;
            _hostContactCaptured = true;
        }

        void BeginHostPogo(float delay, float duration)
        {
            _hostContactCaptured = false;
            _hostPogoHasBounds = false;
            _hostPogo.Begin(Time.timeAsDouble, delay, duration);
        }

        void TickHostActions()
        {
            _hostPhase = HostPhase.None; _hostAge = _hostProgress = _hostMotionAge = 0f;
            var hero = Obj() as HeroController;
            if (_hostDream == null)
            {
                _hostDream = new NativeDreamAction();
                if (_hostDreamNeedsFreshAction) _hostDream.Reset();
                _hostDreamNeedsFreshAction = false;
            }
            _hostDream.Tick(hero, Time.timeAsDouble);
            bool interrupted = hero == null || !isActiveAndEnabled ||
                CS("dead") || CS("recoiling") || _damageTimer > 0f || CS("hazardDeath") ||
                CS("hazardRespawning") || CS("transitioning") || CS("dashing") ||
                CS("shadowDashing") || CS("backDashing") || CS("wallSliding") ||
                WallGrabbing || LedgeClimbing || PoundActive || HealingActive || IsSitting();
            bool exclusivePose = _knightControlled || Time.time < _spiritSummonUntil ||
                (SpiritMenu.Instance != null && SpiritMenu.Instance.SilvaPoseActive(this));
            _hostEffectsBlocked = interrupted || exclusivePose;
            _hostPogo.Tick(Time.timeAsDouble, !interrupted && !exclusivePose && SpiritAir);
            if (interrupted || exclusivePose) return;
            if (_hostPogo.Active)
            {
                switch (_hostPogo.Phase)
                {
                    case PogoActionPhase.Windup: _hostPhase = HostPhase.PogoWindup; break;
                    case PogoActionPhase.Strike: _hostPhase = HostPhase.PogoDive; break;
                    case PogoActionPhase.Bounce: _hostPhase = HostPhase.PogoBounce; break;
                    case PogoActionPhase.Recover:
                        _hostPhase = _hostPogo.WasBounce ? HostPhase.PogoRecover : HostPhase.PogoMissRecover; break;
                }
                _hostAge = _hostPogo.Age; _hostProgress = _hostPogo.Progress;
                _hostMotionAge = _hostPogo.ActionAge;
            }
            else if (_hostDream.State.Active)
            {
                switch (_hostDream.State.Phase)
                {
                    case DreamActionPhase.Windup: _hostPhase = HostPhase.DreamWindup; break;
                    case DreamActionPhase.Hold: _hostPhase = HostPhase.DreamHold; break;
                    case DreamActionPhase.Antic: _hostPhase = HostPhase.DreamAntic; break;
                    case DreamActionPhase.Release: _hostPhase = HostPhase.DreamRelease; break;
                    case DreamActionPhase.Recover:
                        _hostPhase = _hostDream.State.NativeStateName == "Charge Cancel" ? HostPhase.DreamCancel : HostPhase.DreamRecover; break;
                }
                _hostAge = _hostDream.State.Age; _hostProgress = _hostDream.State.Progress;
                _hostMotionAge = (float)_hostDream.State.ActionAge;
            }
        }

        void RestoreHostActionBasePose()
        {
            // A custom rotation can affect a bone that the next native animation
            // does not key. Restore setup before applying that animation, once on
            // exit as well as during the custom action, so no limb pose leaks.
            if (_hostPoseAppliedLastFrame) _skeleton.SetToSetupPose();
        }

        void ApplyHostActionPose()
        {
            _hostPoseAppliedLastFrame = HostActionActive;
            if (_hostPoseAppliedLastFrame) HostActionClips.Apply(_skeleton, _hostPhase, _hostProgress, _hostMotionAge);
        }

        void InitializeHostActionEffects()
        {
            if (_renderer == null || _hero == null || Time.unscaledTime < _hostFxRetryAt) return;
            // DownSlash uses the native slash and hit effects. Only Dream Nail
            // needs a custom host effect; do not install pogo presentation hooks.
            try
            {
                if (_hostDreamFx == null) _hostDreamFx = new HostDreamFx(_hero, _renderer);
                if (!_hostDreamFx.Ready)
                {
                    if (!_hostDreamFx.Ready) { _hostDreamFx.Dispose(); _hostDreamFx = null; }
                    _hostFxRetryAt = Time.unscaledTime + 2f;
                }
            }
            catch (Exception e)
            {
                _hostFxRetryAt = Time.unscaledTime + 2f;
                ModLog.Warn("Host action effect initialization: " + e.Message);
            }
        }

        Vector3 HostHandPosition()
        {
            if (_hostHandSlot == null) _hostHandSlot = _skeleton.FindSlot("Hand_R");
            var hand = _hostHandSlot != null ? _hostHandSlot.Bone : null;
            var root = _skeleton.Bones.Items[0];
            float x = hand != null ? hand.WorldX : root.WorldX;
            float y = hand != null ? hand.WorldY : root.WorldY + _footDelta;
            // Match the visible open-palm attachment and RebuildMesh transform.
            var region = _hostHandSlot?.Attachment as Spine.RegionAttachment;
            if (region != null)
            {
                region.ComputeWorldVertices(hand, _hostHandVertices, 0);
                x = y = 0f;
                for (int i = 0; i < 8; i += 2) { x += _hostHandVertices[i] * .25f; y += _hostHandVertices[i + 1] * .25f; }
            }
            float unit = UnitsPerSkeleton * _scale;
            var local = new Vector3((x - root.WorldX) * unit * _faceSign,
                (y - root.WorldY - _footDelta) * unit, 0f) + LedgeVisualOffset();
            return transform.TransformPoint(local);
        }

        void DrawHostActionEffects()
        {
            InitializeHostActionEffects();
            _hostHandWorld = HostHandPosition();
            if (!_hostContactCaptured)
                _hostContactWorld = _hero.position + Vector3.down * 1.25f;
            if (_hostEffectsBlocked)
            {
                _hostPogoFx?.Reset(); _hostDreamFx?.Reset();
                return;
            }
            _hostPogoFx?.Tick(_hostPhase, _hostAge, _hostProgress, _hostMotionAge,
                _hostHandWorld, SpiritFacing, _hostContactWorld, HostPogoStrikeBounds());
            _hostDreamFx?.Tick(_hostPhase, _hostAge, _hostProgress, _hostMotionAge,
                _hostHandWorld, SpiritFacing);
        }

        Bounds HostPogoStrikeBounds()
        {
            if (_hostDownSlashCollider == null)
            {
                var slash = _hero.Find("Attacks/DownSlash");
                if (slash != null) _hostDownSlashCollider = slash.GetComponent<Collider2D>();
            }
            if (_hostDownSlashCollider != null && _hostDownSlashCollider.enabled &&
                _hostDownSlashCollider.gameObject.activeInHierarchy)
            {
                var bounds = _hostDownSlashCollider.bounds;
                if (bounds.size.x > .1f && bounds.size.y > .1f)
                {
                    if (_hostPogo.Active) { _hostPogoLastBounds = bounds; _hostPogoHasBounds = true; }
                    return bounds;
                }
            }
            if (_hostPogoHasBounds) return _hostPogoLastBounds;
            // Late bounce frames can arrive after the native slash has shut off.
            // Keep the fallback below the body and at the normal native scale.
            return new Bounds(_hero.position + Vector3.down * 1.35f, new Vector3(1.8f, .95f, .01f));
        }

        void DisposeHostActionEffects()
        {
            _hostPogoFx?.Dispose(); _hostPogoFx = null;
            _hostDreamFx?.Dispose(); _hostDreamFx = null;
        }

        void ResetHostActions()
        {
            _hostPogo.Reset(); _hostDream?.Dispose(); _hostDream = null;
            _hostPogoFx?.Reset(); _hostDreamFx?.Reset();
            _hostContactCaptured = false;
            _hostPogoHasBounds = false;
            _hostDreamNeedsFreshAction = true;
            _hostPhase = HostPhase.None; _hostAge = _hostProgress = _hostMotionAge = 0f;
            if (_hostPoseAppliedLastFrame && _skeleton != null) _skeleton.SetToSetupPose();
            _hostPoseAppliedLastFrame = false;
        }
    }
}
