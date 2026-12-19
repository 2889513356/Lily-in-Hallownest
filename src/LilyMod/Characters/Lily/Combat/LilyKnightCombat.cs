using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        readonly KnightCombatState _knightCombat = new KnightCombatState();
        bool _knightControlled, _knightWasAir, _knightForward;
        int _knightInputFrame = -1, _knightInputSlot = -1;
        float _knightMotionElapsed, _knightMotionFixed = float.NegativeInfinity;
        float _knightMotionVelocity;
        Collider2D _knightHeroCollider;
        SilvaRootMotion _knightLilyRoot;

        internal bool KnightAttackLocked => _knightControlled &&
            (_knightCombat.IsAttackLocked(Time.time) || _knightCombat.IsAllInputLocked(Time.time));
        internal bool KnightAllInputLocked => _knightControlled && _knightCombat.IsAllInputLocked(Time.time);
        internal bool KnightCombatActive => _knightControlled || _knightCombat.HasPendingInput;
        internal bool ExclusiveAttackLocked => _knightControlled ? KnightAttackLocked : AttackWindowActive;
        internal bool KnightMoveLocked => _knightControlled &&
            (_knightCombat.IsMoveLocked(Time.time) || _knightCombat.IsAllInputLocked(Time.time));

        // Only physical press edges enter here. Native melee retries never queue a
        // second edge, and neither native cooldown nor hit emission owns this clock.
        public void QueueKnightPress(int slot)
        {
            var menu = SpiritMenu.Instance;
            if (menu == null || !LilyPlugin.UseKnight || menu.Open || !isActiveAndEnabled ||
                menu.Loadout.Get(menu.Loadout.ActiveSet, slot) != "s5000" ||
                Time.timeScale <= 0f || AtRest || SpiritUnavailable || PoundActive) return;
            if (_knightInputFrame == Time.frameCount && _knightInputSlot == slot) return;
            _knightInputFrame = Time.frameCount; _knightInputSlot = slot;
            _knightCombat.QueuePress(Time.time, slot, SpiritAir);
        }

        internal void TickKnightCombat()
        {
            var hero = Obj() as HeroController;
            var menu = SpiritMenu.Instance;
            if (hero == null || menu == null) return;
            bool air = SpiritAir;
            if (!isActiveAndEnabled || AtRest || SpiritUnavailable || PoundActive ||
                CS("wallSliding") || CS("hazardDeath") || CS("hazardRespawning") ||
                hero.controlReqlinquished || hero.cState.transitioning ||
                hero.hero_state == GlobalEnums.ActorStates.hard_landing ||
                hero.hero_state == GlobalEnums.ActorStates.dash_landing ||
                hero.hero_state == GlobalEnums.ActorStates.no_input)
            {
                if (_knightControlled || _knightCombat.HasPendingInput) CancelKnightCombat();
                _knightWasAir = air; return;
            }
            if (_knightWasAir && !air)
            {
                if (_knightControlled && _knightCombat.CurrentAttack != null &&
                    _knightCombat.CurrentAttack.Airborne) CancelKnightCombat();
                _knightCombat.Land(Time.time);
            }
            if (!_knightWasAir && air && _knightControlled && _knightCombat.CurrentAttack != null &&
                !_knightCombat.CurrentAttack.Airborne) _knightCombat.GroundToAir(Time.time);
            _knightWasAir = air;
            if (Time.timeScale <= 0f || menu.Open || !_knightCombat.TryPeekReady(Time.time, air, out var request)) return;
            if (menu.Loadout.Get(menu.Loadout.ActiveSet, request.Slot) != "s5000")
            { _knightCombat.ClearBuffer(); return; }
            if (!menu.CanDispatch(request.Slot) || !CanStartAttack("normal") ||
                _knight == null || !_knight.Ready || !AttackPatch.CanPrepareKnight(hero)) return;

            bool left = SpiritInput.Read("left", false), right = SpiritInput.Read("right", false);
            bool forward = !air && left != right && !SpiritInput.Read("down", false);
            float face = left != right ? (right ? 1f : -1f) : SpiritFacing;
            var profile = KnightCombatData.Get(air, forward, request.ComboIndex);
            if (!_knightCombat.CommitStart(Time.time, request, face, profile)) return;
            // These were validated in this synchronous dispatch; no resource or
            // equipment mutation is allowed between preview and commit.
            menu.CommitKnight(request.Slot);
            menu.CancelSpiritCast(false);
            if (face > 0f) hero.FaceRight(); else hero.FaceLeft();
            _lastFacing = face > 0f; _facingKnown = true;
            StartKnightAttack(request, profile, forward);
        }

        void StartKnightAttack(KnightCombatRequest request, KnightCombatProfile profile, bool forward)
        {
            CancelKnightStrike();
            AttackPatch.ReleaseHover();
            _knightControlled = true; _knightForward = forward;
            _knightMotionElapsed = 0f; _knightMotionFixed = float.NegativeInfinity; _knightMotionVelocity = 0f;
            _attackFacing = _knightCombat.FacingSign;
            _attackIsPogo = false; _slashDir = "normal";
            bool air = request.Airborne; int idx = request.ComboIndex;
            _comboIdx = air ? _comboIdx : idx; _airComboIdx = air ? idx : _airComboIdx;
            _wasAirCombo = air; _lastAttackAt = Time.time;
            if (air && LilyPlugin.AirAttackCount > 0) _airAttacksLeft--;
            _slashPos = SlashPos(idx, air, _slashDir);
            _attackTimer = Mathf.Max(profile.AllInputLock, profile.MoveLock);
            _attackTotal = _attackTimer; _comboLock = 0f; _pendingHit = 0f;
            HudComboRecoveryStarted = Time.time;
            HudComboRecoveryDuration = idx == 4 ? profile.AttackLock : 0f;
            _airHoverUntil = air ? Time.time + KnightCombatData.GetGravityDuration(idx) : 0f;
            CancelSpiritSummon();
            _attackAnim = KnightCombatData.LilyAnimation(air, forward, idx);
            _attackSpeed = 1f; // Source summon clock, independent from spirit clip length.
            _curAnim = null;
            string animation = (air ? KnightActor.ComboAir : KnightActor.Combo)[idx];
            _swingDur = _knight.AnimationDuration(animation) / KnightCombatData.SpiritPlaybackRate;
            _knightTimer = Mathf.Max(_swingDur, profile.AttackLock) + .15f;
            _knight.PlaceAt(transform.position + new Vector3(KnightFrontX * _attackFacing, 0f, -transform.position.z));
            _knight.StrikeFrame -= OnKnightStrikeFrame; _knight.StrikeFrame += OnKnightStrikeFrame;
            _knight.StrikeExpired -= CancelKnightStrike; _knight.StrikeExpired += CancelKnightStrike;
            AttackPatch.PrepareKnight(Obj());
            _knight.Strike(animation, _swingDur, _attackFacing, !air && !forward);
            _knightStrikePending = FxBladeData.StrikeTime(animation) >= 0f;
            _pendingSlashIndex = idx; _pendingSlashAir = air;
            _pendingKnightSlash = true; _pendingSlashFacing = _attackFacing;
            var body = _hero.GetComponent<Rigidbody2D>();
            if (body != null) body.velocity = air ? Vector2.zero : new Vector2(0f, body.velocity.y);
            if (air && Obj() is HeroController hero) hero.cState.jumping = false;
            ModLog.Info($"Knight combat start {(air ? "air" : forward ? "forward" : "stand")}/{idx + 1} face={_attackFacing} attack={profile.AttackLock:F3} move={profile.MoveLock:F3} all={profile.AllInputLock:F3} bufferAge={Time.time - request.PressedAt:F3} rate={KnightCombatData.SpiritPlaybackRate:F3}");
        }

        internal void CancelKnightCombat()
        {
            if (!KnightCombatActive) return;
            _knightCombat.Interrupt(Time.time);
            _knightControlled = false; _knightForward = false;
            _knightMotionVelocity = 0f; _attackTimer = _comboLock = _airHoverUntil = 0f;
            _comboIdx = _airComboIdx = -1; _wasAirCombo = false;
            CancelKnightStrike(); AttackPatch.ReleaseHover();
            if (_knight != null && _knight.Ready) _knight.Hide();
        }
        internal void KnightMovementAccepted()
        {
            _hostPogo.Reset(); // Accepted jumps/dashes also interrupt the visual pogo recovery.
            _airAttacksLeft = LilyPlugin.AirAttackCount;
            CancelKnightCombat();
        }

        internal bool ApplyKnightPhysics(object heroObject)
        {
            if (!_knightControlled || !(heroObject is HeroController hero) ||
                hero != Obj() || SpiritUnavailable || PoundActive || !KnightMoveLocked) return false;
            var body = hero.GetComponent<Rigidbody2D>(); if (body == null) return false;
            if (Time.inFixedTimeStep && _knightMotionFixed != Time.fixedTime)
            {
                _knightMotionFixed = Time.fixedTime;
                if (_knightHeroCollider == null) _knightHeroCollider = hero.GetComponent<Collider2D>();
                _knightMotionVelocity = 0f;
                // Use the accepted command's clock, also used by Lily and the sword.
                // Counting fixed steps from zero shifts the root curve with the press's
                // position inside a physics interval and loses sync after a rate change.
                float motionAge = Mathf.Max(_knightMotionElapsed, Time.fixedTime - _knightCombat.StartedAt);
                if (_knightForward)
                {
                    float dt = Time.fixedDeltaTime; int idx = _knightCombat.CurrentAttack.ComboIndex;
                    float span = motionAge - _knightMotionElapsed;
                    float additive = KnightGroundMotion.Velocity(idx, _knightMotionElapsed, _attackFacing,
                        SilvaSkeletonUnit / (.2f * 1.196f), null, span) * _attackFacing * span;
                    float root = Mathf.Max(0f, KnightRootDistance(motionAge) - KnightRootDistance(_knightMotionElapsed));
                    _knightMotionVelocity = KnightGroundMotion.ClampTravel(_knightHeroCollider, _attackFacing, root + additive) * _attackFacing / dt;
                }
                _knightMotionElapsed = motionAge;
            }
            body.velocity = new Vector2(_knightMotionVelocity, AirHoverActive ? 0f : body.velocity.y);
            return true;
        }

        void KnightPose(float age, out string clip, out bool loop, out float localAge)
        {
            var attack = _knightCombat.CurrentAttack; int idx = attack.ComboIndex;
            bool air = attack.Airborne;
            clip = KnightCombatData.LilyAnimation(air, _knightForward, idx); loop = false;
            localAge = age + KnightCombatData.LilyAnimationStartTime(air, _knightForward, idx);
            float end = KnightCombatData.LilyAnimationEndTime(air, _knightForward, idx);
            if (end > 0f) localAge = Mathf.Min(localAge, end);
            string loopClip = KnightCombatData.LilyLoopAnimation(air, _knightForward, idx);
            if (loopClip == null) return;
            float initial = SilvaPoseDuration(clip);
            if (age < initial) return;
            float loopTime = KnightCombatData.LilyLoopDuration(air, _knightForward, idx);
            localAge = age - initial; clip = loopClip; loop = true;
            if (localAge < loopTime) return;
            clip = KnightCombatData.LilyReleaseAnimation(air, _knightForward, idx);
            localAge -= loopTime; loop = false;
        }

        void SampleKnightPose()
        {
            if (!_knightControlled || _attackTimer <= 0f || _knightCombat.CurrentAttack == null || SpiritUnavailable) return;
            KnightPose(Mathf.Max(0f, Time.time - _knightCombat.StartedAt), out var clip, out var loop, out var age);
            SampleSilvaPose(clip, loop, age);
        }

        float KnightRootDistance(float age)
        {
            if (!_knightForward) return 0f;
            if (_knightLilyRoot == null) _knightLilyRoot = new SilvaRootMotion(_data);
            KnightPose(age, out var clipName, out var loop, out var localAge);
            if (loop) return 0f;
            var clip = ResolveSilvaPose(clipName);
            float from = _knightCombat.CurrentAttack.ComboIndex == 4 ? 0f :
                KnightCombatData.LilyAnimationStartTime(false, true, _knightCombat.CurrentAttack.ComboIndex);
            return -(_knightLilyRoot.Sample(clip, localAge).X - _knightLilyRoot.Sample(clip, from).X) * SilvaSkeletonUnit;
        }
    }
}
