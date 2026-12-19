using System;
using HarmonyLib;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnitySceneManager = UnityEngine.SceneManagement.SceneManager;

namespace LilyMod
{
    // A lethal hit can already be running the host's FreezeMoment. Overlapping
    // coroutines can clamp both restores to zero before either count drops.
    // Hold a separate minimum instead, leaving the host's own clock untouched.
    internal sealed class SpiritHitStop : MonoBehaviour
    {
        static SpiritHitStop current;
        readonly Harmony hooks = new Harmony("com.lilymod.spirit-hitstop");
        TimeManager.TimeControlInstance hold;
        int startFrame, nativeFrame = -1;
        double started, until;

        void OnEnable()
        {
            current = this;
            UnitySceneManager.activeSceneChanged += SceneChanged;
            try
            {
                hooks.Patch(AccessTools.Method(typeof(GameManager), "FreezeMoment", new[] { typeof(int) }),
                    prefix: new HarmonyMethod(typeof(SpiritHitStop), nameof(BeforeNativeFreeze)));
            }
            catch (Exception error)
            {
                ModLog.Warn("Could not merge simultaneous enemy stops: " + error.Message);
            }
        }

        // A group kill can start one identical native stop per enemy, even
        // without extra weapon feedback. Keep the first one in this hit frame.
        static bool BeforeNativeFreeze(GameManager __instance, int __0)
        {
            var driver = current;
            if (__0 != 1 || driver == null || !MainWeaponBalance.InEnemyDeath ||
                __instance != GameManager.UnsafeInstance || __instance.isPaused ||
                __instance.gameState != GlobalEnums.GameState.PLAYING)
                return true;
            if (driver.nativeFrame == Time.frameCount && __instance.TimeSlowed) return false;
            driver.nativeFrame = Time.frameCount;
            return true;
        }

        internal static bool TryBegin(float seconds)
        {
            var driver = current;
            var gm = GameManager.UnsafeInstance;
            if (driver == null || gm == null || gm.isPaused || gm.gameState != GlobalEnums.GameState.PLAYING ||
                !(seconds > 0f) || float.IsInfinity(seconds) || (SpiritMenu.Instance != null && SpiritMenu.Instance.Open))
                return false;

            // Multiple targets and simultaneous weapons share one deadline.
            // Never refresh a stop indefinitely on contacts repeated at zero speed.
            if (driver.hold != null && driver.startFrame != Time.frameCount) return false;
            if (driver.hold == null)
            {
                if (Time.timeScale <= 0f) return false;
                driver.startFrame = Time.frameCount;
                driver.started = Time.realtimeSinceStartupAsDouble;
                driver.hold = TimeManager.CreateTimeControl(0f, TimeManager.TimeControlInstance.Type.MinValue);
            }
            driver.until = Math.Max(driver.until, driver.started + seconds);
            return true;
        }

        void Update()
        {
            // Update continues even when scaled time and FixedUpdate are stopped.
            if (hold != null && Time.realtimeSinceStartupAsDouble >= until) Release();
        }

        void SceneChanged(Scene previous, Scene next)
        {
            nativeFrame = -1;
            Release();
        }

        void Release()
        {
            var token = hold;
            hold = null;
            until = 0;
            token?.Release();
        }

        void OnDisable()
        {
            UnitySceneManager.activeSceneChanged -= SceneChanged;
            if (current == this) current = null;
            nativeFrame = -1;
            Release();
            hooks.UnpatchSelf();
        }

        internal static void Shutdown()
        {
            if (current != null) current.enabled = false;
        }
    }
}
