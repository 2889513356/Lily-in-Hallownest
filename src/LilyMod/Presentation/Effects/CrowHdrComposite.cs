using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod
{
    // Crow-only HDR transport and explicitly diagnostic, no-bloom display.
    // This is a host adapter, not a recovered EL scene postprocess.
    // Scene sprite masks preserve the host's transparent foreground ordering.
    internal sealed class CrowHdrComposite : MonoBehaviour
    {
        sealed class Source
        {
            public MeshRenderer Renderer;
            public long Order;
        }

        struct Draw
        {
            public Renderer Renderer;
            public Material Material;
            public int Submesh;
            public bool Effect;
            public long Order;
            public int Layer;
            public float Distance;
        }

        internal static Shader TestCompositeShader, TestOcclusionShader;
        internal static float ExposureStops = 0;
        internal static int DisplayMode = 2; // Host fitted display; not recovered EL tonemapping. 0 raw, 1 hue-preserving control.
        static CrowHdrComposite instance;
        static bool failed;
        Camera target;
        CommandBuffer commands;
        Material post;
        Material mask;
        readonly List<Source> sources = new List<Source>();
        readonly HashSet<Renderer> noSceneMasks = new HashSet<Renderer>();
        readonly List<Draw> draws = new List<Draw>();
        readonly List<Renderer> sceneRenderers = new List<Renderer>();
        readonly Dictionary<Material, Material> hdrMaterials = new Dictionary<Material, Material>();
        readonly Dictionary<Material, Material> maskMaterials = new Dictionary<Material, Material>();
        readonly List<Material> staleMaskMaterials = new List<Material>();
        readonly Dictionary<SpriteRenderer, Material> spriteMasks = new Dictionary<SpriteRenderer, Material>();
        readonly List<SpriteRenderer> staleSpriteMasks = new List<SpriteRenderer>();
        MaterialPropertyBlock block;
        int scene, work;
        long order;
        float sceneRefresh;
        bool ready;

        internal static void Register(MeshRenderer renderer, bool excludeFromSceneMask = false)
        {
            if (renderer == null || failed) return;
            try
            {
                if (instance == null)
                {
                    var camera = Camera.main;
                    if (camera == null) return;
                    instance = camera.gameObject.AddComponent<CrowHdrComposite>();
                    instance.Initialize(camera);
                }
                if (excludeFromSceneMask) instance.noSceneMasks.Add(renderer);
                foreach (var source in instance.sources)
                    if (source.Renderer == renderer) return;
                instance.HdrMaterial(renderer.sharedMaterial);
                instance.sources.Add(new Source { Renderer = renderer, Order = instance.order++ });
                // A release can create its foreground spirit after the previous cache refresh.
                // Refresh once at the next draw, rather than scanning for every emitted layer.
                instance.sceneRefresh = 0;
            }
            catch (Exception error) { Disable(error); }
        }

        internal static void Unregister(MeshRenderer renderer)
        {
            if (instance != null) { instance.sources.RemoveAll(source => source.Renderer == renderer); instance.noSceneMasks.Remove(renderer); }
            if (renderer != null) renderer.forceRenderingOff = false;
        }

        internal static void Shutdown()
        {
            if (instance != null)
            {
                var old = instance;
                old.Release();
                DestroyAsset(old);
            }
            failed = false;
        }

        static void Disable(Exception error)
        {
            failed = true;
            if (instance != null)
            {
                var old = instance;
                old.Release();
                DestroyAsset(old);
            }
            ModLog.Warn("Crow HDR fallback: " + error.Message);
        }

        static void DestroyAsset(UnityEngine.Object value)
        {
            if (value == null) return;
            if (Application.isPlaying) Destroy(value); else DestroyImmediate(value);
        }

        void Initialize(Camera camera)
        {
            if (!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))
                throw new InvalidOperationException("half-float render texture unsupported");
            var postShader = TestCompositeShader != null ? TestCompositeShader : WesternMerchantNativeMaterial.LoadAsset<Shader>("Assets/ELCrowComposite.shader");
            var maskShader = TestOcclusionShader != null ? TestOcclusionShader : WesternMerchantNativeMaterial.LoadAsset<Shader>("Assets/ELCrowOcclusion.shader");
            if (postShader == null || !postShader.isSupported || maskShader == null || !maskShader.isSupported)
                throw new InvalidOperationException("Crow composite shader missing or unsupported");
            post = new Material(postShader) { name = "Crow HDR display" };
            mask = new Material(maskShader) { name = "Crow foreground alpha" };
            block = new MaterialPropertyBlock();
            scene = Shader.PropertyToID("_CrowScene"); work = Shader.PropertyToID("_CrowHdr");
            target = camera;
            commands = new CommandBuffer { name = "Crow linear layer composite" };
            target.AddCommandBuffer(CameraEvent.BeforeImageEffects, commands);
            Camera.onPreCull += Prepare;
            Camera.onPostRender += Finish;
            ready = true;
            ModLog.Info("Crow HDR ready: HDR layers, foreground masks, no-bloom diagnostic display; not recovered EL tonemapping");
        }

        Material HdrMaterial(Material source)
        {
            if (source == null) throw new InvalidOperationException("missing Crow material");
            if (hdrMaterials.TryGetValue(source, out var result)) return result;
            if (!source.HasProperty("_SrcAlphaBlend") || !source.HasProperty("_DstAlphaBlend"))
                throw new InvalidOperationException("Crow bundle lacks HDR alpha transport");
            result = new Material(source) { name = source.name + " HDR" };
            result.SetInt("_SrcAlphaBlend", (int)BlendMode.Zero);
            result.SetInt("_DstAlphaBlend", (int)BlendMode.OneMinusSrcAlpha);
            hdrMaterials.Add(source, result);
            return result;
        }

        Material MaskMaterial(Renderer renderer, Material source)
        {
            if (renderer is SpriteRenderer sprite)
            {
                if (!spriteMasks.TryGetValue(sprite, out var spriteMask))
                {
                    spriteMask = new Material(mask) { name = sprite.name + " Crow sprite mask" };
                    spriteMasks.Add(sprite, spriteMask);
                }
                // SpriteRenderer keeps the atlas and tint outside its shared material.
                // DrawRenderer with an override shader must bind that coverage explicitly.
                spriteMask.mainTexture = sprite.sprite != null ? sprite.sprite.texture : source.mainTexture;
                spriteMask.color = sprite.color * (source.HasProperty("_Color") ? source.color : Color.white);
                return spriteMask;
            }
            if (!maskMaterials.TryGetValue(source, out var result))
            {
                result = new Material(mask) { name = source.name + " Crow mask" };
                maskMaterials.Add(source, result);
            }
            result.mainTexture = source.mainTexture;
            result.mainTextureScale = source.mainTextureScale;
            result.mainTextureOffset = source.mainTextureOffset;
            result.color = source.HasProperty("_Color") ? source.color : Color.white;
            bool spirit = source.HasProperty("_Retiring");
            result.SetFloat("_Retiring", spirit ? source.GetFloat("_Retiring") : 0);
            if (spirit)
            {
                result.SetTexture("_Flow", source.GetTexture("_Flow"));
                result.SetTexture("_DissolveNoise", source.GetTexture("_DissolveNoise"));
                result.SetVector("_ObjectBounds", source.GetVector("_ObjectBounds"));
                result.SetFloat("_DissolveValue", source.GetFloat("_DissolveValue"));
            }
            return result;
        }

        void Prepare(Camera camera)
        {
            if (!ready) return;
            try
            {
                // forceRenderingOff applies to every camera. Keep ordinary rendering available
                // between camera renders, including capture cameras and disabled-main fallbacks.
                HideSources(false);
                if (camera != target)
                {
                    if (camera != Camera.main || !camera.isActiveAndEnabled) return;
                    if (target != null) target.RemoveCommandBuffer(CameraEvent.BeforeImageEffects, commands);
                    target = camera;
                    target.AddCommandBuffer(CameraEvent.BeforeImageEffects, commands);
                    sceneRefresh = 0;
                }
                PrepareFrame(camera);
                HideSources(true);
            }
            catch (Exception error) { Disable(error); }
        }

        void Finish(Camera camera)
        {
            if (camera == target) HideSources(false);
        }

        void HideSources(bool hidden)
        {
            foreach (var source in sources)
                if (source.Renderer != null) source.Renderer.forceRenderingOff = hidden;
        }

        void PrepareFrame(Camera camera)
        {
            commands.Clear();
            sources.RemoveAll(source => source.Renderer == null);
            draws.Clear();
            Bounds effectBounds = new Bounds();
            bool any = false;
            foreach (var source in sources)
            {
                var renderer = source.Renderer;
                if (!Visible(renderer, camera)) continue;
                if (any) effectBounds.Encapsulate(renderer.bounds); else effectBounds = renderer.bounds;
                any = true;
                AddDraw(renderer, renderer.sharedMaterial, 0, true, source.Order, camera);
            }
            if (!any) return;
            effectBounds.Expand(new Vector3(.1f, .1f, 10000));
            if (Time.unscaledTime >= sceneRefresh)
            {
                sceneRefresh = Time.unscaledTime + .35f;
                // Summoned actors own transient materials. Do not retain their cloned masks
                // for the remainder of the scene after the source material is destroyed.
                staleMaskMaterials.Clear();
                foreach (var item in maskMaterials)
                    if (item.Key == null) { DestroyAsset(item.Value); staleMaskMaterials.Add(item.Key); }
                foreach (var material in staleMaskMaterials) maskMaterials.Remove(material);
                staleSpriteMasks.Clear();
                foreach (var item in spriteMasks)
                    if (item.Key == null) { DestroyAsset(item.Value); staleSpriteMasks.Add(item.Key); }
                foreach (var renderer in staleSpriteMasks) spriteMasks.Remove(renderer);
                sceneRenderers.Clear();
                foreach (var renderer in Resources.FindObjectsOfTypeAll<Renderer>())
                    if (renderer != null && renderer.gameObject.scene.IsValid() &&
                        (renderer is MeshRenderer || renderer is SpriteRenderer || renderer is SkinnedMeshRenderer))
                        sceneRenderers.Add(renderer);
            }
            long maskOrder = long.MinValue;
            foreach (var renderer in sceneRenderers)
            {
                if (!Visible(renderer, camera) || renderer.forceRenderingOff || noSceneMasks.Contains(renderer) || !renderer.bounds.Intersects(effectBounds)) continue;
                var materials = renderer.sharedMaterials;
                for (int i = 0; i < materials.Length; i++)
                    if (Occludes(renderer, materials[i])) AddDraw(renderer, materials[i], i, false, maskOrder++, camera);
            }
            draws.Sort(Compare);
            int first = draws.FindIndex(draw => draw.Effect);
            commands.GetTemporaryRT(scene, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear);
            int samples = camera.targetTexture != null ? camera.targetTexture.antiAliasing :
                camera.allowMSAA ? Mathf.Max(1, QualitySettings.antiAliasing) : 1;
            commands.GetTemporaryRT(work, -1, -1, 0, FilterMode.Bilinear, RenderTextureFormat.ARGBHalf, RenderTextureReadWrite.Linear, samples);
            commands.Blit(BuiltinRenderTextureType.CameraTarget, scene);
            // Attach the original depth buffer to retain world terrain occlusion.
            commands.SetRenderTarget(new RenderTargetIdentifier(work), BuiltinRenderTextureType.CameraTarget);
            commands.ClearRenderTarget(false, true, new Color(0, 0, 0, 1));
            // CommandBuffer converts the camera projection for the active graphics API.
            // Pre-converting it reverses D3D depth twice, breaking opaque-world occlusion.
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            for (int i = first; i < draws.Count; i++)
            {
                var draw = draws[i];
                var material = draw.Effect ? HdrMaterial(draw.Material) : MaskMaterial(draw.Renderer, draw.Material);
                block.Clear();
                draw.Renderer.GetPropertyBlock(block);
                if (draw.Renderer is MeshRenderer)
                {
                    var filter = draw.Renderer.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null || draw.Submesh >= filter.sharedMesh.subMeshCount) continue;
                    commands.DrawMesh(filter.sharedMesh, draw.Renderer.localToWorldMatrix, material, draw.Submesh, 0, block);
                }
                else commands.DrawRenderer(draw.Renderer, material, draw.Submesh, 0);
            }
            post.SetFloat("_ExposureStops", ExposureStops);
            post.SetFloat("_DisplayMode", DisplayMode);
            commands.SetGlobalTexture("_CrowScene", scene);
            commands.Blit(work, BuiltinRenderTextureType.CameraTarget, post, 0);
            commands.SetViewProjectionMatrices(camera.worldToCameraMatrix, camera.projectionMatrix);
            commands.ReleaseTemporaryRT(work); commands.ReleaseTemporaryRT(scene);
        }

        static bool Visible(Renderer renderer, Camera camera) => renderer != null && renderer.enabled &&
            renderer.gameObject.activeInHierarchy && (camera.cullingMask & (1 << renderer.gameObject.layer)) != 0;

        static bool Occludes(Renderer renderer, Material material)
        {
            if (material == null || material.renderQueue < 2500) return false;
            if (material.mainTexture == null && !(renderer is SpriteRenderer sprite && sprite.sprite != null)) return false;
            string name = material.shader.name;
            return name.IndexOf("Particle", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Additive", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Glow", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Aura", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Distortion", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Crow", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Silva", StringComparison.OrdinalIgnoreCase) < 0 &&
                name.IndexOf("Witch", StringComparison.OrdinalIgnoreCase) < 0 &&
                (!material.HasProperty("_DstBlend") || material.GetInt("_DstBlend") != (int)BlendMode.One);
        }

        void AddDraw(Renderer renderer, Material material, int submesh, bool effect, long sequence, Camera camera)
        {
            Vector3 axis = camera.transparencySortMode == TransparencySortMode.CustomAxis ? camera.transparencySortAxis : camera.transform.forward;
            draws.Add(new Draw { Renderer = renderer, Material = material, Submesh = submesh, Effect = effect,
                Order = sequence, Layer = SortingLayer.GetLayerValueFromID(renderer.sortingLayerID),
                Distance = Vector3.Dot(renderer.bounds.center - camera.transform.position, axis) });
        }

        static int Compare(Draw a, Draw b)
        {
            int layer = a.Layer.CompareTo(b.Layer); if (layer != 0) return layer;
            int sorting = a.Renderer.sortingOrder.CompareTo(b.Renderer.sortingOrder); if (sorting != 0) return sorting;
            int queue = a.Material.renderQueue.CompareTo(b.Material.renderQueue); if (queue != 0) return queue;
            int depth = b.Distance.CompareTo(a.Distance); if (depth != 0) return depth;
            return a.Order.CompareTo(b.Order);
        }

        void Release()
        {
            ready = false;
            Camera.onPreCull -= Prepare;
            Camera.onPostRender -= Finish;
            if (commands != null)
            {
                if (target != null) target.RemoveCommandBuffer(CameraEvent.BeforeImageEffects, commands);
                commands.Release(); commands = null;
            }
            foreach (var source in sources) if (source.Renderer != null) source.Renderer.forceRenderingOff = false;
            sources.Clear(); noSceneMasks.Clear(); draws.Clear(); sceneRenderers.Clear();
            foreach (var material in hdrMaterials.Values) DestroyAsset(material);
            foreach (var material in maskMaterials.Values) DestroyAsset(material);
            foreach (var material in spriteMasks.Values) DestroyAsset(material);
            hdrMaterials.Clear(); maskMaterials.Clear();
            staleMaskMaterials.Clear();
            spriteMasks.Clear(); staleSpriteMasks.Clear();
            DestroyAsset(post); DestroyAsset(mask); post = mask = null;
            if (instance == this) instance = null;
        }

        void OnDisable() { Release(); }
        void OnDestroy() { Release(); }
    }
}
