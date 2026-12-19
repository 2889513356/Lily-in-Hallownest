using System;
using LilyMod;

internal static class KnightCombatStateTests
{
    static int checks;
    static readonly KnightCombatProfile First = new KnightCombatProfile(.37f, .44f, .34f, 2f);
    static readonly KnightCombatProfile Unlocked = new KnightCombatProfile(0f, 0f, 0f, 0f);

    static void Check(bool value, string name)
    {
        if (!value) throw new Exception("FAIL " + name);
        checks++; Console.WriteLine("PASS " + name);
    }
    static void Throws(Action action, string name)
    {
        bool thrown = false;
        try { action(); } catch (ArgumentOutOfRangeException) { thrown = true; }
        Check(thrown, name);
    }
    static KnightCombatRequest Peek(KnightCombatState state, float time, bool air = false)
    {
        Check(state.TryPeekReady(time, air, out KnightCombatRequest request), "ready at " + time);
        return request;
    }
    static KnightCombatRequest Start(KnightCombatState state, float time, int slot = 0, bool air = false,
        float facing = 1f, KnightCombatProfile? profile = null)
    {
        Check(state.QueuePress(time, slot, air), "press admitted at " + time);
        var request = Peek(state, time, air);
        Check(state.CommitStart(time, request, facing, profile ?? Unlocked), "start committed at " + time);
        return request;
    }

    static void Main()
    {
        TwoPhaseAndSingleConsumption();
        IndependentLockBoundaries();
        BufferLifetimeAndReplacement();
        ComboAndPlaneTransitions();
        GroundToAirSourceBranch();
        ChainBreakAndInterruption();
        InvalidInputAndReset();
        Console.WriteLine("TOTAL " + checks + " passed");
    }

    static void TwoPhaseAndSingleConsumption()
    {
        var state = new KnightCombatState();
        Check(state.BufferTtl == .25f, "default EL input buffer is .25 seconds");
        Check(state.QueuePress(0f, 2, false), "input records equipment slot");
        var a = Peek(state, 0f);
        Check(a.Slot == 2 && a.ComboIndex == 0 && !a.Airborne, "first preview is ground A for requested slot");
        Check(state.GroundNextIndex == 0 && state.CurrentAttack == null, "preview does not consume combo or start action");
        var retry = Peek(state, .1f);
        Check(retry.ComboIndex == 0 && state.HasPendingInput, "host admission failure can retry same unspent press");
        Check(state.CommitStart(.1f, retry, -3f, First), "valid host admission commits the exact request");
        Check(!state.HasPendingInput && state.GroundNextIndex == 1 && state.AirNextIndex == 0, "commit consumes one edge and advances only ground chain");
        Check(state.FacingSign == -1f && state.StartedAt == .1f && state.CurrentAttack == retry, "accepted start stores normalized facing and action snapshot");
        Check(!state.CommitStart(.1f, retry, 1f, First), "same preview cannot commit twice");
        Check(state.GroundNextIndex == 1 && state.FacingSign == -1f, "failed duplicate does not advance or rotate active attack");
        Check(!state.TryPeekReady(.2f, false, out _), "held input cannot synthesize another press");
        Check(!state.QueuePress(0f, 2, false), "older duplicate time rejected after accepted start");

        var duplicate = new KnightCombatState();
        Start(duplicate, 1f);
        Check(!duplicate.QueuePress(1f, 0, false) && duplicate.LastRejectReason == KnightCombatRejectReason.DuplicatePress,
            "same-frame duplicate edge rejected even after first edge was consumed");
        var foreign = new KnightCombatState();
        foreign.QueuePress(1f, 0, false);
        Check(!foreign.CommitStart(1f, duplicate.CurrentAttack, 1f, Unlocked) && foreign.HasPendingInput,
            "preview from a different state cannot consume matching slot and sequence");
    }

