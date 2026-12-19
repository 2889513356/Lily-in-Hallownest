using System;
using LilyMod;
internal static class PogoActionStateTests
{
    static int checks;
    static void Check(bool condition, string message) { checks++; if (!condition) throw new Exception(message); }
    static void Main()
    {
        var state = new PogoActionState();
        state.Tick(10, true); Check(!state.Active, "Idle cannot start itself");
        Check(!state.NotifyStrike(10), "An idle clock cannot adopt an unsolicited release");
        Check(!state.NotifyBounce(10), "An idle clock cannot adopt an unsolicited bounce");
        state.Begin(10, .08f, .28f); Check(state.Phase == PogoActionPhase.Windup, "Windup starts");
        Check(!state.NotifyBounce(10.02), "No bounce before native attack release");
        state.Tick(10.081, true);
        Check(state.Phase == PogoActionPhase.Windup && state.Progress == 1, "Estimated delay alone never releases a strike");
        Check(!state.NotifyBounce(10.09), "Mushroom launch after the estimated delay is not a strike");
        Check(state.NotifyStrike(10.10), "Successful native release starts the strike");
        Check(state.Phase == PogoActionPhase.Strike && state.Progress == 0, "Strike clock starts at actual release");
        Check(!state.NotifyStrike(10.11), "Duplicate release cannot restart the strike clock");
        Check(state.NotifyBounce(10.12), "Real native bounce can enter recovery");
        Check(state.Phase == PogoActionPhase.Bounce && state.Progress == 0, "Bounce starts at event");
        Check(!state.NotifyStrike(10.12), "Release cannot restart a bounced action");
        Check(!state.NotifyBounce(10.13), "Duplicate bounce cannot restart animation");
        state.Tick(10.2, true); Check(state.Phase == PogoActionPhase.Bounce && state.Progress > .49f, "Bounce advances");
        state.Tick(10.29, true); Check(state.Phase == PogoActionPhase.Recover, "Bounce recovers");
        state.Tick(10.5, true); Check(!state.Active, "Recovery ends");
        state.Tick(10.6, true); Check(!state.Active, "Completed clock stays completed");
        Check(!state.NotifyStrike(10.6), "Completed command cannot be resurrected by a late release");

        state.Begin(20, .08f, .28f); Check(state.NotifyStrike(20.05), "Early same-frame countdown release is observed");
        Check(state.NotifyBounce(20.06), "Actual early bounce is accepted before originally estimated strikeAt");
        Check(state.Phase == PogoActionPhase.Bounce, "Early native bounce has its dedicated pose");

        state.Begin(25, .08f, .28f); state.Tick(25.2, true);
        Check(state.Phase == PogoActionPhase.Windup, "Late native release keeps terminal windup");
        Check(state.NotifyStrike(25.2), "A delayed actual release is accepted inside the bounded request");
        state.Tick(25.45, true);
        Check(state.Phase == PogoActionPhase.Strike && state.Progress > .89f, "Delayed release retains its full requested strike duration");
        Check(Math.Abs(state.ActionAge - .45f) < .0001f, "ActionAge remains relative to input request");
        state.Tick(25.49, true); Check(state.Phase == PogoActionPhase.Recover, "Delayed strike eventually recovers");
        state.Tick(25.63, true); Check(!state.Active, "Delayed strike recovery is bounded");

        state.Begin(30, .08f, .28f); state.NotifyStrike(30.08); state.Tick(30.361, true);
        Check(state.Phase == PogoActionPhase.Recover, "A miss recovers without fabricating bounce");
        Check(!state.NotifyBounce(30.37), "Unrelated late bounce is ignored");
        state.Tick(30.51, true); Check(!state.Active, "Miss ends");

        state.Begin(35, .08f, .28f); state.Tick(35.4, true);
        Check(state.Phase == PogoActionPhase.Windup && state.Progress == 1, "Missing Flush never fabricates strike or miss recovery");
        state.Tick(35.51, true); Check(!state.Active, "Missing Flush expires at requested end plus recovery");
        Check(!state.NotifyStrike(35.52), "A release after pending expiry cannot revive the action");
        state.Begin(36, .08f, .28f);
        Check(!state.NotifyStrike(36.51) && !state.Active, "A late release also expires stale pending state without a prior Tick");

        state.Begin(37, .08f, .28f); state.NotifyStrike(37.05);
        Check(!state.NotifyStrike(37.2), "A second native notification is ignored");
        state.Tick(37.34, true);
        Check(state.Phase == PogoActionPhase.Recover, "Duplicate notification does not extend the damage pose");
        foreach (var time in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        { state.Begin(time, .08f, .28f); Check(!state.Active, "Invalid start is rejected"); }
        foreach (var time in new[] { double.NaN, double.PositiveInfinity, double.NegativeInfinity })
        {
            state.Begin(38, .08f, .28f);
            Check(!state.NotifyStrike(time) && state.Phase == PogoActionPhase.Windup, "Invalid release cannot corrupt a pending clock");
            Check(state.NotifyStrike(38.08), "Valid release still works after an invalid notification");
        }
        foreach (var phase in new[] { PogoActionPhase.Windup, PogoActionPhase.Strike, PogoActionPhase.Bounce, PogoActionPhase.Recover })
        {
            state.Begin(39, .08f, .28f);
            if (phase != PogoActionPhase.Windup) state.NotifyStrike(39.08);
            if (phase == PogoActionPhase.Bounce) state.NotifyBounce(39.12);
            if (phase == PogoActionPhase.Recover) state.Tick(39.37, true);
            Check(state.Phase == phase, "Cancellation fixture reaches the intended phase");
            state.Tick(39.8, false); Check(!state.Active, "Landing/dash/damage cancel each phase");
            Check(!state.NotifyStrike(39.81), "Cancelled action cannot release");
            Check(!state.NotifyBounce(39.81), "Cancelled action cannot bounce");
        }
        state.Begin(40, .08f, .28f); state.NotifyStrike(40.08); state.Tick(40.1, true); state.Tick(39, true);
        Check(!state.Active, "Reversed scene clock clears action");
        state.Begin(41, .08f, .28f); state.Tick(41.05, true);
        Check(!state.NotifyStrike(41.04) && state.Phase == PogoActionPhase.Windup, "Backdated release is rejected");
        Check(state.NotifyStrike(41.06), "Current release remains usable after a backdated notification");
        Check(!state.NotifyBounce(41.05), "Backdated bounce is rejected");
        state.Begin(45, 0, .28f);
        Check(state.NotifyStrike(45) && state.Phase == PogoActionPhase.Strike && state.Progress == 0, "Native fallback release adds no invented windup");
        state.Begin(46, float.NaN, .28f); Check(!state.Active, "Invalid timing is rejected");
        state.Begin(47, -.1f, -.2f);
        Check(state.NotifyStrike(47), "Negative configured durations retain a minimal finite strike");
        state.Tick(47.02, true); Check(state.Phase == PogoActionPhase.Recover, "Minimal strike still recovers");
        state.Tick(47.16, true); Check(!state.Active, "Minimal strike has a bounded end");
        for (int attempt = 0; attempt < 50; attempt++)
        {
            double start = 50 + attempt * .4;
            state.Begin(start, .08f, .28f);
            Check(state.NotifyStrike(start + .07), "Repeated pogo observes its own native release");
            state.Tick(start + .1, true);
            Check(state.NotifyBounce(start + .12), "Repeated pogo can bounce");
            state.Tick(start + .17, true);
            float progress = state.Progress; state.Tick(start + .17, true);
            Check(state.Progress == progress, "Paused game time does not advance pose");
            state.Begin(start + .25, .08f, .28f);
            Check(state.Phase == PogoActionPhase.Windup && state.Age == 0, "New pogo interrupts old recovery");
            Check(!state.NotifyBounce(start + .34), "New action cannot inherit old strike confirmation");
        }
        Console.WriteLine($"PogoActionState: {checks} checks passed");
    }
}
