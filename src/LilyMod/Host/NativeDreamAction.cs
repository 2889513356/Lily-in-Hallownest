using System;
using System.Collections.Generic;
using System.Reflection;
using GlobalEnums;
using HutongGames.PlayMaker;
using UnityEngine;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace LilyMod
{
    /// <summary>Observes the hero's existing Dream Nail FSM. It never sends events,
    /// changes input, sets FSM variables, invokes attacks or writes host animation.
    /// One instance belongs to one LilyActor; Dispose it when the actor is destroyed.</summary>
    internal sealed class NativeDreamAction : IDisposable
    {
        readonly struct NativeTransition
        {
            public readonly string Name; public readonly double At;
            public NativeTransition(string name, double at) { Name = name; At = at; }
        }
        readonly List<NativeTransition> pending = new List<NativeTransition>();
        HeroController owner;
        PlayMakerFSM machine;
        Fsm subscribed;
        Component animator;
        PropertyInfo currentClip, clipTime, clipFps;
        MethodInfo getClip;
        DreamActionTiming timing = DreamActionTiming.NativeDefault;
        int scene = int.MinValue;
        double nextBindAt;
        bool disposed;
        public DreamActionState State { get; } = new DreamActionState();

        public void Tick(HeroController hero, double now)
        {
            if (disposed || !State.BeginFrame(now)) { pending.Clear(); return; }
            // Unity's destroyed-object equality treats an old hero as null; use
            // reference identity so that its managed FSM listener is still removed.
            if (!ReferenceEquals(hero, owner))
            {
                if (!ReferenceEquals(owner, null)) State.Suspend(DreamActionEndReason.ObserverLost);
                Unbind(); owner = hero; nextBindAt = 0; scene = int.MinValue;
            }
            int currentScene = UnitySceneManager.GetActiveScene().handle;
            if (scene != int.MinValue && scene != currentScene)
            {
                State.Suspend(DreamActionEndReason.SceneChanged); pending.Clear();
            }
            scene = currentScene;
            if (Interrupted(hero))
            {
                State.Suspend(DreamActionEndReason.Interrupted); pending.Clear(); return;
            }
            if (machine == null || subscribed == null)
            {
                if (now >= nextBindAt) { nextBindAt = now + .5; Bind(hero); }
                if (machine == null || subscribed == null)
                { State.Suspend(DreamActionEndReason.ObserverLost); return; }
            }
            if (!machine.isActiveAndEnabled)
            { State.Suspend(DreamActionEndReason.ObserverLost); pending.Clear(); return; }

            // StateChanged runs before FsmState.OnEnter. Capture names there, then
            // read the current clip here after the FSM's own actions have run.
            for (int i = 0; i < pending.Count; i++)
            {
                var p = pending[i];
                State.Observe(Math.Min(now, p.At), p.Name, timing, transition: true);
            }
            pending.Clear();
            string name = machine.ActiveStateName ?? "";
            string nativeClip; float age, duration;
            ReadClip(out nativeClip, out age, out duration);
            var active = subscribed.ActiveState;
            float stateAge = active != null && active.Name == name ? Math.Max(0f, active.StateTime) : -1f;
            var actualTiming = WithCurrentDuration(timing, nativeClip, duration);
            State.Observe(now, name, actualTiming, stateAge, nativeClip, age);
        }

        public void Reset() { pending.Clear(); State.Reset(); }
        public void Dispose()
        {
            if (disposed) return;
            Unbind(); State.Reset(); owner = null; disposed = true;
        }
        static bool Interrupted(HeroController h) => h == null || !h.isActiveAndEnabled || h.cState == null ||
            h.cState.dead || h.cState.recoiling || h.cState.recoilFrozen || h.cState.hazardDeath ||
            h.cState.hazardRespawning || h.cState.transitioning ||
            h.transitionState != HeroTransitionState.WAITING_TO_TRANSITION;

        void Bind(HeroController hero)
        {
            Unbind();
            foreach (var candidate in hero.GetComponents<PlayMakerFSM>())
                if (candidate != null && candidate.FsmName == "Dream Nail") { machine = candidate; break; }
            if (machine == null || machine.Fsm == null) return;
            subscribed = machine.Fsm; subscribed.StateChanged += OnStateChanged;
            animator = hero.GetComponent("tk2dSpriteAnimator");
            if (animator != null)
            {
                var type = animator.GetType();
                currentClip = type.GetProperty("CurrentClip"); clipTime = type.GetProperty("ClipTimeSeconds");
                clipFps = type.GetProperty("ClipFps"); getClip = type.GetMethod("GetClipByName", new[] { typeof(string) });
            }
            timing = new DreamActionTiming(ClipDuration("DN Start"), ClipDuration("DN Charge"),
                ClipDuration("DN Slash Antic"), ClipDuration("DN Slash"), .3f, .17f);
        }
        void Unbind()
        {
            if (subscribed != null) subscribed.StateChanged -= OnStateChanged;
            subscribed = null; machine = null; animator = null; currentClip = clipTime = clipFps = null; getClip = null;
            pending.Clear();
        }
        void OnStateChanged(FsmState state)
        {
            if (disposed || state == null) return;
            // A disabled presentation may stop ticking; bound the journal without
            // touching the native FSM or losing the newest command's transitions.
            if (pending.Count >= 256) pending.RemoveAt(0);
            pending.Add(new NativeTransition(state.Name ?? "", Time.timeAsDouble));
        }
        float ClipDuration(string name)
        {
            try { return ObjectDuration(getClip?.Invoke(animator, new object[] { name })); }
            catch { return 0f; }
        }
        void ReadClip(out string name, out float age, out float duration)
        {
            name = ""; age = -1f; duration = 0f;
            if (animator == null || currentClip == null) return;
            try
            {
                var clip = currentClip.GetValue(animator, null); if (clip == null) return;
                name = Convert.ToString(clip.GetType().GetField("name")?.GetValue(clip)) ?? "";
                age = clipTime != null ? Convert.ToSingle(clipTime.GetValue(animator, null)) : -1f;
                duration = ObjectDuration(clip);
                float baseFps = Convert.ToSingle(clip.GetType().GetField("fps")?.GetValue(clip) ?? 0f);
                float actualFps = clipFps != null ? Convert.ToSingle(clipFps.GetValue(animator, null)) : 0f;
                if (baseFps > 0f && actualFps > 0f) duration *= baseFps / actualFps;
            }
            catch { name = ""; age = -1f; duration = 0f; }
        }
        static float ObjectDuration(object clip)
        {
            if (clip == null) return 0f;
            var type = clip.GetType();
            var property = type.GetProperty("Duration");
            if (property != null) return Convert.ToSingle(property.GetValue(clip, null));
            var frames = type.GetField("frames")?.GetValue(clip) as Array;
            float fps = Convert.ToSingle(type.GetField("fps")?.GetValue(clip) ?? 0f);
            return fps > 0f && frames != null ? frames.Length / fps : 0f;
        }
        static DreamActionTiming WithCurrentDuration(DreamActionTiming t, string clip, float duration) =>
            new DreamActionTiming(clip == "DN Start" ? duration : t.Windup, clip == "DN Charge" ? duration : t.Hold,
                clip == "DN Slash Antic" ? duration : t.Antic, clip == "DN Slash" ? duration : t.SlashClip, t.Release, t.Cancel);
    }
}
