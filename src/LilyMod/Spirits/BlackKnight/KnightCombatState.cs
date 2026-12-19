using System;

namespace LilyMod
{
    internal enum KnightCombatRejectReason
    {
        None, InvalidTime, InvalidSlot, DuplicatePress, NoPendingInput, InputExpired,
        PlaneChanged, AttackLocked, AllInputLocked, StaleRequest, InvalidFacing, NoGroundAttack
    }

    /// <summary>All thresholds are seconds from the accepted attack's start.
    /// ComboReset == 0 disables timed combo expiry; explicit chain breaks still apply.</summary>
    internal readonly struct KnightCombatProfile
    {
        public readonly float AttackLock, MoveLock, AllInputLock, ComboReset;
        public KnightCombatProfile(float attackLock, float moveLock, float allInputLock, float comboReset)
        {
            Validate(attackLock, nameof(attackLock));
            Validate(moveLock, nameof(moveLock));
            Validate(allInputLock, nameof(allInputLock));
            Validate(comboReset, nameof(comboReset));
            AttackLock = attackLock; MoveLock = moveLock;
            AllInputLock = allInputLock; ComboReset = comboReset;
        }
        static void Validate(float value, string name)
        {
            if (float.IsNaN(value) || float.IsInfinity(value) || value < 0f)
                throw new ArgumentOutOfRangeException(name);
        }
    }

    /// <summary>A preview only. Resources and combo progress are committed by CommitStart.</summary>
    internal sealed class KnightCombatRequest
    {
        public readonly int Slot, ComboIndex;
        public readonly bool Airborne;
        public readonly float PressedAt, ExpiresAt;
        internal readonly KnightCombatState Owner;
        internal readonly long Sequence, Revision;
        internal KnightCombatRequest(KnightCombatState owner, long sequence, long revision,
            int slot, bool airborne, int comboIndex, float pressedAt, float expiresAt)
        {
            Owner = owner; Sequence = sequence; Revision = revision; Slot = slot;
            Airborne = airborne; ComboIndex = comboIndex; PressedAt = pressedAt; ExpiresAt = expiresAt;
        }
    }

    /// <summary>Pure pressed-edge input/lock state for the five-hit black knight chain.
    /// QueuePress is called for physical press edges, never for a held button. One latest
    /// edge is retained and can be committed once. TryPeekReady does not spend a cast or
    /// advance a combo, so the caller can validate equipment/resources before CommitStart.
    /// Ground and air have independent progress; landing resets only the aerial chain.
    /// Presentation lifetime and spirit disappearance remain owned by the caller.</summary>
    internal sealed class KnightCombatState
    {
        readonly int comboLength;
        readonly float bufferTtl;
        bool clockInitialized, hasPending, hasLastEdge;
        float lastNow, lastEdgeAt, pendingPressedAt, pendingExpiresAt;
        int lastEdgeSlot, pendingSlot, groundNext, airNext;
        bool lastEdgeAirborne, pendingAirborne, groundChainTimed, airChainTimed;
        float groundResetAt, airResetAt;
        long nextSequence, pendingSequence, revision;

        public KnightCombatState(int comboLength = 5, float bufferTtl = .25f)
        {
            if (comboLength <= 0) throw new ArgumentOutOfRangeException(nameof(comboLength));
            if (!Finite(bufferTtl)) throw new ArgumentOutOfRangeException(nameof(bufferTtl));
            this.comboLength = comboLength; this.bufferTtl = bufferTtl;
        }

        public bool HasPendingInput => hasPending;
        public int PendingSlot => hasPending ? pendingSlot : -1;
        public int GroundNextIndex => groundNext;
        public int AirNextIndex => airNext;
        public float BufferTtl => bufferTtl;
        public KnightCombatRejectReason LastRejectReason { get; private set; }
        public KnightCombatRequest CurrentAttack { get; private set; }
        public float StartedAt { get; private set; }
        public float FacingSign { get; private set; } = 1f;
        public float AttackLockUntil { get; private set; }
        public float MoveLockUntil { get; private set; }
        public float AllInputLockUntil { get; private set; }

