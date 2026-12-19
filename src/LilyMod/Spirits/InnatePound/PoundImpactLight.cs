using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // A source-mask glow on the pound mesh only. The room camera and all unrelated materials stay untouched.
    internal static class PoundImpactLight
    {
        const string Root = "assets/poundlight/";
        const string Resource = "LilyMod.Assets.elpoundlight";
        static readonly Dictionary<string, Texture2D> Masks = new Dictionary<string, Texture2D>();
        static AssetBundle bundle;
        static Shader shader;
        static int owners;

        internal static bool Uses(PoundFxLayer l)
        {
            if (l.Columns > 1 || l.Rows > 1) return false; // Never filter across atlas frames.
            if (l.Texture == "t_impact02") return l.Emissive;
            if (!l.Additive) return false;
            return l.Texture == "t_flash02" || l.Texture == "t_impact" || l.Texture == "t_e5070_01" || l.Texture == "t_ballsoft_g";
        }

        internal static bool Acquire()
        {
            if (owners > 0) { ++owners; return true; }
            try
            {
                using (var src = typeof(PoundImpactLight).Assembly.GetManifestResourceStream(Resource))
                using (var buffer = new MemoryStream())
                {
                    if (src == null) throw new InvalidDataException("embedded light bundle missing");
                    src.CopyTo(buffer);
                    bundle = AssetBundle.LoadFromMemory(buffer.ToArray());
                }
                if (bundle == null) throw new InvalidDataException("embedded light bundle unavailable");
                shader = bundle.LoadAsset<Shader>(Root + "elpoundlight.shader");
                if (shader == null || !shader.isSupported) throw new InvalidDataException("impact shader unsupported");
                owners = 1;
                ModLog.Info("Gerrod pound light: " + shader.name + " | color space=" + QualitySettings.activeColorSpace + " | original mask + local halo");
                return true;
            }
            catch (Exception e) { Unload(); ModLog.Warn("Gerrod pound default material: " + e.Message); return false; }
        }

        internal static bool TryCreate(PoundFxLayer l, out Material material)
        {
            material = null;
            try
            {
                if (!Masks.TryGetValue(l.Texture, out var mask))
                    Masks[l.Texture] = mask = bundle.LoadAsset<Texture2D>(Root + l.Texture + ".png");
                if (mask == null) throw new InvalidDataException("missing packed mask: " + l.Texture);
                material = new Material(shader) { name = "EL Pound Light " + l.Texture, mainTexture = mask };
                material.SetFloat("_Body", l.Additive ? 0f : 1f);
                return true;
            }
            catch (Exception e)
            {
                if (material != null) UnityEngine.Object.Destroy(material);
                material = null;
                ModLog.Warn("Gerrod pound local light: " + e.Message);
                return false;
            }
        }

        internal static void Release() { if (owners > 0 && --owners == 0) Unload(); }
        static void Unload()
        {
            Masks.Clear(); shader = null;
            if (bundle != null) bundle.Unload(true);
            bundle = null;
        }
    }
}
