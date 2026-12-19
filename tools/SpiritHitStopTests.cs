using System;
using System.Reflection;
using LilyMod;
using UnityEngine;
using UnityEngine.SceneManagement;

namespace GlobalEnums { enum GameState { PLAYING, PAUSED, EXITING } }
namespace UnityEngine
{
    class MonoBehaviour
    {
        public bool enabled
        {
            set => GetType().GetMethod(value ? "OnEnable" : "OnDisable",
                BindingFlags.Instance | BindingFlags.NonPublic).Invoke(this, null);
        }
    }
    static class Time
    {
        public static int frameCount;
        public static double realtimeSinceStartupAsDouble;
        public static float Native = 1f, Guard = 1f;
        public static float timeScale => TimeManager.Holds == 0 ? Math.Min(Native, Guard) : 0f;
    }
}
namespace UnityEngine.SceneManagement
{
    struct Scene { }
    static class SceneManager
    {
        public static event Action<Scene, Scene> activeSceneChanged;
        public static void Change() => activeSceneChanged?.Invoke(default, default);
    }
}
namespace HarmonyLib
{
    static class AccessTools { public static MethodInfo Method(Type t, string name, Type[] args) => t.GetMethod(name, args); }
    class HarmonyMethod
    {
        public readonly MethodInfo Method;
        public HarmonyMethod(Type t, string name) => Method = t.GetMethod(name, BindingFlags.Static | BindingFlags.NonPublic);
    }
    class Harmony
    {
        public Harmony(string id) { }
        public void Patch(MethodInfo target, HarmonyMethod prefix)
        {
            if (target == null) throw new MissingMethodException();
            GameManager.Prefix = prefix.Method.CreateDelegate<Func<GameManager, int, bool>>();
        }
        public void UnpatchSelf() => GameManager.Prefix = null;
    }
}
class GameManager
{
    public static GameManager UnsafeInstance = new GameManager();
    public static Func<GameManager, int, bool> Prefix;
    public bool isPaused, TimeSlowed;
    public GlobalEnums.GameState gameState = GlobalEnums.GameState.PLAYING;
    public int Stops;
    public void FreezeMoment(int type)
    {
        if (Prefix != null && !Prefix(this, type)) return;
        TimeSlowed = true;
        Stops++;
    }
}
static class TimeManager
{
    public static int Holds;
    public class TimeControlInstance
    {
        public enum Type { MinValue }
        public void Release() => Holds--;
    }
    public static TimeControlInstance CreateTimeControl(float speed, TimeControlInstance.Type mode)
    {
        if (speed != 0f || mode != TimeControlInstance.Type.MinValue) throw new ArgumentException();
        Holds++;
        return new TimeControlInstance();
    }
}
class SpiritMenu { public static SpiritMenu Instance = new SpiritMenu(); public bool Open; }
static class MainWeaponBalance { public static bool InEnemyDeath; }
static class ModLog { public static void Warn(string message) => throw new Exception(message); }

static class SpiritHitStopTests
{
    static readonly SpiritHitStop Driver = new SpiritHitStop();
    static readonly GameManager Host = GameManager.UnsafeInstance;
    static readonly Action Tick = typeof(SpiritHitStop).GetMethod("Update", BindingFlags.Instance | BindingFlags.NonPublic)
        .CreateDelegate<Action>(Driver);
    static int checks;
    static void Check(bool condition, string failure)
    {
        if (!condition) throw new Exception(failure);
        checks++;
    }

    static void Step(double seconds)
    {
        Time.frameCount++;
        Time.realtimeSinceStartupAsDouble += seconds;
        Tick();
    }

    static void GroupKill(int fps, float duration, int targets)
    {
        var combat = new KnightCombatState();
        combat.QueuePress(0f, 0, false);
        combat.TryPeekReady(0f, false, out var request);
        Check(combat.CommitStart(0f, request, 1f, new KnightCombatProfile(.35f, .3f, .2f, 1f)),
            "could not start strike");
        Host.Stops = 0;
        MainWeaponBalance.InEnemyDeath = true;
        for (int i = 0; i < targets; i++)
        {
            Host.FreezeMoment(1);
            SpiritHitStop.TryBegin(duration);
        }
        MainWeaponBalance.InEnemyDeath = false;
        Check(Host.Stops == 1, "stacked identical death stops");
        Check(TimeManager.Holds == 1 && Time.timeScale == 0, "expected a single weapon hold");
        float gameTime = 0;
        for (int frame = 1; frame <= fps; frame++)
        {
            // A host kill ramps down, stops, then ramps back up independently.
            double t = (double)frame / fps;
            Time.Native = (float)Math.Clamp(t < .04 ? 1 - t / .04 : (t - .07) / .04, 0, 1);
            Host.TimeSlowed = t < .11;
            Step(1d / fps);
            if (Math.Abs(t - duration) > .00001)
                Check(TimeManager.Holds == (t < duration ? 1 : 0), "missed weapon deadline");
            gameTime += Time.timeScale / fps;
        }
        Check(Time.timeScale == 1 && !combat.IsMoveLocked(gameTime) && !combat.IsAllInputLocked(gameTime),
            "movement still locked after kill");
    }

    static void Main()
    {
        Driver.enabled = true;
        for (int fps = 20; fps <= 240; fps++)
            foreach (float duration in new[] { .025f, .1f })
                foreach (int targets in new[] { 1, 8 }) GroupKill(fps, duration, targets);

        SpiritHitStop.TryBegin(.025f);
        SpiritHitStop.TryBegin(.1f);
        SpiritHitStop.TryBegin(.025f);
        Step(.030);
        Check(TimeManager.Holds == 1, "shorter hit shortened the long one");
        Check(!SpiritHitStop.TryBegin(.1f), "repeating frozen contact extended the deadline");
        Time.Guard = .2f;
        Step(.071);
        Check(Time.timeScale == .2f, "guard slow motion was overwritten");
        Time.Guard = 1;

        SpiritHitStop.TryBegin(.1f);
        Host.isPaused = true;
        Time.Native = 0;
        Step(.2);
        Check(TimeManager.Holds == 0 && Time.timeScale == 0, "pause lost or hold leaked");
        Check(!SpiritHitStop.TryBegin(.1f), "paused hit accepted");
        Host.isPaused = false;
        Time.Native = 1;
        SpiritMenu.Instance.Open = true;
        Check(!SpiritHitStop.TryBegin(.1f), "skill menu was interrupted");
        SpiritMenu.Instance.Open = false;

        MainWeaponBalance.InEnemyDeath = true;
        Host.Stops = 0;
        Host.FreezeMoment(1);
        Host.FreezeMoment(3);
        MainWeaponBalance.InEnemyDeath = false;
        Host.FreezeMoment(1);
        Check(Host.Stops == 3, "unrelated native freeze suppressed");
        Step(.016);
        MainWeaponBalance.InEnemyDeath = true;
        Host.FreezeMoment(1);
        Check(Host.Stops == 4, "a new frame was suppressed");

        SpiritHitStop.TryBegin(.1f);
        SceneManager.Change();
        Check(Time.timeScale == 1, "scene inherited hold");
        SpiritHitStop.TryBegin(.1f);
        SpiritHitStop.Shutdown();
        Check(Time.timeScale == 1 && GameManager.Prefix == null && !SpiritHitStop.TryBegin(.1f),
            "disabled driver kept control");
        Console.WriteLine($"SpiritHitStopTests passed {checks} checks across 884 simulated kill scenarios");
    }
}