    static void IndependentLockBoundaries()
    {
        var state = new KnightCombatState();
        Start(state, 0f, profile: First);
        Check(state.IsAllInputLocked(.33999f) && !state.IsAllInputLocked(.34f), "all-input lock ends at its own exact threshold");
        Check(state.IsAttackLocked(.36999f) && !state.IsAttackLocked(.37f), "attack lock ends at its own exact threshold");
        Check(state.IsMoveLocked(.43999f) && !state.IsMoveLocked(.44f), "movement lock ends independently of attack and all-input");
        state.QueuePress(.2f, 0, false);
        Check(!state.TryPeekReady(.3f, false, out _) && state.LastRejectReason == KnightCombatRejectReason.AllInputLocked,
            "locked press stays buffered during all-input lock");
        Check(!state.TryPeekReady(.34f, false, out _) && state.LastRejectReason == KnightCombatRejectReason.AttackLocked,
            "all-input expiry alone does not bypass remaining attack lock");
        var b = Peek(state, .37f);
        Check(b.ComboIndex == 1 && state.IsMoveLocked(.37f), "next strike can start before movement unlock");
        Check(state.CommitStart(.37f, b, -1f, Unlocked), "buffered reversal samples facing at actual next start");
        Check(state.FacingSign == -1f && state.CurrentAttack.ComboIndex == 1, "new start replaces the previous facing snapshot");

        var allLonger = new KnightCombatState();
        Start(allLonger, 0f, profile: new KnightCombatProfile(.1f, 0f, .2f, 0f));
        allLonger.QueuePress(.1f, 0, false);
        Check(!allLonger.TryPeekReady(.15f, false, out _), "all-input lock may outlast attack lock");
        Check(allLonger.TryPeekReady(.2f, false, out _), "both admission gates must open");
    }

    static void BufferLifetimeAndReplacement()
    {
        var exact = new KnightCombatState(); exact.QueuePress(0f, 0, false);
        var boundary = Peek(exact, .25f);
        Check(exact.CommitStart(.25f, boundary, 1f, Unlocked), "input can commit at exact .25-second expiry boundary");
        var late = new KnightCombatState(); late.QueuePress(0f, 0, false);
        Check(!late.TryPeekReady(.25001f, false, out _) && late.LastRejectReason == KnightCombatRejectReason.InputExpired && !late.HasPendingInput,
            "expired input is cleared and cannot fire after a low-FPS stall");
        Check(late.GroundNextIndex == 0, "expired input never consumes a combo step");
        var lockStall = new KnightCombatState(); Start(lockStall, 0f, profile: First);
        lockStall.QueuePress(.1f, 0, false);
        Check(!lockStall.TryPeekReady(.6f, false, out _) && !lockStall.HasPendingInput && lockStall.GroundNextIndex == 1,
            "jumping across both unlock and buffer expiry does not execute stale attack");

        var replace = new KnightCombatState(); replace.QueuePress(0f, 0, false);
        var old = Peek(replace, 0f);
        replace.QueuePress(.1f, 2, false);
        Check(!replace.CommitStart(.1f, old, 1f, Unlocked) && replace.HasPendingInput, "new slot press invalidates old preview without consuming new input");
        var newest = Peek(replace, .1f);
        Check(newest.Slot == 2 && newest.PressedAt == .1f && newest.ExpiresAt == .35f, "one latest input retains its own slot and fresh expiry");
        Check(replace.CommitStart(.1f, newest, 1f, Unlocked) && !replace.TryPeekReady(.2f, false, out _), "replaced input cannot create an additional attack");
        var delayedCommit = new KnightCombatState(); delayedCommit.QueuePress(0f, 0, false);
        var peek = Peek(delayedCommit, .2f);
        Check(!delayedCommit.CommitStart(.3f, peek, 1f, Unlocked) && delayedCommit.GroundNextIndex == 0, "admission delayed past expiry cannot commit an old preview");
    }

