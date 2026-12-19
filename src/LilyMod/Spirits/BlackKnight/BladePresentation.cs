using System;
namespace LilyMod
{
    // Pure presentation policy shared by the renderer and regression tests.
    internal static class BladePresentation
    {
        // All five ground/air swings use their own PS_S5000_A..E_01 layers.
        public static bool UseOriginalKnightBlade(int segment) => segment >= 0 && segment < 5;
        // Host-plane mapping verified against the rising attack_B sword bounds.
        public static float SecondBladeAngle(float sourceDegrees, float facing) => -sourceDegrees * facing;
        public static float SecondBladeRotation(FxBladeData.Layer layer, int layerIndex, float age, float facing)
        {
            // PS_S5000_B LineShadow rotation-rate module has bEnabled=false.
            if (layerIndex == 0) return 0f;
            return -RotationIntegral(layer.rotation,layer.rotationScale,layer.rotationBias,age,layer.life) * facing;
        }

        // Host composition: preserve source masks/material lifetimes, but place all
        // second-strike layers on the main blade. Source shadow pose stays in the
        // data table; displaying it independently produced a second arc below ground.
        public static FxBladeData.Layer SecondBladePose(FxBladeData.Layer[] layers)
        {
            if (layers == null || layers.Length == 0) throw new ArgumentException("Missing second blade layers", nameof(layers));
            return layers[layers.Length - 1];
        }
        public static float SecondBladePoseRotation(FxBladeData.Layer[] layers, float age, float facing)
        {
            return SecondBladeRotation(SecondBladePose(layers), layers.Length - 1, age, facing);
        }

        public static float AngleOffset(int segment, bool air, float facing)
        {
            float adjustment = segment == 0 ? 12f : (!air && segment == 3 ? -14f : 0f);
            return (-10f + adjustment) * facing;
        }

        public static float MaterialTime(float age, float delay, float life)
        {
            return Math.Max(0f, Math.Min(1f, (age - delay) / Math.Max(0.001f, life)));
        }

        // Integrate the piecewise-linear lookup exactly, including clamped tails.
        // Absolute age sampling prevents different frame rates producing different arcs.
        public static float RotationIntegral(float[] values, float scale, float bias, float age, float life)
        {
            if (values == null || values.Length == 0 || life <= 0f) return 0f;
            float end = Math.Max(0f, Math.Min(1f, age / life));
            if (values.Length == 1 || scale <= 0f) return values[0] * end * life;
            float start = 0f, area = 0f;
            for (int i = 0; i < values.Length; i++)
            {
                float boundary = bias + i / scale;
                if (boundary <= start || boundary >= end) continue;
                area += (FxBladeData.Curve(values, scale, bias, start) + FxBladeData.Curve(values, scale, bias, boundary)) * (boundary - start) * 0.5f;
                start = boundary;
            }
            area += (FxBladeData.Curve(values, scale, bias, start) + FxBladeData.Curve(values, scale, bias, end)) * (end - start) * 0.5f;
            return area * life;
        }

        // Captured PS 20461, instructions 71-78: not the old linear threshold.
        // Positive edge widths are used by all three s2182 blade layers.
        public static float ShadowDissolve(float noise, float dissolve, float edge)
        {
            if (edge <= 0f) throw new ArgumentOutOfRangeException(nameof(edge));
            float x = Math.Max(0f, Math.Min(1f, ((1f - dissolve) * (1f + edge) - noise) / edge));
            return x * x * (3f - 2f * x);
        }

        public static float RepeatBilinear(float[] pixels,int width,int height,float u,float v)
        {
            float x=(u-(float)Math.Floor(u))*width-.5f;
            float y=(v-(float)Math.Floor(v))*height-.5f;
            int ix=(int)Math.Floor(x),iy=(int)Math.Floor(y);
            float tx=x-ix,ty=y-iy;
            int x0=(ix+width)%width,y0=(iy+height)%height;
            int x1=(x0+1)%width,y1=(y0+1)%height;
            float a=pixels[y0*width+x0],b=pixels[y0*width+x1];
            float c=pixels[y1*width+x0],d=pixels[y1*width+x1];
            return (a+(b-a)*tx)*(1-ty)+(c+(d-c)*tx)*ty;
        }

        public static bool MaterialVisible(float age, float delay, float life)
        {
            return age >= delay && age < delay + life;
        }
    }
}
