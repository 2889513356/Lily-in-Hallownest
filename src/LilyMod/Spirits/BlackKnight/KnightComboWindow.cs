// 不依赖 Unity 的黑骑士连段链策略。
// 规则（用户 2026-11-08 明确）：黑骑士完全消失，或斩首者成功施放，
// 当前连段立即归零，下一刀从第一段开始；两者都不给莉莉加前后摇或移动锁。
using System;

namespace LilyMod
{
    public static class KnightComboWindow
    {
        // A broken chain restarts at the first segment on the next attack.
        public const int Broken = -1;

        public static int Next(int current, int length, bool chained)
        {
            if (length <= 0) return 0;
            if (!chained || current == Broken) return 0;
            int next = (current + 1) % length;
            return next < 0 ? 0 : next;
        }

        public static bool ShouldBreak(bool knightDisappeared, bool executionerCast)
        {
            return knightDisappeared || executionerCast;
        }
    }
}
