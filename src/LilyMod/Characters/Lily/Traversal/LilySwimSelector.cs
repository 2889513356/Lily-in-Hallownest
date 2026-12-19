// EL 原版水面游泳动作选择器（纯逻辑，不依赖 Unity，供回归测试直接编译）。
//
// 取证：
//  - 动画名与时长来自运行时骨骼 p0001_Lily-data.skel（spine/anims.txt，229 个动画）。
//  - 五方向水中冲刺来自 EL 的 CA_DiveDodge（ca_divedodge.json 的
//    DodgeFront / DodgeFowardUp / DodgeUp / DodgeFowardDown / DodgeDown）。
//  - 空洞骑士只有水面游泳一套状态（Surface Idle / Surface Swim / Surface In / ...），
//    没有 EL 的「潜水 Diving」独立状态，因此主集合用 swim/swim_*；
//    swim/dive_* 只借用水中祈祷 dive_pray_loop，其余不切换，避免同一帧两套姿态抖动。
//  - 输入取 HeroController 的 move_input / vertical_input（hk_probe.txt、no-hard-land-il.txt 已核对字段存在）。

using System;

namespace LilyMod
{
    public static class LilySwimSelector
    {
        /// <summary>小于该值的方向输入视为无输入，避免手柄漂移导致动作反复切换。</summary>
        public const float Deadzone = 0.3f;

        public struct Input
        {
            public bool Swimming;      // HeroControllerStates.swimming
            public bool Dashing;       // HeroControllerStates.dashing（水中冲刺）
            public bool Focusing;      // 蓄力/祈祷 -> EL 的 dive_pray_loop
            public bool TurnActive;    // 一次性转身动画窗口内
            public float Move;         // move_input，水平
            public float Vert;         // vertical_input，上正下负
        }

        public struct Choice
        {
            public string Animation;   // 为 null 表示当前不是游泳，调用方走原有状态机
            public bool Loop;
        }

        public static Choice Select(Input i)
        {
            if (!i.Swimming) return new Choice { Animation = null, Loop = false };

            float mv = i.Move, vt = i.Vert;
            // NaN / 无穷不能参与方向判定，否则会静默落到 idle
            if (float.IsNaN(mv) || float.IsInfinity(mv)) mv = 0f;
            if (float.IsNaN(vt) || float.IsInfinity(vt)) vt = 0f;
            bool forward = Math.Abs(mv) >= Deadzone;
            bool up = vt >= Deadzone;
            bool down = vt <= -Deadzone;

            // EL CA_DiveDodge：五个方向的水中冲刺，全部为一次性动画
            if (i.Dashing)
            {
                if (up) return Once(forward ? "swim/swim_dodge_halfup" : "swim/swim_dodge_up");
                if (down) return Once(forward ? "swim/swim_dodge_halfdown" : "swim/swim_dodge_down");
                return Once("swim/swim_dodge_forward");
            }

            if (i.Focusing) return LoopAnim("swim/dive_pray_loop");

            // 方向翻转：移动中用 forward_turn，静止时用 idle_turn，都是一次性
            if (i.TurnActive) return Once(forward ? "swim/swim_forward_turn" : "swim/swim_idle_turn");

            if (up && !forward) return LoopAnim("swim/swim_up");
            if (down && !forward) return LoopAnim("swim/swim_down");
            if (forward) return LoopAnim("swim/swim_forward");
            return LoopAnim("swim/swim_idle");
        }

        static Choice LoopAnim(string a) { return new Choice { Animation = a, Loop = true }; }
        static Choice Once(string a) { return new Choice { Animation = a, Loop = false }; }
    }
}
