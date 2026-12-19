using UnityEngine;

namespace LilyMod
{
    // One unit is a plain native slash at the current upgrade. No per-save cache.
    internal static class SpiritDamage
    {
        internal static int Nail => PlayerData.instance != null ? PlayerData.instance.GetInt("nailDamage") : 5;

        // Most limited spirits use level-six EL hit windows. Their authored rates
        // already split one attack across multiple contacts.
        internal static int LevelSixPower => Nail * 2;
        internal static int LevelSixHit(float rate) => Scale(LevelSixPower, rate);

        internal static int Scale(float power, float rate) =>
            Mathf.Max(1, Mathf.RoundToInt(power * rate));

        internal static int Eleine(int stage) => Scale(Nail, stage == 2 ? 1.5f : 1f);

        internal static int Shadow() => Scale(Nail, ShadowData.AttackFactor * ShadowData.HitDamageRate);

        internal static int Merchant(int level, int index) =>
            Scale(Nail * WesternMerchantData.GetDamageRates(level)[index], WesternMerchantData.AttackFactor(level));

        // The native knight arrives with charm damage applied. Only hammer hits
        // need to calculate their melee bonuses before the final rounding.
        internal static int Hammer(float rate)
        {
            var pd = PlayerData.instance;
            float power = Nail;
            if (pd.GetBool("equippedCharm_25")) power *= 1.5f;
            if (pd.GetBool("equippedCharm_6") && pd.health == 1) power *= 1.75f;
            return Scale(power, rate);
        }
    }
}
