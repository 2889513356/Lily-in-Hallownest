using System.Collections.Generic;
using UnityEngine;

namespace LilyMod
{
    /// <summary>
    /// 黑骑士第五刀（attack_E / attack_stand_E）砸地时的镜头震动。
    ///
    /// 原版证据（2026-11-10 核对导出数据）：
    /// - characters/s5000_unknown/s5000_unknown-notify.uasset 中，长 0.9333s 的
    ///   第五刀序列 SpineAnimSequence_23 / _25 各带一条
    ///   SpineAnimNotify_PlayCameraShake_C，引用 BP_CameraShakeLight_C。
    /// - 同序列通知时间集中在 0.40–0.47s（本地时间），与剑身真正贴地的时刻一致。
    /// - 9 条震动通知全部使用同一个 Light 级蓝图；其振幅/频率/时长未随资源导出，
    ///   所以这里是宿主近似：用 HK 自带的轻震动 cue，而不是伪造 UE 数值。
    ///
    /// 只做镜头表现，不参与伤害、硬直、位移或冷却；不改变任何一刀的判定窗口。
    /// </summary>
    internal static class KnightImpactShake
    {
        // CameraShakeCues 的取值就是 cameraShakeFSM 的事件名（游戏内 CameraShake.ShakeSingle
        // 就是把 cue 转成事件发给这个 FSM）。用枚举而不是字面量，枚举改名会在编译期报错。
        internal static readonly string Preferred = CameraShakeCues.SmallShake.ToString();
        // 游戏自己在 HeroController 里发的事件，作为该版本 FSM 没有 SmallShake 时的兜底。
        internal const string Fallback = "EnemyKillShake";

        static int _plays;
        static bool _resolved;
        static string _cue;
        static bool _logged;

        internal static string Cue { get { Resolve(); return _cue; } }
        internal static int Plays { get { return _plays; } }

        /// <summary>触发一次砸地震动。返回是否真的发给了镜头 FSM。</summary>
        internal static bool Play(string reason)
        {
            var cameras = GameCameras.instance;
            if (cameras == null || cameras.cameraShakeFSM == null) return false;
            Resolve();
            if (string.IsNullOrEmpty(_cue)) return false;

            var fsm = cameras.cameraShakeFSM;
            string before = fsm.ActiveStateName;
            fsm.SendEvent(_cue);
            _plays++;
            if (_plays <= 6)
                ModLog.Info("Knight impact shake cue=" + _cue + " state=" + before + "->" +
                    fsm.ActiveStateName + " plays=" + _plays + " reason=" + reason);
            return true;
        }

        /// <summary>
        /// 先读 FSM 真正声明的事件表再选名，避免版本差异下"发了事件但没这个状态"的静默失败。
        /// 只解析一次，并把可用事件名写进日志一次，方便后续调强度时直接换 cue。
        /// </summary>
        static void Resolve()
        {
            if (_resolved) return;
            var cameras = GameCameras.instance;
            // Do not cache a failure: the camera rig may not exist yet on the first call.
            if (cameras == null || cameras.cameraShakeFSM == null) return;
            var declared = DeclaredEvents(cameras.cameraShakeFSM);
            if (declared.Count == 0) { _cue = Preferred; }
            else if (declared.Contains(Preferred)) { _cue = Preferred; }
            else if (declared.Contains(Fallback)) { _cue = Fallback; }
            else
            {
                foreach (var name in declared)
                    if (name != null && name.IndexOf("Shake", System.StringComparison.OrdinalIgnoreCase) >= 0)
                    { _cue = name; break; }
            }
            _resolved = true;
            if (!_logged)
            {
                _logged = true;
                ModLog.Info("Knight impact shake events=" + string.Join(",", declared.ToArray()) +
                    " selected=" + (_cue ?? "none"));
            }
        }

        static List<string> DeclaredEvents(PlayMakerFSM fsm)
        {
            var names = new List<string>();
            try
            {
                var events = fsm.Fsm != null ? fsm.Fsm.Events : null;
                if (events == null) return names;
                for (int i = 0; i < events.Length; i++)
                    if (events[i] != null && !string.IsNullOrEmpty(events[i].Name))
                        names.Add(events[i].Name);
            }
            catch { }
            return names;
        }

        internal static void ResetCounters()
        {
            _plays = 0; _resolved = false; _cue = null; _logged = false;
        }
    }
}
