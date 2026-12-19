using System;

namespace LilyMod
{
    internal enum DreamActionPhase { None, Windup, Hold, Antic, Release, Recover }
    internal enum DreamActionEndReason { None, Finished, Cancelled, Interrupted, SceneChanged, ObserverLost, ClockReset }

    // Host timings, not EL animation durations. The .3s slash window is the
    // native Dream Nail/Slash Wait; the remaining DN Slash clip is recovery.
    internal readonly struct DreamActionTiming
    {
        public readonly float Windup, Hold, Antic, SlashClip, Release, Cancel;
        public DreamActionTiming(float windup, float hold, float antic, float slashClip, float release, float cancel)
        {
            Windup = Positive(windup, 1f / 3f); Hold = Positive(hold, 7f / 12f);
            Antic = Positive(antic, 5f / 12f); SlashClip = Positive(slashClip, 10f / 18f);
            Release = Positive(release, .3f); Cancel = Positive(cancel, .17f);
        }
        public static DreamActionTiming NativeDefault => new DreamActionTiming(1f / 3f, 7f / 12f, 5f / 12f, 10f / 18f, .3f, .17f);
        public float Recovery => Math.Max(0f, SlashClip - Release);
        static float Positive(float n, float fallback) => float.IsNaN(n) || float.IsInfinity(n) || n <= 0f ? fallback : n;
    }

    /// <summary>Observes the native lifecycle. Timings never generate a release or
    /// finish: only native transitions do. BeginFrame clears one-frame events;
    /// Observe can then consume several transitions, including a short slash.</summary>
    internal sealed class DreamActionState
    {
        double lastNow, actionAt, phaseAt;
        bool clockKnown, suspended, cancelledAction;
        string previousState = "";
        public DreamActionPhase Phase { get; private set; }
        public bool Active => Phase != DreamActionPhase.None;
        public bool SlashActive => Phase == DreamActionPhase.Release;
        public float Age { get; private set; }
        public float Duration { get; private set; }
        public float Progress => Duration > 0f ? Math.Min(1f, Math.Max(0f, Age / Duration)) : 0f;
        public double ActionAge { get; private set; }
        public string NativeStateName { get; private set; } = "";
        public string ClipName { get; private set; } = "";
        public float ClipAge { get; private set; }
        public bool Started { get; private set; }
        public bool Released { get; private set; }
        public bool SlashStarted { get; private set; }
        public bool Ended { get; private set; }
        public bool Cancelled { get; private set; }
        public DreamActionEndReason EndReason { get; private set; }

        public bool BeginFrame(double now)
        {
            Started = Released = SlashStarted = Ended = Cancelled = false;
            EndReason = DreamActionEndReason.None;
            if (!Finite(now) || now < 0 || clockKnown && now < lastNow)
            {
                Suspend(DreamActionEndReason.ClockReset); clockKnown = false; return false;
            }
            clockKnown = true; lastNow = now;
            if (Active) ActionAge = Math.Max(0, now - actionAt);
            return true;
        }