    static void ComboAndPlaneTransitions()
    {
        var chain = new KnightCombatState();
        for (int i = 0; i < 6; i++)
            Check(Start(chain, i).ComboIndex == i % 5, "ground five-strike combo step " + i);
        for (int i = 0; i < 6; i++)
            Check(Start(chain, i + 6f, air: true).ComboIndex == i % 5, "custom aerial five-strike combo step " + i);
        Check(chain.GroundNextIndex == 1 && chain.AirNextIndex == 1, "ground and aerial five-hit chains remain independent");
        chain.QueuePress(12f, 1, true);
        Check(chain.Land(12f) && !chain.HasPendingInput && chain.AirNextIndex == 0 && chain.GroundNextIndex == 1,
            "landing clears aerial buffer and resets only aerial progression");
        Check(Start(chain, 13f).ComboIndex == 1, "landing preserves ground next strike");
        Check(Start(chain, 14f, air: true).ComboIndex == 0, "new airborne sequence begins at A after landing");

        var transition = new KnightCombatState(); transition.QueuePress(0f, 0, false);
        Check(!transition.TryPeekReady(.1f, true, out _) && transition.LastRejectReason == KnightCombatRejectReason.PlaneChanged && !transition.HasPendingInput,
            "a ground press does not turn into an aerial cast after leaving a ledge");
        transition.QueuePress(.2f, 0, true);
        Check(!transition.TryPeekReady(.3f, false, out _) && !transition.HasPendingInput, "an aerial press cannot leak into a ground cast");

        var timeout = new KnightCombatState();
        Start(timeout, 0f, profile: new KnightCombatProfile(0f, 0f, 0f, 1f));
        timeout.QueuePress(.9f, 0, false);
        var before = Peek(timeout, .9f);
        Check(before.ComboIndex == 1, "combo remains B before configured reset time");
        Check(!timeout.CommitStart(1f, before, 1f, Unlocked) && timeout.HasPendingInput, "combo expiry invalidates a previously previewed next step");
        var after = Peek(timeout, 1f);
        Check(after.ComboIndex == 0 && timeout.CommitStart(1f, after, 1f, Unlocked), "exact combo reset boundary restarts A after fresh preview");
        var noTimeout = new KnightCombatState(); Start(noTimeout, 0f);
        Check(Start(noTimeout, 100f).ComboIndex == 1, "zero combo-reset profile retains chain until explicit break");
    }

    static void GroundToAirSourceBranch()
    {
        var ledge = new KnightCombatState();
        var original = Start(ledge, 0f, facing: -1f, profile: First);
        ledge.QueuePress(.2f, 0, false);
        Check(ledge.GroundToAir(.2f) && ledge.AirNextIndex == 1 && ledge.GroundNextIndex == 1,
            "non-jump ground-to-air branch migrates next strike to aerial B");
        Check(!ledge.HasPendingInput && ledge.CurrentAttack == original && ledge.FacingSign == -1f,
            "ledge transition drops old ground press but preserves active snapshot and facing");
        Check(ledge.IsAttackLocked(.2f) && ledge.IsMoveLocked(.2f) && ledge.IsAllInputLocked(.2f),
            "ground-to-air migration leaves all current action deadlines unchanged");
        ledge.QueuePress(.3f, 0, true);
        var next = Peek(ledge, .37f, true);
        Check(next.ComboIndex == 1 && ledge.CommitStart(.37f, next, 1f, Unlocked),
            "fresh air edge continues the corresponding source combo at unlock");

        var earlyAirInput = new KnightCombatState(); Start(earlyAirInput, 0f, profile: First);
        earlyAirInput.QueuePress(.2f, 2, true);
        earlyAirInput.GroundToAir(.2f);
        Check(earlyAirInput.HasPendingInput && earlyAirInput.PendingSlot == 2 && Peek(earlyAirInput, .37f, true).ComboIndex == 1,
            "air edge recorded before plane-transition tick survives migration");

        var broken = new KnightCombatState(); Start(broken, 0f); broken.BreakChain();
        broken.GroundToAir(.1f);
        Check(Start(broken, .2f, air: true).ComboIndex == 0,
            "ledge migration does not resurrect a chain already broken by Executioner");
        var jumped = new KnightCombatState(); Start(jumped, 0f); jumped.Interrupt(.1f);
        Check(!jumped.GroundToAir(.1f) && jumped.LastRejectReason == KnightCombatRejectReason.NoGroundAttack,
            "successful jump cancellation prevents non-jump airborne continuation");
        Check(Start(jumped, .2f, air: true).ComboIndex == 0, "explicit jump restarts the aerial chain at A");

        var timeout = new KnightCombatState();
        Start(timeout, 0f, profile: new KnightCombatProfile(0f, 0f, 0f, 1f));
        timeout.GroundToAir(.2f); timeout.QueuePress(.9f, 0, true);
        Check(Peek(timeout, .9f, true).ComboIndex == 1, "migrated combo keeps the original reset deadline");
        Check(Peek(timeout, 1f, true).ComboIndex == 0, "migrated combo expires at the original exact reset boundary");
        Check(!timeout.GroundToAir(.8f) && timeout.AirNextIndex == 0, "backward transition cannot restore expired progression");

        var wrap = new KnightCombatState();
        for (int i = 0; i < 5; i++) Start(wrap, i);
        wrap.GroundToAir(5f);
        Check(Start(wrap, 6f, air: true).ComboIndex == 0, "ground finisher transition retains five-hit chain wrap to A");
    }

