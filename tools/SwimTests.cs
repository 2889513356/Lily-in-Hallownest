// 游泳动作选择器回归：直接编译生产文件 LilySwimSelector.cs，验证 EL 动画映射、
// 优先级与边界值。不依赖 Unity / 游戏进程。
using System;
using System.Collections.Generic;
using LilyMod;

class SwimTests
{
    static int count;
    static void Check(bool b, string n) { count++; if (!b) throw new Exception(n); }

    // 必须真实存在于运行时骨骼 p0001_Lily-data.skel（spine/anims.txt）
    static readonly HashSet<string> Valid = new HashSet<string> {
        "swim/swim_idle", "swim/swim_forward", "swim/swim_up", "swim/swim_down",
        "swim/swim_forward_turn", "swim/swim_idle_turn",
        "swim/swim_dodge_forward", "swim/swim_dodge_up", "swim/swim_dodge_down",
        "swim/swim_dodge_halfup", "swim/swim_dodge_halfdown",
        "swim/dive_pray_loop"
    };

    static LilySwimSelector.Choice Sel(bool swimming, float mv, float vt,
        bool dashing = false, bool focusing = false, bool turn = false)
    {
        return LilySwimSelector.Select(new LilySwimSelector.Input {
            Swimming = swimming, Move = mv, Vert = vt,
            Dashing = dashing, Focusing = focusing, TurnActive = turn
        });
    }

    static void Expect(float mv, float vt, string anim, bool loop,
        bool dashing = false, bool focusing = false, bool turn = false)
    {
        var c = Sel(true, mv, vt, dashing, focusing, turn);
        Check(c.Animation == anim, "expected " + anim + " got " + c.Animation +
              " [mv=" + mv + " vt=" + vt + " dash=" + dashing + " focus=" + focusing + " turn=" + turn + "]");
        Check(c.Loop == loop, "loop mismatch for " + anim);
    }

    static void Main()
    {
        // 非游泳完全交还给原有状态机
        Check(Sel(false, 1f, 1f).Animation == null, "non-swimming must not select");
        Check(Sel(false, 0f, 0f, true, true, true).Animation == null, "non-swimming ignores all flags");

        // 基础游动：静止 / 前游 / 上游 / 下游
        Expect(0f, 0f, "swim/swim_idle", true);
        Expect(1f, 0f, "swim/swim_forward", true);
        Expect(-1f, 0f, "swim/swim_forward", true);
        Expect(0f, 1f, "swim/swim_up", true);
        Expect(0f, -1f, "swim/swim_down", true);
        Expect(1f, 1f, "swim/swim_forward", true);   // 斜向归入前游
        Expect(-1f, -1f, "swim/swim_forward", true);

        // 死区：0.29 不算方向，0.3 算
        Expect(0.29f, 0f, "swim/swim_idle", true);
        Expect(0.3f, 0f, "swim/swim_forward", true);
        Expect(0f, -0.29f, "swim/swim_idle", true);
        Expect(0f, -0.3f, "swim/swim_down", true);

        // EL CA_DiveDodge 五方向水中冲刺，全部一次性
        Expect(0f, 0f, "swim/swim_dodge_forward", false, dashing: true);
        Expect(1f, 0f, "swim/swim_dodge_forward", false, dashing: true);
        Expect(0f, 1f, "swim/swim_dodge_up", false, dashing: true);
        Expect(0f, -1f, "swim/swim_dodge_down", false, dashing: true);
        Expect(1f, 1f, "swim/swim_dodge_halfup", false, dashing: true);
        Expect(-1f, -1f, "swim/swim_dodge_halfdown", false, dashing: true);
        // 冲刺优先于祈祷和转身
        Expect(1f, 1f, "swim/swim_dodge_halfup", false, dashing: true, focusing: true, turn: true);

        // 水中祈祷（EL 的 dive_pray_loop），优先于转身
        Expect(1f, 0f, "swim/dive_pray_loop", true, focusing: true, turn: true);

        // 转身：移动中 / 静止，都是一次性
        Expect(1f, 0f, "swim/swim_forward_turn", false, turn: true);
        Expect(0f, 0f, "swim/swim_idle_turn", false, turn: true);

        // NaN / Infinity 必须退回 idle，不能变成随机方向
        foreach (float bad in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity })
        {
            Expect(bad, 0f, "swim/swim_idle", true);
            Expect(0f, bad, "swim/swim_idle", true);
            Expect(bad, bad, "swim/swim_idle", true);
            Check(Sel(true, bad, 0f, true).Animation == "swim/swim_dodge_forward", "bad input dash forward");
        }

        // 穷举：所有输出都必须在骨骼里真实存在，且 loop 语义固定
        float[] vals = { -1f, -0.5f, -0.29f, 0f, 0.29f, 0.5f, 1f };
        int cases = 0;
        foreach (float mv in vals) foreach (float vt in vals)
        foreach (bool dash in new[] { false, true })
        foreach (bool focus in new[] { false, true })
        foreach (bool turn in new[] { false, true })
        {
            var c = Sel(true, mv, vt, dash, focus, turn);
            Check(c.Animation != null, "swimming always selects an animation");
            Check(Valid.Contains(c.Animation), "animation missing from skeleton: " + c.Animation);
            // 优先级 Dashing > Focusing > TurnActive； Focusing 是循环动画，会盖掉 turn
            bool once = dash || (turn && !focus);
            Check(c.Loop == !once, "loop semantics for " + c.Animation);
            cases++;
        }
        Check(cases == 7 * 7 * 8, "case count");

        Console.WriteLine("SWIM HARNESS PASS: " + count + " checks, " + cases +
            " input combinations; production selector + EL skeleton animation whitelist.");
    }
}
