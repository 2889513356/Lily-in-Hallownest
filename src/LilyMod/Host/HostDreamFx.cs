using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod
{
    // A white dream-nail gesture attached to Lily's actual palm. This class owns
    // renderers only: the original Hitbox, FSM, colliders and dream gate stay in
    // their native hierarchy and retain all of their original transforms.
    internal sealed class HostDreamFx : IDisposable
    {
        const float ReleaseLife = .32f;
        const float NativeSlashOpacity = .65f;
        static readonly Vector3 NativeBladePivot = new Vector3(0f, .70f, 0f);
        readonly Transform owner;
        readonly MeshRenderer skin;
        readonly List<Layer> layers = new List<Layer>(4);
        readonly Dictionary<Renderer, bool> hidden = new Dictionary<Renderer, bool>();
        static readonly Dictionary<int, WhiteAtlas> whiteAtlases = new Dictionary<int, WhiteAtlas>();
        readonly List<Vector3> nativeVertices = new List<Vector3>(16);
        readonly List<Vector2> nativeUvs = new List<Vector2>(16);
        readonly List<Color> nativeColors = new List<Color>(16);
        readonly List<int> nativeTriangles = new List<int>(24);
        GameObject root;
        Layer soft, body, edge, motes, nativeRelease;
        Material material, nativeMaterial;
        WhiteAtlas whiteAtlas;
        HostActionPhase previousPhase;
        float releaseAt = float.NegativeInfinity, releaseFacing = 1f, previousActionAge;
        Vector3 releaseAnchor;
        bool ready, disposed, releaseActive;
        Transform nativeSlash;
        MeshFilter nativeFilter;
        MeshRenderer nativeRenderer;
        Component nativeAnimator;
        PropertyInfo nativeCurrentClip;
        bool nativeFailed, nativeLogged;
        float nativeRetryAt;

        internal bool Ready => ready && !disposed;
        internal int ReleaseCount { get; private set; }
        internal Vector3 LastReleaseAnchor => releaseAnchor;
        internal int SuppressedNativeRenderers => hidden.Count;
        internal int LiveMotes { get; private set; }
        internal bool NativeReleaseReady => nativeRelease != null && whiteAtlas != null && !nativeFailed;
        internal int NativeFrameCopies { get; private set; }
        internal int NativeVertexCount { get; private set; }
        internal string NativeClipName { get; private set; } = "";

        sealed class WhiteAtlas
        {
            internal int Key, References;
            internal Texture2D Texture;
        }

        sealed class Layer
        {
            internal GameObject Object;
            internal Mesh Mesh;
            internal MeshRenderer Renderer;
            internal readonly List<Vector3> Vertices = new List<Vector3>(2048);
            internal readonly List<Color> Colors = new List<Color>(2048);
            internal readonly List<Vector2> Uvs = new List<Vector2>(16);
            internal readonly List<int> Indices = new List<int>(4096);
            internal void Clear() { Vertices.Clear(); Colors.Clear(); Uvs.Clear(); Indices.Clear(); }
            internal void Upload()
            {
                Mesh.Clear();
                if (Vertices.Count == 0) { Renderer.enabled = false; return; }
                Mesh.SetVertices(Vertices); Mesh.SetColors(Colors);
                if (Uvs.Count == Vertices.Count) Mesh.SetUVs(0, Uvs);
                Mesh.SetTriangles(Indices, 0); Mesh.RecalculateBounds();
                Renderer.enabled = true;
            }
        }

        internal HostDreamFx(Transform owner, MeshRenderer skinRenderer)
        {
            this.owner = owner; skin = skinRenderer;
            try
            {
                if (!owner || !skin) return;
                var shader = Shader.Find("Sprites/Default");
                if (!shader || !shader.isSupported) throw new InvalidOperationException("white sprite shader unavailable");
                // Gathering uses a white texture. Native Slash uses a private
                // luminance-to-alpha atlas, so its pink/blue RGB cannot tint it.
                material = new Material(shader) { name = "HostDreamFx pure white", mainTexture = Texture2D.whiteTexture, renderQueue = 3000 };
                if (material.HasProperty("_Color")) material.SetColor("_Color", Color.white);
                root = new GameObject("HostDreamFx");
                root.layer = skin.gameObject.layer;
                // Geometry is submitted in world space. Do not parent it to the
                // Hero's mirrored/scaled transform: released light must not flip.
                // Hero persists across room changes; this unparented visual has
                // the same lifetime and is explicitly released with its owner.
                if (Application.isPlaying) UnityEngine.Object.DontDestroyOnLoad(root);
                soft = MakeLayer("Diffusion"); body = MakeLayer("Crescent");
                edge = MakeLayer("FineEdge"); motes = MakeLayer("WhiteMotes");
                nativeRelease = MakeLayer("NativeSlash");
                nativeMaterial = new Material(material) { name = "HostDreamFx native silhouette white alpha" };
                nativeRelease.Renderer.sharedMaterial = nativeMaterial;
                ready = true; Reset();
                ModLog.Info("Host dream FX ready: pure white palm gathering; native Slash mesh/UV sequence copied to palm with white alpha atlas; native Hitbox unchanged");
            }
            catch (Exception e)
            {
                Dispose();
                ModLog.Warn("Host dream FX unavailable: " + e.Message);
            }
        }

        Layer MakeLayer(string name)
        {
            var layer = new Layer { Object = new GameObject("HostDreamFx-" + name), Mesh = new Mesh { name = "HostDreamFx-" + name } };
            layer.Object.layer = skin.gameObject.layer;
            layer.Object.transform.SetParent(root.transform, false);
            layer.Mesh.MarkDynamic();
            layer.Object.AddComponent<MeshFilter>().sharedMesh = layer.Mesh;
            layer.Renderer = layer.Object.AddComponent<MeshRenderer>();
            layer.Renderer.sharedMaterial = material;
            layer.Renderer.shadowCastingMode = ShadowCastingMode.Off;
            layer.Renderer.receiveShadows = false; layer.Renderer.enabled = false;
            layers.Add(layer); return layer;
        }

        internal void Tick(HostActionPhase phase, float phaseAge, float phaseProgress, float actionAge, Vector3 hand, float facing)
        {
            if (!Ready) return;
            if (!owner || !skin || !Finite(hand.x) || !Finite(hand.y)) { Reset(); return; }
            bool dream = phase >= HostActionPhase.DreamWindup && phase <= HostActionPhase.DreamCancel;
            float now = Time.time, age = Safe(phaseAge), p = Mathf.Clamp01(Safe(phaseProgress));
            facing = facing < 0f ? -1f : 1f;
            if (dream) HideNative(); else RestoreNative();
            if (dream && actionAge + .001f < previousActionAge) releaseActive = false;
            previousActionAge = dream ? Safe(actionAge) : 0f;
            foreach (var layer in layers)
            {
                layer.Clear(); layer.Object.layer = skin.gameObject.layer;
                // Keep the same scene ordering as Lily. Small Z offsets place
                // light in front without jumping over foreground scenery.
                layer.Renderer.sortingLayerID = skin.sortingLayerID;
                layer.Renderer.sortingOrder = skin.sortingOrder;
            }
            LiveMotes = 0;
            hand.z = skin.bounds.center.z - .004f;
            if (phase == HostActionPhase.DreamWindup || phase == HostActionPhase.DreamHold || phase == HostActionPhase.DreamAntic)
            {
                releaseActive = false;
                float charge = phase == HostActionPhase.DreamWindup ? Smooth(p) : 1f;
                float antic = phase == HostActionPhase.DreamAntic ? p : 0f;
                DrawGather(hand, facing, charge, Safe(actionAge), antic);
            }
            if (phase == HostActionPhase.DreamRelease && previousPhase != HostActionPhase.DreamRelease)
            {
                releaseAnchor = hand; releaseFacing = facing; releaseAt = now - Mathf.Min(age, ReleaseLife);
                releaseActive = true; ReleaseCount++;
            }
            if (phase == HostActionPhase.DreamRelease || phase == HostActionPhase.DreamRecover)
                DrawNativeRelease(hand, facing);
            if (phase == HostActionPhase.DreamCancel)
            {
                releaseActive = false;
                float fade = 1f - Smooth(p);
                if (fade > .001f)
                {
                    Glow(soft, hand, .25f * fade, .17f * fade, .28f * fade);
                    Star(edge, hand, .13f * fade, .07f * fade, .7f * fade);
                }
            }
            if (releaseActive)
            {
                float t = Mathf.Max(0f, now - releaseAt);
                if (t < ReleaseLife) DrawReleaseMotes(releaseAnchor, releaseFacing, t);
                else releaseActive = false;
            }
            foreach (var layer in layers) layer.Upload();
            previousPhase = phase;
        }

        void DrawGather(Vector3 hand, float facing, float charge, float age, float antic)
        {
            float breath = .94f + .06f * Mathf.Sin(age * 8f);
            float intensity = (.22f + .78f * charge) * breath;
            Vector3 center = hand + new Vector3(.035f * facing, 0f, 0f);
            Glow(soft, center, .16f + .10f * charge + .035f * antic, .12f + .075f * charge, .29f * intensity);
            Glow(body, center, .028f + .023f * charge, .027f + .020f * charge, .86f * intensity);
            Star(edge, center, (.09f + .095f * charge) * (1f - .22f * antic), .07f + .035f * charge, .94f * intensity);
            // Long, very fine horizontal glint; the palm remains visible around it.
            Diamond(edge, center, new Vector2(.24f + .13f * charge, 0f), new Vector2(0f, .009f + .004f * charge), .62f * intensity);
            if (charge > .15f)
            {
                float ringAlpha = .15f * Smooth((charge - .15f) / .85f);
                Ring(body, center, .15f + .035f * charge, .105f + .025f * charge, .007f, ringAlpha, age * 35f, 26f, 312f);
                Ring(edge, center, .21f + .025f * charge, .15f + .02f * charge, .004f, ringAlpha * .65f, -age * 23f, 67f, 245f);
            }
            // Deterministic seed spacing gives gentle inward drift rather than
            // noisy orbiting dots or a large light ball covering Lily's face.
            for (int i = 0; i < 7; i++)
            {
                float q = Mathf.Repeat(age * (.68f + i * .023f) + i * .142857f, 1f);
                float angle = i * 2.399963f + .25f * Mathf.Sin(age * 1.8f + i);
                float r = .10f + .38f * (1f - q);
                var at = center + new Vector3(Mathf.Cos(angle) * r * facing, Mathf.Sin(angle) * r * .72f, -.001f);
                float a = Mathf.Sin(q * Mathf.PI) * charge * .68f;
                float size = .014f + .010f * (i % 3) * .5f;
                Glow(soft, at, size * 3.3f, size * 3.3f, a * .16f);
                Diamond(motes, at, new Vector2(size * .65f, 0f), new Vector2(0f, size * 1.45f), a);
                LiveMotes++;
            }
        }

        void DrawReleaseMotes(Vector3 hand, float facing, float t)
        {
            float q = Mathf.Clamp01(t / ReleaseLife);
            float opening = Smooth(Mathf.Clamp01(t / .075f));
            float fade = (1f - Smooth(Mathf.Clamp01((t - .075f) / .245f)));
            float length = Mathf.Lerp(1.8f, 3.20f, opening);
            float height = Mathf.Lerp(.46f, .83f, opening);
            Glow(soft, hand, .28f, .22f, .34f * fade * (1f - q));
            Star(edge, hand, .14f * (1f - q), .09f * (1f - q), .9f * fade);
            for (int i = 0; i < 13; i++)
            {
                float seed = Frac(Mathf.Sin((i + 1) * 17.231f) * 1753.873f);
                float seed2 = Frac(Mathf.Sin((i + 3) * 9.719f) * 821.327f);
                float s = .12f + .84f * seed;
                float direction = i % 2 == 0 ? 1f : -1f;
                float y = direction * (height * Mathf.Sin(s * Mathf.PI) * (.45f + seed2 * .5f) + t * (.18f + seed2 * .45f));
                var at = hand + new Vector3((s * length + t * (.6f + seed2)) * facing, y - .12f * t, -.003f);
                float a = fade * Mathf.Sin(Mathf.Clamp01(q * 2f + seed * .15f) * Mathf.PI * .5f) * (.40f + .42f * seed2);
                float size = .012f + .013f * seed2;
                Glow(soft, at, size * 3.3f, size * 3.3f, a * .15f);
                Diamond(motes, at, new Vector2(size * .62f, 0f), new Vector2(0f, size * (1.2f + seed2)), a);
                LiveMotes++;
            }
        }

        void DrawNativeRelease(Vector3 hand, float facing)
        {
            if (!BindNative() || nativeFailed || !nativeSlash.gameObject.activeInHierarchy || !nativeRenderer.enabled) return;
            try
            {
                var clip = nativeCurrentClip?.GetValue(nativeAnimator, null);
                NativeClipName = clip == null ? "" : Convert.ToString(clip.GetType().GetField("name")?.GetValue(clip)) ?? "";
                // Read the exact native animation's current UV/geometry. Never
                // advance/restart its animator or replace the source mesh.
                if (NativeClipName.Length != 0 && NativeClipName != "DN Slash") return;
                var source = nativeFilter.sharedMesh;
                if (!source || source.vertexCount == 0 || source.subMeshCount == 0) { RestoreNative(); return; }
                if (!BindWhiteAtlas()) { RestoreNative(); return; }
                source.GetVertices(nativeVertices); source.GetUVs(0, nativeUvs); source.GetColors(nativeColors);
                if (nativeUvs.Count != nativeVertices.Count) { RestoreNative(); return; }
                var sourceMaterial = nativeRenderer.sharedMaterial;
                Vector2 uvScale = sourceMaterial.mainTextureScale, uvOffset = sourceMaterial.mainTextureOffset;
                float alpha = NativeSlashOpacity * (sourceMaterial.HasProperty("_Color") ? sourceMaterial.color.a : 1f);
                // The visible blade sits above the source transform's origin.
                // Use a single optical pivot measured on the bright blade frame
                // so all native frames retain their relative motion at the palm.
                float nativeForward = nativeSlash.TransformVector(Vector3.left).x;
                float flip = facing * (nativeForward < 0f ? -1f : 1f);
                for (int i = 0; i < nativeVertices.Count; i++)
                {
                    Vector3 offset = nativeSlash.TransformVector(nativeVertices[i] - NativeBladePivot);
                    offset.x *= flip; offset.z = -.001f;
                    Add(nativeRelease, hand + offset, alpha * (nativeColors.Count == nativeVertices.Count ? nativeColors[i].a : 1f));
                    Vector2 uv = nativeUvs[i];
                    nativeRelease.Uvs.Add(new Vector2(uv.x * uvScale.x + uvOffset.x, uv.y * uvScale.y + uvOffset.y));
                }
                for (int sub = 0; sub < source.subMeshCount; sub++)
                {
                    nativeTriangles.Clear(); source.GetTriangles(nativeTriangles, sub);
                    nativeRelease.Indices.AddRange(nativeTriangles);
                }
                NativeVertexCount = nativeVertices.Count; NativeFrameCopies++;
                if (!nativeLogged)
                {
                    nativeLogged = true;
                    ModLog.Info("Host dream native Slash copied: vertices=" + NativeVertexCount + " alphaAtlas=" + whiteAtlas.Texture.width + "x" + whiteAtlas.Texture.height + " sourceBounds=" + source.bounds + " bladePivot=" + NativeBladePivot + " opacity=" + NativeSlashOpacity);
                }
            }
            catch (Exception e)
            {
                nativeFailed = true; nativeRelease.Clear();
                nativeRetryAt = Time.unscaledTime + 2f;
                RestoreNative();
                ModLog.Warn("Host dream native Slash unavailable: " + e.Message);
            }
        }

        bool BindNative()
        {
            if (!nativeSlash && owner) nativeSlash = owner.Find("Dream Effects/Slash");
            if (!nativeSlash) return false;
            if (!nativeFilter) nativeFilter = nativeSlash.GetComponent<MeshFilter>();
            if (!nativeRenderer) nativeRenderer = nativeSlash.GetComponent<MeshRenderer>();
            if (!nativeAnimator)
            {
                nativeAnimator = nativeSlash.GetComponent("tk2dSpriteAnimator");
                if (nativeAnimator) nativeCurrentClip = nativeAnimator.GetType().GetProperty("CurrentClip");
            }
            return nativeFilter && nativeRenderer;
        }

        bool BindWhiteAtlas()
        {
            var sourceMaterial = nativeRenderer.sharedMaterial;
            Texture texture = sourceMaterial ? sourceMaterial.mainTexture : null;
            if (!texture) return false;
            int key = texture.GetInstanceID();
            if (whiteAtlas != null && whiteAtlas.Key == key && whiteAtlas.Texture) return true;
            ReleaseWhiteAtlas();
            if (!whiteAtlases.TryGetValue(key, out var cached) || !cached.Texture)
            {
                Color32[] pixels = ReadPixelsOnce(texture);
                for (int i = 0; i < pixels.Length; i++)
                {
                    var pixel = pixels[i];
                    // The shipped atlas has dark-blue regions with high alpha,
                    // not transparent holes. Retaining alpha alone would turn
                    // those into solid white fans. Preserve rendered luminance
                    // in coverage while removing every hue component.
                    float luminance = (.2126f * pixel.r + .7152f * pixel.g + .0722f * pixel.b) / 255f;
                    byte coverage = (byte)Mathf.Clamp(Mathf.RoundToInt(pixel.a * luminance), 0, 255);
                    pixels[i] = new Color32(255, 255, 255, coverage);
                }
                var copy = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false, false)
                {
                    name = "HostDreamFx white alpha " + texture.name,
                    filterMode = texture.filterMode, wrapMode = TextureWrapMode.Clamp,
                    hideFlags = HideFlags.DontSave
                };
                copy.SetPixels32(pixels); copy.Apply(false, true);
                cached = new WhiteAtlas { Key = key, Texture = copy };
                whiteAtlases[key] = cached;
            }
            cached.References++; whiteAtlas = cached; nativeMaterial.mainTexture = cached.Texture;
            return true;
        }

        static Color32[] ReadPixelsOnce(Texture texture)
        {
            var readable = texture as Texture2D;
            if (readable && readable.isReadable)
            {
                try
                {
                    var pixels = readable.GetPixels32();
                    if (QualitySettings.activeColorSpace == ColorSpace.Linear && texture.isDataSRGB)
                    {
                        // GetPixels32 returns storage values; match the GPU's
                        // sampling-space RGB before deriving neutral coverage.
                        for (int i = 0; i < pixels.Length; i++)
                        {
                            Color c = pixels[i]; c = c.linear;
                            byte a = pixels[i].a; pixels[i] = c; pixels[i].a = a;
                        }
                    }
                    return pixels;
                }
                catch (UnityException) { }
            }
            // Most shipped atlases are not CPU-readable. A single offscreen
            // round trip is cached for all casts; preserve/restore the active RT
            // even on failure and never make the original texture readable.
            RenderTexture previous = RenderTexture.active, target = null;
            Texture2D staging = null;
            try
            {
                target = RenderTexture.GetTemporary(texture.width, texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
                Graphics.Blit(texture, target); RenderTexture.active = target;
                staging = new Texture2D(texture.width, texture.height, TextureFormat.RGBA32, false, true);
                staging.ReadPixels(new Rect(0f, 0f, texture.width, texture.height), 0, 0, false); staging.Apply(false, false);
                return staging.GetPixels32();
            }
            finally
            {
                RenderTexture.active = previous;
                if (target) RenderTexture.ReleaseTemporary(target);
                if (staging) UnityEngine.Object.Destroy(staging);
            }
        }

        void ReleaseWhiteAtlas()
        {
            if (whiteAtlas == null) return;
            if (--whiteAtlas.References <= 0)
            {
                whiteAtlases.Remove(whiteAtlas.Key);
                if (whiteAtlas.Texture) UnityEngine.Object.Destroy(whiteAtlas.Texture);
            }
            whiteAtlas = null;
        }

        static void Glow(Layer layer, Vector3 at, float rx, float ry, float alpha)
        {
            if (rx <= .0001f || ry <= .0001f || alpha <= .0001f) return;
            const int segments = 32, rings = 4;
            int start = layer.Vertices.Count;
            Add(layer, at, alpha);
            for (int r = 1; r <= rings; r++)
            {
                float u = (float)r / rings;
                float a = alpha * (1f - Smooth(u));
                for (int i = 0; i < segments; i++)
                {
                    float angle = i * Mathf.PI * 2f / segments;
                    Add(layer, at + new Vector3(Mathf.Cos(angle) * rx * u, Mathf.Sin(angle) * ry * u, 0f), a);
                }
            }
            for (int i = 0; i < segments; i++) Triangle(layer, start, start + 1 + i, start + 1 + (i + 1) % segments);
            for (int r = 1; r < rings; r++)
                for (int i = 0; i < segments; i++)
                {
                    int next = (i + 1) % segments;
                    Quad(layer, start + 1 + (r - 1) * segments + i, start + 1 + r * segments + i, start + 1 + r * segments + next, start + 1 + (r - 1) * segments + next);
                }
        }

        static void Ring(Layer layer, Vector3 at, float rx, float ry, float width, float alpha, float turn, float begin, float sweep)
        {
            const int steps = 40;
            int start = layer.Vertices.Count;
            for (int i = 0; i <= steps; i++)
            {
                float p = (float)i / steps, a = (begin + turn + sweep * p) * Mathf.Deg2Rad;
                float intensity = alpha * Mathf.Sin(p * Mathf.PI);
                Add(layer, at + new Vector3(Mathf.Cos(a) * (rx - width), Mathf.Sin(a) * (ry - width), 0f), intensity);
                Add(layer, at + new Vector3(Mathf.Cos(a) * (rx + width), Mathf.Sin(a) * (ry + width), 0f), intensity);
                if (i > 0) Quad(layer, start + (i - 1) * 2, start + i * 2, start + i * 2 + 1, start + (i - 1) * 2 + 1);
            }
        }
        static void Star(Layer layer, Vector3 at, float x, float y, float alpha)
        {
            Diamond(layer, at, new Vector2(x, 0f), new Vector2(0f, y * .14f), alpha);
            Diamond(layer, at, new Vector2(x * .12f, 0f), new Vector2(0f, y), alpha);
        }
        static void Diamond(Layer layer, Vector3 at, Vector2 x, Vector2 y, float alpha)
        {
            if (alpha <= .0001f) return;
            int start = layer.Vertices.Count;
            Add(layer, at, alpha);
            Add(layer, at + new Vector3(x.x, x.y, 0f), 0f);
            Add(layer, at + new Vector3(y.x, y.y, 0f), 0f);
            Add(layer, at - new Vector3(x.x, x.y, 0f), 0f);
            Add(layer, at - new Vector3(y.x, y.y, 0f), 0f);
            for (int i = 0; i < 4; i++) Triangle(layer, start, start + i + 1, start + (i + 1) % 4 + 1);
        }
        static void Add(Layer layer, Vector3 vertex, float alpha)
        { layer.Vertices.Add(vertex); layer.Colors.Add(new Color(1f, 1f, 1f, Mathf.Clamp01(alpha))); }
        static void Triangle(Layer layer, int a, int b, int c)
        { layer.Indices.Add(a); layer.Indices.Add(b); layer.Indices.Add(c); }
        static void Quad(Layer layer, int a, int b, int c, int d)
        { Triangle(layer, a, b, c); Triangle(layer, a, c, d); }

        void HideNative()
        {
            if (!BindNative()) return;
            if (nativeFailed)
            {
                if (Time.unscaledTime < nativeRetryAt) { RestoreNative(); return; }
                nativeFailed = false;
            }
            // Prepare the cached white atlas during charge, avoiding the first
            // GPU readback on the exact release frame whenever possible.
            if (!nativeFailed && whiteAtlas == null)
            {
                try { BindWhiteAtlas(); }
                catch (Exception e)
                {
                    nativeFailed = true;
                    nativeRetryAt = Time.unscaledTime + 2f;
                    ModLog.Warn("Host dream white atlas unavailable: " + e.Message);
                }
            }
            if (nativeFailed || whiteAtlas == null || !whiteAtlas.Texture) { RestoreNative(); return; }
            // resources.assets confirms that Slash contains DN Charge, DN Antic
            // and DN Slash. Every other ParticleSystem beneath Dream Effects is
            // named DG/Set/Warp and belongs to the dream gate; leave those alone.
            if (!hidden.ContainsKey(nativeRenderer)) hidden.Add(nativeRenderer, nativeRenderer.forceRenderingOff);
            nativeRenderer.forceRenderingOff = true;
        }
        void RestoreNative()
        {
            foreach (var item in hidden) if (item.Key) item.Key.forceRenderingOff = item.Value;
            hidden.Clear();
        }
        internal void Reset()
        {
            RestoreNative(); releaseActive = false; releaseAt = float.NegativeInfinity;
            previousPhase = HostActionPhase.None; previousActionAge = 0f; LiveMotes = 0;
            foreach (var layer in layers)
            {
                layer.Clear();
                if (layer.Renderer) layer.Renderer.enabled = false;
                if (layer.Mesh) layer.Mesh.Clear();
            }
        }
        public void Dispose()
        {
            if (disposed) return;
            Reset(); disposed = true; ready = false;
            foreach (var layer in layers) if (layer.Mesh) UnityEngine.Object.Destroy(layer.Mesh);
            layers.Clear();
            ReleaseWhiteAtlas();
            if (nativeMaterial) UnityEngine.Object.Destroy(nativeMaterial);
            if (material) UnityEngine.Object.Destroy(material);
            if (root) UnityEngine.Object.Destroy(root);
            root = null; material = nativeMaterial = null; nativeSlash = null;
            nativeFilter = null; nativeRenderer = null; nativeAnimator = null; nativeCurrentClip = null;
        }
        static bool Finite(float v) => !float.IsNaN(v) && !float.IsInfinity(v);
        static float Safe(float v) => Finite(v) ? Mathf.Max(0f, v) : 0f;
        static float Smooth(float v) { v = Mathf.Clamp01(v); return v * v * (3f - 2f * v); }
        static float Frac(float v) => v - Mathf.Floor(v);
    }
}
