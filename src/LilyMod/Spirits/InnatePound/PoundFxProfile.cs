using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilyMod
{
    // EL supplies the source textures, meshes, emitter curves and notify clocks in
    // PoundFxData. This file adapts the appearance to HK's orthographic camera and
    // non-HDR particle materials, using the original gameplay recording as reference.
    internal static partial class PoundFxData
    {
        static PoundFxData()
        {
            TuneCharge(Charge2);
            TuneCharge(Charge3);
            TunePillar();
            var wave = TuneHeavySparks();
            var impact = Impact(false);
            var hardImpact = Impact(true);
            for (int tier = 0; tier < Landing.Length; tier++)
            {
                var cues = Landing[tier];
                for (int i = 0; i < cues.Length; i++)
                {
                    var cue = cues[i];
                    if (ReferenceEquals(cue.Layers, Flash))
                        // Keep the EL contact point. Give each tier a distinct silhouette at game zoom.
                        cues[i] = GroundCue(cue, tier == 0 ? impact : hardImpact,
                            tier == 0 ? new Vector2(.91f, .91f) : tier == 1 ? new Vector2(1.14f, 1.11f) : new Vector2(1.46f, 1.35f), 3f, true);
                    else if (ReferenceEquals(cue.Layers, Pillar))
                        cues[i] = GroundCue(cue, Pillar, tier == 1 ? new Vector2(1.13f, 1.08f) : new Vector2(1.38f, 1.22f), -2f, true);
                    else if (ReferenceEquals(cue.Layers, HeavySparks))
                        cues[i] = GroundCue(cue, wave, new Vector2(1.27f, 1.20f), 4f, true);
                    else if (ReferenceEquals(cue.Layers, Smoke))
                        cues[i] = GroundCue(cue, Smoke, new Vector2(1.0f, .72f), -3f, false);
                    else if (ReferenceEquals(cue.Layers, Sparks))
                        cues[i] = GroundCue(cue, Sparks, new Vector2(.64f, .52f), 0f, false);
                }
            }
            foreach (var s in Smoke)
            {
                s.ClipToFloor = true;
                s.Duration = .11f;
                s.Rate = 14f;
                s.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .28f, .43f });
                s.GpuAlpha = Ramp(0f, .24f, .34f, .12f, 0f);
            }
            foreach (var s in Sparks) s.ClipToFloor = true;
        }

        static PoundFxCue GroundCue(PoundFxCue source, PoundFxLayer[] layers, Vector2 scale, float height, bool above)
        {
            var offset = source.Offset;
            offset.z = height;
            return new PoundFxCue(source.Time, layers, offset, scale, source.Flip, above);
        }

        static void TuneCharge(PoundFxLayer[] layers)
        {
            foreach (var layer in layers)
            {
                if (layer.IsMesh)
                {
                    // UE used camera dependent ring geometry. Keep its screen-space size
                    // proportional to Lily, with a narrow pink core and a dim red outer lip.
                    bool outer = layer.Size.At(0f, .5f, 0) > 2.1f;
                    float size = layer.Size.At(0f, .5f, 0) * .79f;
                    layer.Size = Vector(size, size, size);
                    layer.Additive = !outer;
                    layer.Color = outer ? Rgb(.44f, .025f, .09f) : Rgb(.65f, .055f, 1f, 1f, .10f, .48f, .92f, .015f, .18f);
                    layer.Alpha = outer ? Ramp(.36f, .48f, .2f, 0f) : Ramp(.92f, .9f, .60f, .17f, 0f);
                }
                else
                {
                    layer.GpuColor = Rgb(1f, .48f, .64f, 1f, .12f, .31f, .7f, .065f, .16f);
                }
            }
        }

        static PoundFxLayer[] Impact(bool heavy)
        {
            var layers = new List<PoundFxLayer>
            {
                Ray(0f, 0f, heavy ? 155f : 133f, heavy ? 313f : 242f, .152f,
                    Rgb(1f, .52f, .20f, 1f, .22f, .045f), Ramp(.56f, 1f, .85f, .34f, 0f)),
                Ray(0f, 0f, heavy ? 57f : 50f, heavy ? 235f : 165f, .103f,
                    Rgb(1f, .91f, .65f, 1f, .61f, .24f), Ramp(.74f, 1f, .92f, .28f, 0f)),
                Ray(-17f, .103f, 87f, 132f, .167f,
                    Rgb(1f, .66f, .30f, 1f, .18f, .045f), Ramp(.40f, .94f, .64f, .20f, 0f)),
                Ray(17f, -.103f, 87f, 132f, .167f,
                    Rgb(1f, .66f, .30f, 1f, .18f, .045f), Ramp(.40f, .94f, .64f, .20f, 0f)),
            };
            if (heavy)
            {
                var violet = Rgb(.84f, .47f, 1f, .65f, .075f, 1f, .51f, .025f, .83f);
                var fade = Ramp(.10f, 1f, .91f, .52f, .24f, 0f);
                layers.Add(Ray(-39f, .134f, 55f, 132f, .228f, violet, fade));
                layers.Add(Ray(33f, -.145f, 47f, 153f, .213f, violet, fade));
                layers.Add(Ray(4f, -.019f, 38f, 181f, .216f, violet, fade));
                layers.Add(Ray(4f, -.019f, 16f, 152f, .124f, Rgb(.91f, .81f, 1f), Ramp(.1f, .88f, .56f, 0f)));
            }
            return layers.ToArray();
        }

        static PoundFxLayer Ray(float x, float turns, float width, float height, float life, FxCurve color, FxCurve alpha)
        {
            return new PoundFxLayer
            {
                Texture = "t_flash02", Additive = true, Emissive = true, ClipToFloor = true,
                Duration = .02f, Loops = 1, Bursts = new[] { new PoundFxBurst(0f, 1) },
                Columns = 1, Rows = 1, Origin = new Vector3(x, 0f, 0f),
                Pivot = new Vector2(0f, -.54f),
                Size = Vector(width, height, 1f), Life = Ramp(life), Rotation = Ramp(turns),
                SizeOverLife = new FxCurve(2, 2, 0, 2f, 0f, new[] { .84f, .88f, 1f, 1.08f, 1.16f, 1.26f }),
                Color = color, Alpha = alpha,
            };
        }

        static void TunePillar()
        {
            int side = 0;
            foreach (var layer in Pillar)
            {
                layer.ClipToFloor = true;
                switch (layer.Texture)
                {
                    case "t_e5070_01":
                        layer.SourceMesh = PoundSourceMesh.Helix;
                        layer.Additive = true;
                        layer.Emissive = true;
                        // The recording has a fast ground ring: it is still visible at
                        // about 0.35 s after contact, then gives way to sparks and chips.
                        layer.Duration = .12f;
                        layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .25f, .38f });
                        layer.Color = Rgb(1f, .115f, .05f, 1f, .16f, .065f, .72f, .037f, .025f, .36f, .012f, .013f);
                        layer.Alpha = Ramp(.26f, .96f, .61f, .17f, 0f);
                        layer.Velocity = Range(0f, 0f, 4f, 0f, 0f, 25f);
                        break;
                    case "t_smoke64_a":
                        // A short, low dust puff replaces the original long UE emitter tail.
                        layer.Duration = .10f;
                        layer.Rate = 54f;
                        layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .24f, .40f });
                        layer.GpuColor = Rgb(.48f, .46f, .45f, .31f, .31f, .33f, .24f, .24f, .26f);
                        layer.GpuAlpha = Ramp(0f, .25f, .34f, .12f, 0f);
                        break;
                    case "t_impact":
                        var angle = (side & 1) == 0 ? .075f : -.075f;
                        if (side >= 2) angle *= 1.9f;
                        layer.GrayIntensity = false;
                        layer.Additive = true;
                        layer.Emissive = true;
                        layer.GpuColor = Rgb(1f, .47f, .14f, 1f, .17f, .045f, .68f, .052f, .027f);
                        layer.GpuAlpha = Ramp(.28f, .95f, .76f, .30f, .06f, 0f);
                        layer.Rotation = Ramp(angle);
                        layer.Location = Vector((side & 1) == 0 ? -31f : 31f, 0f, 3f);
                        layer.Velocity = Vector((side & 1) == 0 ? -54f : 54f, 0f, 0f);
                        layer.Size = side < 2 ? Vector(76f, 139f, 1f) : Vector(83f, 98f, 1f);
                        layer.SizeOverLife = new FxCurve(2, 2, 0, 1f, 0f, new[] { .83f, .91f, .98f, 1.16f });
                        side++;
                        break;
                    case "radial":
                        layer.GpuColor = Rgb(.85f, .44f, 1f, .78f, .14f, 1f, .48f, .028f, .82f);
                        layer.GpuAlpha = Ramp(.82f, .97f, .58f, .27f, 0f);
                        layer.SphereCenter = Vector(0f, 0f, 1f);
                        layer.Rate = 75f;
                        break;
                    case "t_hahen_g":
                        // Keep the short flight and gravity of earth chips; replace the EL
                        // light curves that the HK material cannot display as tiny bloom.
                        if (layer.Rate > 140f)
                        {
                            layer.Texture = "t_ballsoft_g";
                            layer.Additive = true;
                            layer.Emissive = true;
                            layer.Rate = 86f;
                            layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .39f, .64f });
                            layer.Size = Range(8f, 8f, 1f, 14f, 14f, 1f);
                            layer.Velocity = Range(-290f, 0f, 65f, 290f, 0f, 340f);
                            layer.Location = Range(-94f, 0f, 12f, 94f, 0f, 39f);
                            layer.GpuColor = Rgb(.98f, .59f, 1f, .78f, .25f, 1f);
                            layer.GpuAlpha = Ramp(.94f, .9f, .49f, .18f, 0f);
                        }
                        break;
                }
            }
        }

        static PoundFxLayer[] TuneHeavySparks()
        {
            var layers = new List<PoundFxLayer>();
            foreach (var layer in HeavySparks)
            {
                // The high-tier warm core already uses the same source flash shape.
                if (layer.Texture == "t_flash02") continue;
                layer.ClipToFloor = true;
                if (layer.Texture == "t_impact02")
                {
                    layer.SourceMesh = PoundSourceMesh.ImpactPlane;
                    layer.Emissive = true;
                    // Retain a translucent body (rather than additive-only light) so the
                    // high fall's travelling waves also read against pale scenery.
                    layer.Color = Rgb(1f, .72f, .32f, 1f, .42f, .11f, 1f, .18f, .06f, .76f, .055f, .032f);
                    layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .28f, .39f });
                    layer.Size = Range(.58f, 1.20f, .85f, .68f, 1.42f, .95f);
                    layer.SizeOverLife = new FxCurve(3, 3, 0, 4f, 0f, new[] {
                        .74f, .74f, .82f, .84f, .84f, .91f, .94f, .94f, .98f,
                        1.02f, 1.02f, 1.02f, 1.05f, 1.05f, 1.05f
                    });
                    layer.Alpha = Ramp(.90f, 1f, .90f, .59f, .20f, 0f);
                    bool right = layer.Rotation == null;
                    var direction = right ? 1f : -1f;
                    layer.Location = new FxCurve(3, 3, 0, 5f, 0f,
                        new[] { direction * 16f, 0f, 0f, direction * 260f, 0f, 5f });
                    layer.Velocity = Range(direction * 96f, 0f, 5f, direction * 136f, 0f, 13f);
                }
                else if (layer.Texture == "disc")
                {
                    layer.Texture = "t_ballsoft_g";
                    layer.Additive = true;
                    layer.Delay = .096f;
                    layer.Duration = .16f;
                    layer.Rate = 72f;
                    layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .30f, .45f });
                    layer.Size = Range(5f, 5f, 1f, 8f, 9f, 1f);
                    layer.Velocity = Range(-105f, 0f, 90f, 105f, 0f, 220f);
                    layer.GpuColor = Rgb(1f, .88f, .64f, 1f, .43f, .18f, .99f, .15f, .055f);
                    layer.GpuAlpha = Ramp(.92f, 1f, .62f, .41f, .17f, 0f);
                    layer.SphereRadius = Ramp(78f);
                }
                else if (layer.Texture == "t_smoke64_a")
                {
                    layer.Duration = .12f;
                    layer.Rate = 15f;
                    layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .28f, .44f });
                    layer.GpuColor = Rgb(.42f, .39f, .37f, .26f, .26f, .28f);
                    layer.GpuAlpha = Ramp(0f, .31f, .34f, .10f, 0f);
                }
                else if (layer.Texture == "t_hahen_g")
                {
                    layer.Duration = .15f;
                    layer.Rate = 82f;
                    layer.Life = new FxCurve(1, 2, 1, 0f, 0f, new[] { .42f, .62f });
                }
                layers.Add(layer);
            }
            return layers.ToArray();
        }

        static FxCurve Ramp(params float[] values) => new FxCurve(1, 1, 0, values.Length - 1, 0f, values);
        static FxCurve Rgb(params float[] values) => new FxCurve(3, 3, 0, values.Length / 3 - 1, 0f, values);
        static FxCurve Vector(float x, float y, float z) => Rgb(x, y, z);
        static FxCurve Range(float ax, float ay, float az, float bx, float by, float bz) =>
            new FxCurve(3, 6, 3, 0f, 0f, new[] { ax, ay, az, bx, by, bz });
    }
}