        public bool IsAttackLocked(float now) => Finite(now) && now < AttackLockUntil;
        public bool IsMoveLocked(float now) => Finite(now) && now < MoveLockUntil;
        public bool IsAllInputLocked(float now) => Finite(now) && now < AllInputLockUntil;

        /// <summary>Latest edge replaces an older buffer. Locks delay execution, not recording.
        /// A duplicate edge in the same time sample cannot produce a second attack.</summary>
        public bool QueuePress(float now, int slot, bool airborne)
        {
            if (slot < 0) return Reject(KnightCombatRejectReason.InvalidSlot);
            if (!AdvanceClock(now)) return false;
            if (hasLastEdge && now == lastEdgeAt && slot == lastEdgeSlot && airborne == lastEdgeAirborne)
                return Reject(KnightCombatRejectReason.DuplicatePress);
            hasLastEdge = true; lastEdgeAt = now; lastEdgeSlot = slot; lastEdgeAirborne = airborne;
            hasPending = true; pendingSlot = slot; pendingAirborne = airborne;
            pendingPressedAt = now; pendingExpiresAt = now + bufferTtl;
            pendingSequence = ++nextSequence;
            LastRejectReason = KnightCombatRejectReason.None;
            return true;
        }

        /// <summary>The exact expiry instant is valid; a stalled frame after expiry cannot
        /// launch an old press. Changing plane discards an incompatible buffered attack.</summary>
        public bool TryPeekReady(float now, bool airborne, out KnightCombatRequest request)
        {
            request = null;
            if (!AdvanceClock(now)) return false;
            if (!ValidatePending(now)) return false;
            if (pendingAirborne != airborne)
            {
                ClearBuffer();
                return Reject(KnightCombatRejectReason.PlaneChanged);
            }
            if (!Ready(now)) return false;
            request = new KnightCombatRequest(this, pendingSequence, revision, pendingSlot,
                pendingAirborne, NextIndex(airborne), pendingPressedAt, pendingExpiresAt);
            LastRejectReason = KnightCombatRejectReason.None;
            return true;
        }

        /// <summary>Call only after the host has admitted this exact preview. Facing is
        /// sampled here, so a buffered reversal uses the direction at actual attack start.</summary>
        public bool CommitStart(float now, KnightCombatRequest request, float facingSign, KnightCombatProfile profile)
        {
            if (!FiniteFacing(facingSign)) return Reject(KnightCombatRejectReason.InvalidFacing);
            if (!AdvanceClock(now)) return false;
            if (!ValidatePending(now)) return false;
            if (request == null || !ReferenceEquals(request.Owner, this) ||
                request.Sequence != pendingSequence || request.Revision != revision ||
                request.Slot != pendingSlot || request.Airborne != pendingAirborne ||
                request.ComboIndex != NextIndex(pendingAirborne))
                return Reject(KnightCombatRejectReason.StaleRequest);
            if (!Ready(now)) return false;

            hasPending = false; revision++;
            CurrentAttack = request; StartedAt = now; FacingSign = facingSign < 0f ? -1f : 1f;
            AttackLockUntil = now + profile.AttackLock;
            MoveLockUntil = now + profile.MoveLock;
            AllInputLockUntil = now + profile.AllInputLock;
            int next = (request.ComboIndex + 1) % comboLength;
            if (request.Airborne)
            {
                airNext = next; airChainTimed = profile.ComboReset > 0f;
                airResetAt = airChainTimed ? now + profile.ComboReset : 0f;
            }
            else
            {
                groundNext = next; groundChainTimed = profile.ComboReset > 0f;
                groundResetAt = groundChainTimed ? now + profile.ComboReset : 0f;
            }
            LastRejectReason = KnightCombatRejectReason.None;
            return true;
        }

        public void ClearBuffer()
        {
            hasPending = false; pendingSlot = -1; revision++;
        }

