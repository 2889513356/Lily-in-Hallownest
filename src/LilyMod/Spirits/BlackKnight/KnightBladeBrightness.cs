// Host display compensation after atlas tone mapping; not original UE exposure.
namespace LilyMod
{
    internal static class KnightBladeBrightness
    {
        // Screenshot-guided HK visual tuning, not a recovered EL engine constant.
        // Age stays in animation seconds for geometry. Only the material tail stretches.
        internal static float TailSeconds(int layer) => layer == 0 ? .08f : (layer == 1 ? .09f : .075f);
        internal static float VisualLife(float sourceLife, int layer, float rate)
            => sourceLife + System.Math.Max(0f, rate) * TailSeconds(layer);
        internal static float MaterialTime(float age, float sourceLife, int layer, float rate)
        {
            float knee = sourceLife * .35f;
            float life = VisualLife(sourceLife, layer, rate);
            float t = age <= knee ? age / sourceLife
                : .35f + .65f * (age - knee) / (life - knee);
            return System.Math.Max(0f, System.Math.Min(1f, t));
        }
        internal static float Gain(int layer)
        {
            switch(layer)
            {
                // User-requested overall +20% RGB gain; keep layer ratios and alpha.
                case 0: return 1.32f; // Dark red residue, below both luminous layers.
                case 1: return 1.74f; // Violet/pink companion.
                case 2: return 1.98f; // Cream core with a warm orange fringe.
                default: return 1f;
            }
        }
    }
}
