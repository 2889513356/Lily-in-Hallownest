using System;

namespace LilyMod
{
    internal enum PogoActionPhase { None, Windup, Strike, Bounce, Recover }

    // Visual clock only. The host still owns collision, damage, gravity and every bounce.
    internal sealed class PogoActionState
    {
        internal const float BounceDuration = .16f;
        internal const float RecoverDuration = .14f;
        double startedAt, strikeAt, endAt, pendingExpiresAt, strikeDuration, bounceAt = double.NaN, lastNow;
        bool strikeObserved;
        public PogoActionPhase Phase { get; private set; }
        public float Age { get; private set; }
        public float Progress { get; private set; }
        public float ActionAge => Active ? (float)Math.Max(0, lastNow - startedAt) : 0f;
        public bool Active => Phase != PogoActionPhase.None;
        public bool WasBounce => !double.IsNaN(bounceAt);

        public void Begin(double now, float windup, float strike)
        {
            Reset();
            if (!Finite(now) || !Finite(windup) || !Finite(strike)) return;
            startedAt = lastNow = now;
            strikeAt = now + Math.Max(0f, windup);
            strikeDuration = Math.Max(.01f, strike);
            endAt = strikeAt + strikeDuration;
            // The request clock only bounds a missing host notification. It must
            // never generate a strike, hit or miss recovery on its own.
            pendingExpiresAt = endAt + RecoverDuration;
            Tick(now, true);
        }

        public void Tick(double now, bool allowed)
        {
            if (!allowed || !Finite(now) || now < lastNow) { Reset(); return; }
            lastNow = now;
            // Begin installs a new clock; an inactive completed clock stays inactive.
            if (endAt <= startedAt) return;
            if (!strikeObserved)
            {
                if (now >= pendingExpiresAt) Reset();
                else Set(PogoActionPhase.Windup, now, startedAt, strikeAt - startedAt);
            }
            else if (!double.IsNaN(bounceAt))
            {
                if (now < bounceAt + BounceDuration) Set(PogoActionPhase.Bounce, now, bounceAt, BounceDuration);
                else if (now < bounceAt + BounceDuration + RecoverDuration)
                    Set(PogoActionPhase.Recover, now, bounceAt + BounceDuration, RecoverDuration);
                else Reset();
            }
            else if (now < endAt) Set(PogoActionPhase.Strike, now, strikeAt, endAt - strikeAt);
            else if (now < endAt + RecoverDuration) Set(PogoActionPhase.Recover, now, endAt, RecoverDuration);
            else Reset();
        }

        // Called only after the host actually issued this downward slash (or
        // immediately when adopting an already-running unpatched native slash).
        // Preserve its requested duration, but align its origin to the real host
        // call rather than the frame-countdown estimate used for the windup.
        public bool NotifyStrike(double now)
        {
            if (!Active || strikeObserved || !Finite(now) || now < lastNow) return false;
            if (now >= pendingExpiresAt) { Reset(); return false; }
            strikeObserved = true;
            strikeAt = now; endAt = now + strikeDuration;
            Tick(now, true);
            return true;
        }

        public bool NotifyBounce(double now)
        {
            if (!strikeObserved || !Finite(now) || now < lastNow || now < strikeAt || now > endAt ||
                Phase != PogoActionPhase.Strike) return false;
            bounceAt = now;
            Tick(now, true);
            return true;
        }

        void Set(PogoActionPhase phase, double now, double start, double duration)
        {
            Phase = phase;
            Age = (float)Math.Max(0, now - start);
            Progress = duration <= 0 ? 1f : (float)Math.Max(0, Math.Min(1, (now - start) / duration));
        }

        public void Reset()
        {
            Phase = PogoActionPhase.None; Age = Progress = 0f;
            startedAt = strikeAt = endAt = pendingExpiresAt = strikeDuration = lastNow = 0;
            strikeObserved = false; bounceAt = double.NaN;
        }
        static bool Finite(double value) => !double.IsNaN(value) && !double.IsInfinity(value);
    }
}
