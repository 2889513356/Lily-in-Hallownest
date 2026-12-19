using System;

// Standalone reference extracted from the installed original EL executable.
// No Unity PerlinNoise, no canonical Ken Perlin permutation substitution.
namespace LilyMod
{
internal static class WesternMerchantFollow
{
    private static readonly byte[] Permutation = {
        63, 9, 212, 205, 31, 128, 72, 59, 137, 203, 195, 170, 181, 115, 165, 40,
        116, 139, 175, 225, 132, 99, 222, 2, 41, 15, 197, 93, 169, 90, 228, 43,
        221, 38, 206, 204, 73, 17, 97, 10, 96, 47, 32, 138, 136, 30, 219, 78,
        224, 13, 193, 88, 134, 211, 7, 112, 176, 19, 106, 83, 75, 217, 85, 0,
        98, 140, 229, 80, 118, 151, 117, 251, 103, 242, 81, 238, 172, 82, 110, 4,
        227, 77, 243, 46, 12, 189, 34, 188, 200, 161, 68, 76, 171, 194, 57, 48,
        247, 233, 51, 105, 5, 23, 42, 50, 216, 45, 239, 148, 249, 84, 70, 125,
        108, 241, 62, 66, 64, 240, 173, 185, 250, 49, 6, 37, 26, 21, 244, 60,
        223, 255, 16, 145, 27, 109, 58, 102, 142, 253, 120, 149, 160, 124, 156, 79,
        186, 135, 127, 14, 121, 22, 65, 54, 153, 91, 213, 174, 24, 252, 131, 192,
        190, 202, 208, 35, 94, 231, 56, 95, 183, 163, 111, 147, 25, 67, 36, 92,
        236, 71, 166, 1, 187, 100, 130, 143, 237, 178, 158, 104, 184, 159, 177, 52,
        214, 230, 119, 87, 114, 201, 179, 198, 3, 248, 182, 39, 11, 152, 196, 113,
        20, 232, 69, 141, 207, 234, 53, 86, 180, 226, 74, 150, 218, 29, 133, 8,
        44, 123, 28, 146, 89, 101, 154, 220, 126, 155, 122, 210, 168, 254, 162, 129,
        33, 18, 209, 61, 191, 199, 157, 245, 55, 164, 167, 215, 246, 144, 107, 235,
    };
    private static readonly float[] Gradient = { -1f, -.875f, -.75f, -.625f, -.5f, -.375f, -.25f, -.125f, .125f, .25f, .375f, .5f, .625f, .75f, .875f, 1f };

    // Mirror the SSE scalar operation order. The input domain is finite and within int range.
    internal static float Noise(float value)
    {
        float floor = (float)Math.Floor(value);
        float t = value - floor;
        int i = ((int)floor) & 255;
        float a = t * Gradient[Permutation[i] & 15];
        float b = (t - 1f) * Gradient[Permutation[(i + 1) & 255] & 15];
        float t3 = t * t;
        t3 *= t;
        float fade = 6f * t;
        fade -= 15f;
        fade *= t;
        fade += 10f;
        fade *= t3;
        fade += fade;
        float result = b - a;
        result *= fade;
        result += a;
        result += a;
        return result;
    }

    // Original CRT rand is 15 bit; this preserves its discrete phase mapping.
    // The shared original-game CRT random stream cannot be synchronized with Unity's RNG.
    internal static float RandomInitialPhaseFromRand(int randValue)
    {
        return (randValue & 0x7fff) * 0.00019175345369149f;
    }

    internal static float Update(ref float phase, float dt, float frequency, float amplitude, bool perlin)
    {
        if (amplitude == 0f) return 0f;
        phase += dt * frequency;
        return amplitude * (perlin ? Noise(phase) : (float)Math.Sin(phase));
    }
}

}