        /// <summary>Spirit retirement or a successful Executioner cast breaks the next
        /// chain without cancelling the current action, its facing snapshot or its locks.</summary>
        public void BreakChain()
        {
            groundNext = airNext = 0; groundChainTimed = airChainTimed = false;
            groundResetAt = airResetAt = 0f; revision++;
        }

        /// <summary>Landing clears aerial progress and an aerial queued press. It does
        /// not decide whether the host should cancel the active presentation/locks.</summary>
        public bool Land(float now)
        {
            if (!AdvanceClock(now)) return false;
            airNext = 0; airChainTimed = false; airResetAt = 0f; revision++;
            if (hasPending && pendingAirborne) ClearBuffer();
            LastRejectReason = KnightCombatRejectReason.None;
            return true;
        }

        /// <summary>Leaving a ledge during a ground action follows its source
        /// NextCombos airborne branch. Successful jump/dodge cancels must call
        /// Interrupt first instead. Keep action locks and the ground snapshot;
        /// only a fresh airborne press can start the corresponding next hit.</summary>
        public bool GroundToAir(float now)
        {
            if (!AdvanceClock(now)) return false;
            if (CurrentAttack == null || CurrentAttack.Airborne)
                return Reject(KnightCombatRejectReason.NoGroundAttack);
            // Use current progression rather than CurrentAttack.ComboIndex + 1:
            // a successful independent Executioner may already have broken it.
            airNext = groundNext; airChainTimed = groundChainTimed; airResetAt = groundResetAt;
            revision++;
            if (hasPending && !pendingAirborne) ClearBuffer();
            LastRejectReason = KnightCombatRejectReason.None;
            return true;
        }

        /// <summary>Damage/dash/owner loss clears pending input and all action locks.
        /// The caller can preserve chain progress when a verified cancel rule requires it.</summary>
        public bool Interrupt(float now, bool breakChain = true)
        {
            if (!AdvanceClock(now)) return false;
            ClearBuffer();
            CurrentAttack = null; StartedAt = 0f;
            AttackLockUntil = MoveLockUntil = AllInputLockUntil = 0f;
            if (breakChain) BreakChain();
            LastRejectReason = KnightCombatRejectReason.None;
            return true;
        }

        public void ResetAll()
        {
            ClearBuffer(); BreakChain();
            clockInitialized = hasLastEdge = false; lastNow = lastEdgeAt = 0f;
            pendingPressedAt = pendingExpiresAt = 0f;
            lastEdgeSlot = 0; lastEdgeAirborne = pendingAirborne = false;
            CurrentAttack = null; StartedAt = 0f; FacingSign = 1f;
            AttackLockUntil = MoveLockUntil = AllInputLockUntil = 0f;
            LastRejectReason = KnightCombatRejectReason.None;
        }

        bool AdvanceClock(float now)
        {
            if (!Finite(now) || (clockInitialized && now < lastNow))
                return Reject(KnightCombatRejectReason.InvalidTime);
            clockInitialized = true; lastNow = now;
            if (groundChainTimed && now >= groundResetAt)
            { groundNext = 0; groundChainTimed = false; revision++; }
            if (airChainTimed && now >= airResetAt)
            { airNext = 0; airChainTimed = false; revision++; }
            return true;
        }
        bool ValidatePending(float now)
        {
            if (!hasPending) return Reject(KnightCombatRejectReason.NoPendingInput);
            if (now > pendingExpiresAt)
            { ClearBuffer(); return Reject(KnightCombatRejectReason.InputExpired); }
            return true;
        }
        bool Ready(float now)
        {
            if (IsAllInputLocked(now)) return Reject(KnightCombatRejectReason.AllInputLocked);
            if (IsAttackLocked(now)) return Reject(KnightCombatRejectReason.AttackLocked);
            return true;
        }
        int NextIndex(bool airborne) => airborne ? airNext : groundNext;
        bool Reject(KnightCombatRejectReason reason) { LastRejectReason = reason; return false; }
        static bool Finite(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value >= 0f;
        static bool FiniteFacing(float value) => !float.IsNaN(value) && !float.IsInfinity(value) && value != 0f;
    }
}
