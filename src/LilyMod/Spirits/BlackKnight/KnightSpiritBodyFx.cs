using System;
using System.IO;
using UnityEngine;
namespace LilyMod
{
    // Only owns the temporary material. Normal poses use the exact renderer material that preceded the transition.
    internal sealed class KnightSpiritBodyFx : IDisposable
    {
        const float Duration = .5f;
        static readonly int Filter = Shader.PropertyToID("_SpiritFilterAlpha"), Dissolve = Shader.PropertyToID("_DissolveValue"), Retiring = Shader.PropertyToID("_Retiring"), ObjectBounds = Shader.PropertyToID("_ObjectBounds");
        static AssetBundle bundle;
        static Shader shader;
        static Texture2D sourceFilter, sourceFlow, sourceCloud;
        static bool attempted;
        readonly MeshRenderer renderer;
        Material original, effect;
        int phase; // 0 = host, 1 = appear, 2 = retire
        float age, weight;
        internal KnightSpiritBodyFx(MeshRenderer owner) { renderer = owner; }
        internal bool HandlesDissolve => phase == 2 && effect != null && renderer != null && renderer.sharedMaterial == effect;
        internal static void Warm() => ResourcesReady();
        internal static void ReleaseResources()
        {
            // Called after the owning actor resets the transient material. It also permits a clean retry on the next plugin load.
            var owned = bundle; bundle = null; shader = null;
            sourceFilter = null; sourceFlow = null; sourceCloud = null; attempted = false;
            if (owned != null) owned.Unload(true);
        }
        static bool ResourcesReady()
        {
            if (attempted) return shader != null && sourceFilter != null && sourceFlow != null && sourceCloud != null;
            attempted = true;
            try
            {
                using (var src = typeof(KnightSpiritBodyFx).Assembly.GetManifestResourceStream("LilyMod.elknightspiritbody"))
                using (var bytes = new MemoryStream())
                {
                    if (src == null) throw new InvalidDataException("embedded body transition not found");
                    src.CopyTo(bytes); bundle = AssetBundle.LoadFromMemory(bytes.ToArray());
                }
                if (bundle == null) throw new InvalidDataException("cannot read knight body transition");
                const string root = "assets/spiritbody/";
                shader = bundle.LoadAsset<Shader>(root + "knightspiritbody.shader");
                sourceFilter = bundle.LoadAsset<Texture2D>(root + "t_01noise01_g.png");
                sourceFlow = bundle.LoadAsset<Texture2D>(root + "t_flowmap.png");
                sourceCloud = bundle.LoadAsset<Texture2D>(root + "t_noise_cloud.png");
                if (shader == null || !shader.isSupported || !sourceFilter || !sourceFlow || !sourceCloud) throw new InvalidDataException("shader or cooked masks unsupported");
                return true;
            }
            catch (Exception e) { shader = null; if (bundle != null) bundle.Unload(true); bundle = null; ModLog.Warn("Knight body transition using original material: " + e.Message); return false; }
        }
        bool Bind()
        {
            if (renderer == null || !ResourcesReady()) return false;
            if (effect != null && renderer.sharedMaterial == effect) return true;
            original = renderer.sharedMaterial;
            if (original == null || original.mainTexture == null) return false;
            if (effect == null) { effect = new Material(shader) { name = "Knight appearance / soft retirement" }; effect.SetTexture("_FilterNoise", sourceFilter); effect.SetTexture("_Flow", sourceFlow); effect.SetTexture("_DissolveNoise", sourceCloud); }
            effect.mainTexture = original.mainTexture; effect.mainTextureScale = original.mainTextureScale; effect.mainTextureOffset = original.mainTextureOffset;
            effect.color = original.HasProperty("_Color") ? original.color : Color.white;
            effect.renderQueue = original.renderQueue; renderer.sharedMaterial = effect; return true;
        }
        // UE's RichCurve: two unweighted cubic keys at 0 and .5s with the exported endpoint tangents.
        internal static float AppearanceWeight(float seconds)
        {
            float u = Mathf.Clamp01(seconds / Duration), u2 = u * u, u3 = u2 * u;
            float value = (-2f * u3 + 3f * u2) + (u3 - 2f * u2 + u) * (Duration * 3.8875914f) + (u3 - u2) * (Duration * .072719164f);
            return 1f - Mathf.Clamp01(value);
        }
        internal void Strike(bool appearing)
        {
            if (!appearing) { if (phase == 2) Reset(); return; }
            if (!Bind()) return;
            phase = 1; age = 0f; weight = 1f; Apply();
        }
        internal void Retire()
        {
            if (phase == 2 || !Bind()) return;
            // Source stops FadeIn in place, then drives DissolveValue and renderer RGB from independent FadeOut track.
            phase = 2; age = 0f; Apply();
        }
        internal void Tick(float seconds)
        {
            if (phase == 0) return;
            if (renderer == null || effect == null || renderer.sharedMaterial != effect) { Reset(); return; }
            age = Mathf.Min(Duration, age + Mathf.Max(0f, seconds));
            if (phase == 1) { weight = AppearanceWeight(age); if (age >= Duration) { Reset(); return; } }
            Apply();
        }
        void Apply()
        {
            effect.SetFloat(Filter, weight); effect.SetFloat(Dissolve, phase == 2 ? age / Duration : 0f); effect.SetFloat(Retiring, phase == 2 ? 1f : 0f);
            Bounds b = renderer.localBounds;
            effect.SetVector(ObjectBounds, new Vector4(b.min.x, b.min.y, 1f / Mathf.Max(b.size.x, .001f), 1f / Mathf.Max(b.size.y, .001f)));
        }
        internal void Reset()
        {
            if (renderer != null && effect != null && renderer.sharedMaterial == effect) renderer.sharedMaterial = original;
            original = null; age = weight = 0f; phase = 0;
        }
        public void Dispose() { Reset(); if (effect != null) UnityEngine.Object.Destroy(effect); effect = null; }
    }
}
