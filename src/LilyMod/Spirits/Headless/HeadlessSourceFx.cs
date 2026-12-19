using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LilyMod
{
    internal static class HeadlessSourceFx
    {
        static NewSpiritCascade.Library library;
        static AssetBundle bundle;
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>();
        static readonly HashSet<string> systems = new HashSet<string>
        {
            "PS_S2002_A_Lv3_01", "PS_S2002_A_Lv3_02", "PS_S2002_Move", "PS_S2002_MoveAir"
        };
        static readonly HashSet<string> slashMaterials = new HashSet<string>
        {
            "MI_Sword02", "MI_Sword05", "MI_Slash01"
        };

        internal static void Warm()
        {
            if (library != null) return;
            var data = JObject.Parse(File.ReadAllText(Path.Combine(NewSpiritMaterial.Root, "spirits-fx.json")));
            var selected = new JArray(data["systems"].Where(s => systems.Contains((string)s["name"])).Select(s => s.DeepClone()));
            if (selected.Count != systems.Count) throw new InvalidDataException("Headless source effects missing");
            foreach (var emitter in selected.SelectMany(s => s["emitters"]))
            {
                string key = (string)emitter["required"]["material"];
                if (slashMaterials.Contains(key)) emitter["required"]["material"] = "Headless_" + key;
            }
            var next = new NewSpiritCascade.Library(new JObject { ["version"] = 1, ["systems"] = selected }.ToString());
            next.Warm(Material);
            library = next;
        }

        internal static NewSpiritCascade Create(string name, CrowFxPose pose, int layer, int order, float late)
        {
            Warm();
            return library.Create(name, pose, layer, order, late, Material);
        }

        static Material Material(string key)
        {
            if (!key.StartsWith("Headless_", StringComparison.Ordinal)) return NewSpiritMaterial.Get(key);
            if (materials.TryGetValue(key, out var found)) return found;
            if (bundle == null)
            {
                using (var stream = typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.elheadlessglow"))
                {
                    if (stream == null) throw new InvalidDataException("elheadlessglow");
                    using (var bytes = new MemoryStream())
                    {
                        stream.CopyTo(bytes);
                        bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                    }
                }
            }
            var shader = bundle.LoadAsset<Shader>("Assets/ELHeadlessGlow.shader");
            if (shader == null || !shader.isSupported) throw new InvalidDataException("Headless glow shader unavailable");
            var source = NewSpiritMaterial.Get(key.Substring(9));
            var material = new Material(shader) { name = key };
            material.mainTexture = source.mainTexture;
            material.SetTexture("_DissolveTex", source.GetTexture("_DissolveTex"));
            material.SetVector("_EdgeColor", source.GetVector("_EdgeColor"));
            material.SetFloat("_MaskRotation", source.HasProperty("_MaskRotation") ? source.GetFloat("_MaskRotation") : 0);
            materials.Add(key, material);
            return material;
        }

        internal static void Release()
        {
            foreach (var material in materials.Values)
                if (material != null) UnityEngine.Object.Destroy(material);
            materials.Clear();
            library = null;
            if (bundle != null) bundle.Unload(false);
            bundle = null;
        }
    }
}