        // transition=true means an actual Fsm.StateChanged notification. A stable
        // snapshot cannot resurrect a command cleared by Reset/scene/damage.
        public void Observe(double now, string nativeState, DreamActionTiming timing,
            float stateAge = -1f, string clipName = "", float clipAge = -1f, bool transition = false)
        {
            if (!Finite(now) || now < 0) return;
            nativeState = nativeState ?? ""; clipName = clipName ?? "";
            NativeStateName = nativeState; ClipName = clipName;
            ClipAge = ValidAge(clipAge) ? clipAge : 0f;
            if (suspended)
            {
                if (IsIdle(nativeState) || transition && nativeState == "Start") suspended = false;
                else { previousState = nativeState; return; }
            }
            DreamActionPhase next = Map(nativeState);
            bool stateChanged = nativeState != previousState;
            if (next == DreamActionPhase.None)
            {
                if (Active)
                {
                    bool explicitCancel = nativeState == "Cancel" || nativeState == "Set" || nativeState.StartsWith("Set ", StringComparison.Ordinal) ||
                        nativeState.StartsWith("Warp ", StringComparison.Ordinal) || nativeState == "Can Set?" || nativeState == "Can Warp?" ||
                        nativeState == "Check Scene" || nativeState == "New Scene" || nativeState == "Leave Dream" || nativeState == "Leave Type";
                    Finish(explicitCancel || cancelledAction ? DreamActionEndReason.Cancelled : DreamActionEndReason.Finished);
                }
                previousState = nativeState; return;
            }
            // These bridge states retain the previous clip at its terminal pose.
            if (nativeState == "Entry Cancel Check" || nativeState == "Dream Gate?")
            {
                previousState = nativeState;
                if (Active) { Age = Math.Max(Age, Duration); ActionAge = Math.Max(0, now - actionAt); }
                return;
            }
            bool newAction = !Active || nativeState == "Start" && stateChanged;
            if (newAction)
            {
                if (Active) Finish(DreamActionEndReason.Finished);
                actionAt = now - (ValidAge(stateAge) ? stateAge : 0f);
                cancelledAction = false; Started = true; EndReason = DreamActionEndReason.None;
            }
            bool cancelledRecovery = nativeState == "Charge Cancel";
            bool phaseChanged = newAction || next != Phase || cancelledRecovery != cancelledAction && next == DreamActionPhase.Recover;
            if (phaseChanged)
            {
                Phase = next; phaseAt = now - (ValidAge(stateAge) ? stateAge : 0f); Age = 0f;
                if (next == DreamActionPhase.Antic) Released = true;
                if (next == DreamActionPhase.Release) { SlashStarted = true; if (newAction) Released = true; }
                if (cancelledRecovery) { cancelledAction = true; Cancelled = true; }
            }
            Duration = next == DreamActionPhase.Windup ? timing.Windup : next == DreamActionPhase.Hold ? timing.Hold :
                next == DreamActionPhase.Antic ? timing.Antic : next == DreamActionPhase.Release ? timing.Release :
                cancelledAction ? timing.Cancel : timing.Recovery;
            float age = (float)Math.Max(0, now - phaseAt);
            string expected = next == DreamActionPhase.Windup ? "DN Start" : next == DreamActionPhase.Hold ? "DN Charge" :
                next == DreamActionPhase.Antic ? "DN Slash Antic" : cancelledAction ? "DN Cancel" : "DN Slash";
            if (clipName == expected && ValidAge(clipAge))
                age = next == DreamActionPhase.Recover && !cancelledAction ? Math.Max(0, clipAge - timing.Release) : clipAge;
            else if (phaseChanged && ValidAge(stateAge)) age = stateAge;
            Age = Math.Max(0f, age);
            ActionAge = Math.Max(0, now - actionAt); previousState = nativeState;
        }

        public void Suspend(DreamActionEndReason reason)
        {
            if (Active) Finish(reason);
            suspended = true; previousState = "";
        }
        public void Reset()
        {
            Phase = DreamActionPhase.None; Age = Duration = ClipAge = 0f; ActionAge = 0;
            NativeStateName = ClipName = previousState = "";
            Started = Released = SlashStarted = Ended = Cancelled = false;
            EndReason = DreamActionEndReason.None; cancelledAction = false; suspended = true; clockKnown = false;
        }
        void Finish(DreamActionEndReason reason)
        {
            Ended = true; EndReason = reason; Cancelled |= reason != DreamActionEndReason.Finished;
            Phase = DreamActionPhase.None; Age = Duration = 0f; ActionAge = 0;
        }
        internal static DreamActionPhase Map(string name)
        {
            switch (name)
            {
                case "Start": case "Entry Cancel Check": return DreamActionPhase.Windup;
                case "Charge": case "Dream Gate?": return DreamActionPhase.Hold;
                case "Slash Antic": return DreamActionPhase.Antic;
                case "Slash": return DreamActionPhase.Release;
                case "Cancelable": case "Cancelable Dash": case "Queuing": case "Charge Cancel": return DreamActionPhase.Recover;
                default: return DreamActionPhase.None;
            }
        }
        static bool IsIdle(string name) => name == "Inactive" || name == "Init" || name == "Fsm Cancel" || name == "Can Dream Nail?";
        static bool Finite(double n) => !double.IsNaN(n) && !double.IsInfinity(n);
        static bool ValidAge(float n) => !float.IsNaN(n) && !float.IsInfinity(n) && n >= 0f;
    }
}
