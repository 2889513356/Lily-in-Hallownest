namespace LilyMod
{
    // Verified from DT_Spirit_s5040 level 6 -> CD_s5040_Lv3 and
    // CACSummonEntry_s5040_LV3_{Combo,Air}_01..05 (2026-11-15).
    // Both entry chains reference GROUND CA_s5040_LV3_Combo_01..05;
    // unused similarly named Air CA assets are NOT the active command chain.
    internal static class EleineComboData
    {
        public const int Count = 5;
        public const float AnimationStart = .1f;
        public const float ComboResetGap = 1.1f; // Existing host input grace, not source data.
        static readonly int[] stages = {0,1,0,1,2};
        static readonly float[] fire = {.25f,.17f,.25f,.17f,.30f};
        public static int Stage(int step) => stages[step];
        public static float FireDelay(int step) => fire[step];
        // ALL input lock is .45 for steps 1..4; final recovery .70.
        public static float Recovery(int step) => step == Count-1 ? .70f : .45f;
        public static bool AirExhausted(int casts) => casts >= Count;
        public static float HoverDuration(int step, int airCasts) =>
            step == Count-1 ? .60f : Recovery(step) + (airCasts < Count ? .10f : 0f);
    }
}
