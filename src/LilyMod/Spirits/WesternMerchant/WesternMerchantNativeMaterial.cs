using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json;
using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod
{
    // Crow-only material transport. The equations are recovered from the shipped
    // D3D11 ShaderMaps; the host scene pipeline limitations remain explicit.
    internal static class WesternMerchantNativeMaterial
    {
        internal const string EmbeddedBundleName = "LilyMod.Assets.elcrownative";
        internal const string ShaderAssetName = "Assets/ELCrowNative.shader";
        internal static string ResourceRoot = Path.GetDirectoryName(typeof(WesternMerchantNativeMaterial).Assembly.Location);
        internal static Shader TestShader;
        internal static string TestBundlePath;
        internal static bool UseSceneDepth;
        internal static float SourceUnitsPerWorldUnit = 1f / .021f;
        internal const string SourceParityLimitations =
            "Crow pixel kernels and MI overrides recovered from original cooked D3D11 ShaderMaps. " +
            "UE fog/pre-exposure, scene bloom/tone mapping, and host depth availability are separate scene-pipeline parity limits. " +
            "Texture CDO sRGB/address/group defaults and originalpak group filters are recovered; " +
            "effective runtime sampler overrides remain uncaptured; requested World anisotropy8 follows the saved source quality setting.";

        static AssetBundle bundle;
        static Shader shader;
        static Manifest manifest;
        static readonly Dictionary<string, Material> materials = new Dictionary<string, Material>(StringComparer.Ordinal);
        static readonly Dictionary<string, Texture2D> textures = new Dictionary<string, Texture2D>(StringComparer.Ordinal);
        static string FxRoot => Path.Combine(ResourceRoot, "skin", "crow", "fx");

        [Serializable] sealed class Manifest
        {
            public int schemaVersion;
            public MaterialSpec[] materials;
            public TextureSpec[] textures;
        }
        [Serializable] sealed class MaterialSpec
        {
            public string key, parent, blend, mainTexture, noiseTexture, dissolveTexture;
            public int mode;
            public bool twoSided;
            public float depthFade, emissiveStrength, density;
            public float[] baseColor, outlineColor, edgeColor, radial, radialNoise, radialNoiseScale, mask;
        }
        [Serializable] sealed class TextureSpec
        {
            public string key, file, format, sha256;
            public int width, height, mipCount, anisoLevel;
            public bool sRGB;
            public string filter, wrapU, wrapV;
        }

        static void EnsureManifest()
        {
            if (manifest != null) return;
            var path = Path.Combine(FxRoot, "materials.json");
            var parsed = JsonConvert.DeserializeObject<Manifest>(File.ReadAllText(path));
            if (parsed == null || parsed.schemaVersion != 1 || parsed.materials == null || parsed.textures == null)
                throw new InvalidDataException("Crow native material manifest invalid: " + path);
            manifest = parsed;
        }

        static Shader LoadShader()
        {
            if (TestShader != null) return TestShader;
            if (shader != null) return shader;
            if (bundle == null)
            {
                if (!string.IsNullOrEmpty(TestBundlePath)) bundle = AssetBundle.LoadFromFile(TestBundlePath);
                else
                {
                    using (var stream = typeof(WesternMerchantNativeMaterial).Assembly.GetManifestResourceStream(EmbeddedBundleName))
                    {
                        if (stream == null) throw new FileNotFoundException("Crow shader bundle resource missing: " + EmbeddedBundleName);
                        using (var ms = new MemoryStream()) { stream.CopyTo(ms); bundle = AssetBundle.LoadFromMemory(ms.ToArray()); }
                    }
                }
            }
            if (bundle == null) throw new InvalidDataException("Crow shader bundle could not load");
            shader = bundle.LoadAsset<Shader>(ShaderAssetName);
            if (shader == null || !shader.isSupported) throw new InvalidOperationException("Crow native shader missing/unsupported");
            return shader;
        }

        // The same Crow-only bundle owns native kernels and its host display shaders.
        internal static T LoadAsset<T>(string assetName) where T : UnityEngine.Object
        {
            LoadShader();
            if (bundle == null) throw new InvalidOperationException("Crow bundle is not loaded");
            var result = bundle.LoadAsset<T>(assetName);
            if (result == null) throw new InvalidDataException("Crow bundle asset missing: " + assetName);
            return result;
        }

        static Texture2D Texture(string key)
        {
            if (string.IsNullOrEmpty(key)) return Texture2D.whiteTexture;
            if (textures.TryGetValue(key, out var cached)) return cached;
            TextureSpec spec = null;
            foreach (var entry in manifest.textures) if (entry.key == key) { spec = entry; break; }
            if (spec == null) throw new InvalidDataException("Crow texture not declared: " + key);
            var path = Path.GetFullPath(Path.Combine(FxRoot, spec.file));
            if (!path.StartsWith(Path.GetFullPath(FxRoot) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("Crow texture path escaped its asset directory");
            var bytes = File.ReadAllBytes(path);
            using (var hash = System.Security.Cryptography.SHA256.Create())
            {
                var actual = BitConverter.ToString(hash.ComputeHash(bytes)).Replace("-", "");
                if (!actual.Equals(spec.sha256, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("Crow texture hash mismatch: " + key);
            }
            TextureFormat format;
            if (spec.format == "PF_G8") format = TextureFormat.R8;
            else if (spec.format == "PF_DXT5") format = TextureFormat.DXT5;
            else if (spec.format == "PF_BC5") format = TextureFormat.BC5;
            else throw new NotSupportedException("Crow native texture format: " + spec.format);
            var tex = new Texture2D(spec.width, spec.height, format, spec.mipCount, !spec.sRGB);
            try
            {
                tex.name = "CrowOriginal-" + key;
                tex.LoadRawTextureData(bytes);
                tex.wrapModeU = spec.wrapU == "Clamp" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                tex.wrapModeV = spec.wrapV == "Clamp" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
                tex.filterMode = spec.filter == "Point" ? FilterMode.Point : spec.filter == "Bilinear" ? FilterMode.Bilinear : FilterMode.Trilinear;
                tex.anisoLevel = Mathf.Clamp(spec.anisoLevel, 1, 16);
                tex.Apply(false, true); // Never regenerate or discard original cooked mip levels.
                textures.Add(key, tex); return tex;
            }
            catch { Dispose(tex); throw; }
        }

        static Vector4 V(float[] a, Vector4 fallback) => a != null && a.Length >= 4 ? new Vector4(a[0], a[1], a[2], a[3]) : fallback;

        internal static Material Get(string materialKey)
        {
            if (materials.TryGetValue(materialKey, out var cached)) return cached;
            EnsureManifest();
            MaterialSpec spec = null;
            foreach (var entry in manifest.materials) if (entry.key == materialKey) { spec = entry; break; }
            if (spec == null) throw new InvalidDataException("Crow original material not declared: " + materialKey);
            var material = new Material(LoadShader()) { name = "CrowOriginal-" + spec.key };
            try
            {
                material.SetFloat("_Mode", spec.mode);
                material.SetInt("_SrcBlend", spec.blend == "BLEND_Additive" ? (int)BlendMode.One : (int)BlendMode.SrcAlpha);
                material.SetInt("_DstBlend", spec.blend == "BLEND_Additive" ? (int)BlendMode.One : (int)BlendMode.OneMinusSrcAlpha);
                material.SetFloat("_IsAdditive", spec.blend == "BLEND_Additive" ? 1 : 0);
                material.SetInt("_Cull", (int)(spec.twoSided ? CullMode.Off : CullMode.Back));
                material.SetTexture("_MainTex", Texture(spec.mainTexture));
                material.SetTexture("_NoiseTex", Texture(spec.noiseTexture));
                material.SetTexture("_DissolveTex", Texture(spec.dissolveTexture));
                material.SetVector("_BaseColor", V(spec.baseColor, Vector4.one));
                material.SetVector("_OutlineColor", V(spec.outlineColor, Vector4.one));
                material.SetVector("_EdgeColor", V(spec.edgeColor, Vector4.one));
                material.SetVector("_Radial", V(spec.radial, new Vector4(0, 0, 1, 1)));
                material.SetVector("_RadialNoise", V(spec.radialNoise, Vector4.zero));
                material.SetVector("_RadialNoiseScale", V(spec.radialNoiseScale, Vector4.one));
                material.SetVector("_Mask", V(spec.mask, new Vector4(1, 1, 1, 1)));
                material.SetFloat("_DepthFade", spec.depthFade);
                material.SetFloat("_EmissiveStrength", spec.emissiveStrength);
                material.SetFloat("_Density", spec.density);
                material.SetFloat("_UseSceneDepth", UseSceneDepth ? 1 : 0);
                material.SetFloat("_SourceUnitsPerWorldUnit", SourceUnitsPerWorldUnit);
                materials.Add(materialKey, material); return material;
            }
            catch { Dispose(material); throw; }
        }

        internal static void Warm()
        {
            EnsureManifest();
            foreach (var entry in manifest.materials) Get(entry.key);
        }

        static void Dispose(UnityEngine.Object obj)
        {
            if (obj == null) return;
            if (Application.isPlaying) UnityEngine.Object.Destroy(obj); else UnityEngine.Object.DestroyImmediate(obj);
        }
        internal static void Release()
        {
            foreach (var material in materials.Values) Dispose(material);
            foreach (var texture in textures.Values) Dispose(texture);
            materials.Clear(); textures.Clear(); manifest = null; shader = null;
            if (bundle != null) bundle.Unload(false); bundle = null;
        }
    }
}