    static void ChainBreakAndInterruption()
    {
        var state = new KnightCombatState(); Start(state, 0f, facing: -1f, profile: First);
        state.QueuePress(.2f, 1, false);
        state.BreakChain();
        Check(state.CurrentAttack.ComboIndex == 0 && state.FacingSign == -1f && state.IsAttackLocked(.2f) && state.IsMoveLocked(.2f),
            "Executioner/retirement chain break preserves active strike, facing and locks");
        Check(state.HasPendingInput && Peek(state, .37f).ComboIndex == 0, "successful independent cast can restart next knight hit without deleting valid input");
        state.ClearBuffer();
        Check(!state.HasPendingInput && state.IsMoveLocked(.37f), "unequip/pogo buffer clearing does not cancel an active action");
        state.QueuePress(.38f, 0, false);
        Check(state.Interrupt(.39f) && !state.HasPendingInput && state.CurrentAttack == null, "damage/dash interruption clears active action and buffered press");
        Check(!state.IsAttackLocked(.39f) && !state.IsMoveLocked(.39f) && !state.IsAllInputLocked(.39f), "interruption releases every action lock");
        Check(Start(state, .4f).ComboIndex == 0, "default interruption restarts at A");

        var preserve = new KnightCombatState(); Start(preserve, 0f);
        preserve.Interrupt(.1f, breakChain: false);
        Check(Start(preserve, .2f).ComboIndex == 1, "explicit verified cancel can preserve next combo index");
        var previewBreak = new KnightCombatState(); previewBreak.QueuePress(0f, 0, false);
        var stale = Peek(previewBreak, 0f); previewBreak.BreakChain();
        Check(!previewBreak.CommitStart(0f, stale, 1f, Unlocked) && previewBreak.HasPendingInput, "chain change invalidates pre-break preview even when both indices are A");
    }

    static void InvalidInputAndReset()
    {
        Throws(() => new KnightCombatState(0), "zero combo length rejected");
        Throws(() => new KnightCombatState(bufferTtl: -1f), "negative buffer TTL rejected");
        Throws(() => new KnightCombatProfile(float.NaN, 0f, 0f, 0f), "NaN profile rejected");
        Throws(() => new KnightCombatProfile(0f, float.PositiveInfinity, 0f, 0f), "infinite profile rejected");
        Throws(() => new KnightCombatProfile(0f, 0f, -1f, 0f), "negative lock rejected");
        var state = new KnightCombatState();
        Check(!state.QueuePress(0f, -1, false), "invalid slot rejected before producing pending input");
        foreach (float bad in new[] { -1f, float.NaN, float.NegativeInfinity, float.PositiveInfinity })
            Check(!state.QueuePress(bad, 0, false) && !state.HasPendingInput, "invalid time cannot record input: " + bad);
        state.QueuePress(1f, 0, false); var request = Peek(state, 1f);
        Check(!state.TryPeekReady(.9f, false, out _) && state.HasPendingInput, "backward sample cannot destroy existing input");
        Check(!state.CommitStart(1f, request, 0f, First) && state.GroundNextIndex == 0, "invalid facing cannot advance combo");
        Check(!state.Interrupt(.9f) && state.HasPendingInput, "backward interruption cannot cancel current input");
        Check(state.CommitStart(1f, request, 1f, First), "valid request survives rejected time/facing samples");
        Check(!state.Land(.5f) && state.IsAttackLocked(1f), "backward landing cannot alter active locks");
        state.QueuePress(1.1f, 0, false); state.ResetAll();
        Check(!state.HasPendingInput && state.CurrentAttack == null && state.GroundNextIndex == 0 && state.AirNextIndex == 0,
            "scene/owner reset clears action, input and both chains");
        Check(!state.IsAttackLocked(0f) && !state.IsMoveLocked(0f) && !state.IsAllInputLocked(0f), "scene reset clears old action deadlines");
        Check(Start(state, 0f).ComboIndex == 0, "reset permits fresh zero-time scene clock and starts A");
        state.ResetAll();
        Check(!state.CommitStart(0f, request, 1f, Unlocked), "pre-reset preview cannot be reused in new scene");
    }
}
