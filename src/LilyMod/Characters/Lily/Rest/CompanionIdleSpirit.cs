using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LilyMod
{
    internal sealed class CompanionIdleSpirit : MonoBehaviour
    {
        // BP_CompanionFX_Base FadeIn_Template / FadeOut_Template.
        const float FadeInSeconds = .5f;
        const float FadeOutSeconds = .25f;
        const float DefaultScale = 0.0042f;

        sealed class SlotView
        {
            public string id;
            public string attemptedId;
            public string animation;
            public string prefix;
            public Spine.Skeleton skeleton;
            public Spine.AnimationState state;
            public Spine.SkeletonData data;
            public Mesh mesh;
            public MeshRenderer renderer;
            public Material material;
            public Texture2D texture;
            public float scale;
            public float footOffset;
            public float alpha;
            public float targetAlpha;
            public float fadeTime, fadeStart;
            public float face = 1f;
            public float[] world = new float[8192];
            public readonly List<Vector3> vertices = new List<Vector3>();
            public readonly List<Vector2> uvs = new List<Vector2>();
            public readonly List<Color> colors = new List<Color>();
            public readonly List<int> triangles = new List<int>();
        }

        readonly SlotView[] views = new SlotView[3];
        MeshRenderer sortingSource;
        bool initialized;

        static string PluginDir => Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location);

        public static CompanionIdleSpirit Create(Transform owner, MeshRenderer sorting)
        {
            var go = new GameObject("ELCompanionIdleSpirits");
            go.transform.SetParent(owner, false);
            var display = go.AddComponent<CompanionIdleSpirit>();
            display.sortingSource = sorting;
            display.Initialize();
            return display;
        }

        static string ResolveResource(string id, out string skel, out string atlas, out string png)
        {
            string dir = null;
            if (id == MimicData.Id) dir = Path.Combine(PluginDir,"skin","spirits",MimicData.Id);
            else if (id == DogData.Id) dir = Path.Combine(PluginDir,"skin","spirits",DogData.Id);
            else if (id == ShieldData.Id) dir = Path.Combine(PluginDir,"skin","spirits",ShieldData.Id);
            else if (id == RisingData.Id) dir = Path.Combine(PluginDir,"skin","spirits",RisingData.Id);
            else if (id == GasData.Id) dir = Path.Combine(PluginDir,"skin","spirits",GasData.Id);
            else if (id == SlimeData.Id) dir = Path.Combine(PluginDir,"skin","spirits",SlimeData.Id);
            else if (id == HeadlessData.Id) dir = Path.Combine(PluginDir,"skin","spirits",HeadlessData.Id);
            else if (id == ArcherData.Id) dir = Path.Combine(PluginDir,"skin","spirits",ArcherData.Id);
            else if (id == "s5000") dir = Path.Combine(PluginDir, "skin", "umbral");
            else if (id == "s5040") dir = Path.Combine(PluginDir, "skin", "eleine");
            else if (id == SilvaData.SpiritId) dir = Path.Combine(PluginDir, "skin", "silva");
            else if (id == "s2092") dir = Path.Combine(PluginDir, "skin", "groa");
            else if (id == SiegridData.Id) dir = Path.Combine(PluginDir, "skin", "siegrid");
            else if (id == GerrodData.Id) dir = Path.Combine(PluginDir, "skin", "giant");
            else if (id == "s2182") dir = Path.Combine(PluginDir, "skin", "shadow");
            skel = atlas = png = null;
            if (string.IsNullOrEmpty(dir) || !Directory.Exists(dir)) return null;
            string stem = id == MimicData.Id ? "s2072_mimic" : id == DogData.Id ? "s2082_dog" : id == ShieldData.Id ? "s2032_big_knight" : id == RisingData.Id ? "s2172_inferior" : id == GasData.Id ? "s2122_fungus" : id == SlimeData.Id ? "s2012_slime" : id == HeadlessData.Id ? "s2002_knight" : id == ArcherData.Id ? "s2022_soldier" : id == "s5000" ? "s5000_unknown" :
                id == SilvaData.SpiritId ? "s5020_old_sister" : id == SiegridData.Id ? "s5010_younger_sister" : id == GerrodData.Id ? "s5050_giant" : id == "s5040" ? "s5040_witch" : id == "s2092" ? "s2092_priest" : "s2182_shadow";
            skel = Path.Combine(dir, stem + ".skel");
            atlas = Path.Combine(dir, stem + ".atlas");
            png = Path.Combine(dir, id==SilvaData.SpiritId?"s5020_Old_Sister.png":stem+".png");
            return File.Exists(skel) && File.Exists(atlas) && File.Exists(png) ? dir : null;
        }

        void Initialize()
        {
            if (initialized) return;
            initialized = true;
            for (int i = 0; i < views.Length; i++)
            {
                views[i] = new SlotView();
                if (sortingSource != null) CreateRenderer(views[i], sortingSource);
            }
        }

        void CreateRenderer(SlotView view, MeshRenderer source)
        {
            var go = new GameObject("IdleSpirit_" + view.id);
            go.layer = source.gameObject.layer;
            go.transform.SetParent(transform, false);
            view.mesh = new Mesh { name = "IdleSpiritMesh" };
            view.mesh.MarkDynamic();
            go.AddComponent<MeshFilter>().sharedMesh = view.mesh;
            view.renderer = go.AddComponent<MeshRenderer>();
            view.renderer.enabled = false;
            view.renderer.sortingLayerID = source.sortingLayerID;
            view.renderer.sortingOrder = source.sortingOrder;
            view.renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        bool Load(SlotView view, string id)
        {
            if (view.attemptedId == id) return view.id == id && view.skeleton != null;
            view.attemptedId = id;
            string skelPath, atlasPath, pngPath;
            string dir = ResolveResource(id, out skelPath, out atlasPath, out pngPath);
            if (dir == null)
            {
                ModLog.Warn("Idle spirit resources missing: " + id);
                return false;
            }
            try
            {
                var atlas = new Spine.Atlas(new StreamReader(atlasPath), dir, new LilyActor.NullTextureLoader());
                Spine.SkeletonData data;
                using (var stream = File.OpenRead(skelPath))
                    data = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);

                string prefix = data.Animations.Select(a => a.Name).Select(n =>
                {
                    int slash = n.IndexOf('/');
                    return slash > 0 ? n.Substring(0, slash + 1) : "";
                }).FirstOrDefault(p => p.Length > 0) ?? "";
                string anim = new[] { "idle", "idle_peace", "rest" }
                    .FirstOrDefault(n => data.FindAnimation(prefix + n) != null);
                if (anim == null)
                {
                    ModLog.Warn("Idle spirit has no idle clip: " + id);
                    return false;
                }

                var skeleton = new Spine.Skeleton(data);
                var skin = new Spine.Skin("companion_idle");
                if (id == MimicData.Id)
                    foreach (var name in new[] { "_common", "s2072_Base_D2", "s2072_Mimic" }) skin.AddSkin(data.FindSkin(name));
                else foreach (var item in data.Skins) skin.AddSkin(item);
                skeleton.SetSkin(skin);
                skeleton.SetSlotsToSetupPose();
                skeleton.SetToSetupPose();
                var state = new Spine.AnimationState(new Spine.AnimationStateData(data));
                state.SetAnimation(0, prefix + anim, true);
                state.Apply(skeleton);
                skeleton.UpdateWorldTransform();

                var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!LilyActor.LoadPngStatic(texture, File.ReadAllBytes(pngPath)))
                {
                    Destroy(texture);
                    return false;
                }
                texture.wrapMode = TextureWrapMode.Clamp;
                texture.filterMode = FilterMode.Bilinear;
                Shader shader = sourceMaterialShader();
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) { Destroy(texture); return false; }
                var material = new Material(shader) { mainTexture = texture, color = Color.white };

                if (view.material != null) Destroy(view.material);
                if (view.texture != null) Destroy(view.texture);
                view.alpha = 0f;
                view.id = id;
                view.data = data;
                view.prefix = prefix;
                view.animation = anim;
                view.skeleton = skeleton;
                view.state = state;
                view.texture = texture;
                view.material = material;
                view.scale = id == "s5000" ? 0.004416f :
                    id == GerrodData.Id && LilyActor.Instance != null ? LilyActor.Instance.SpiritSkeletonUnit * GerrodData.SkeletonRatio :
                    id == "s2092" || id == "s2182" ? 0.004f : DefaultScale;
                view.footOffset = MeasureFoot(skeleton);
                if (view.mesh == null && sortingSource != null) CreateRenderer(view, sortingSource);
                if (view.renderer != null)
                {
                    view.renderer.name = "IdleSpirit_" + id;
                    view.renderer.sharedMaterial = material;
                    SpiritWarmAura.SetIdle(view.renderer);
                    view.renderer.sortingLayerID = sortingSource.sortingLayerID;
                    view.renderer.sortingOrder = sortingSource.sortingOrder;
                }
                ModLog.Info("Idle spirit ready id=" + id + " animation=" + anim);
                return true;
            }
            catch (Exception e)
            {
                ModLog.Warn("Idle spirit load failed id=" + id + ": " + e.Message);
                return false;
            }
        }

        Shader sourceMaterialShader()
        {
            return sortingSource != null && sortingSource.sharedMaterial != null
                ? sortingSource.sharedMaterial.shader : null;
        }

        static float MeasureFoot(Spine.Skeleton skeleton)
        {
            float min = float.PositiveInfinity;
            var vertices = new float[8192];
            foreach (var slot in skeleton.DrawOrder)
            {
                if (slot.Attachment == null) continue;
                var region = slot.Attachment as Spine.RegionAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, vertices, 0);
                    for (int i = 0; i < 4; i++) min = Mathf.Min(min, vertices[i * 2 + 1]);
                }
                else
                {
                    var mesh = slot.Attachment as Spine.MeshAttachment;
                    if (mesh == null) continue;
                    int count = mesh.WorldVerticesLength / 2;
                    if (vertices.Length < count * 2) vertices = new float[count * 2];
                    mesh.ComputeWorldVertices(slot, vertices);
                    for (int i = 0; i < count; i++) min = Mathf.Min(min, vertices[i * 2 + 1]);
                }
            }
            return float.IsInfinity(min) ? 0f : min - skeleton.RootBone.WorldY;
        }

        public void SetTarget(int slot, string id, Vector3 position, float facing, float alpha)
        {
            if (slot < 0 || slot >= views.Length) return;
            var view = views[slot];
            if (view == null) return;
            if (string.IsNullOrEmpty(id))
            {
                view.targetAlpha = 0f;
                return;
            }
            if (view.id != id && !Load(view, id))
            {
                view.targetAlpha = 0f;
                return;
            }
            if (view.renderer == null && sortingSource != null) CreateRenderer(view, sortingSource);
            view.face = facing >= 0f ? 1f : -1f;
            view.targetAlpha = Mathf.Clamp01(alpha);
            if (view.renderer != null)
            {
                if (alpha > 0f) view.renderer.transform.position = position;
                view.renderer.enabled = view.targetAlpha > 0f || view.alpha > 0.001f;
            }
        }

        public float GetAlpha(int slot)
        {
            return slot >= 0 && slot < views.Length && views[slot] != null ? views[slot].alpha : 0f;
        }

        public void HideImmediately()
        {
            foreach (var view in views)
            {
                if (view == null) continue;
                view.alpha = view.targetAlpha = view.fadeStart = view.fadeTime = 0f;
                if (view.renderer != null) view.renderer.enabled = false;
            }
        }

        void OnDisable() { HideImmediately(); }

        public void Advance(float dt)
        {
            if (views == null) return;
            for (int i = 0; i < views.Length; i++)
            {
                var view = views[i];
                if (view == null || view.skeleton == null || view.renderer == null) continue;
                if (view.targetAlpha > 0f)
                {
                    view.alpha = Mathf.MoveTowards(view.alpha, view.targetAlpha, dt / FadeInSeconds);
                    view.fadeTime = 0f;
                    view.fadeStart = view.alpha;
                }
                else
                {
                    view.fadeTime += dt;
                    float t = Mathf.Clamp01(view.fadeTime / FadeOutSeconds);
                    float t2 = t * t, t3 = t2 * t;
                    // RichCurve Hermite: value 1->0, tangents 0 and -11.045464 at .25s.
                    view.alpha = view.fadeStart * Mathf.Clamp01(2f * t3 - 3f * t2 + 1f +
                        (t3 - t2) * FadeOutSeconds * -11.045464f);
                }
                if (view.targetAlpha <= 0f && view.alpha <= 0.001f)
                {
                    view.renderer.enabled = false;
                    continue;
                }
                if (!view.renderer.enabled) view.renderer.enabled = true;
                if (view.state != null)
                {
                    view.state.Update(dt);
                    view.state.Apply(view.skeleton);
                    view.skeleton.UpdateWorldTransform();
                }
                Draw(view);
                view.renderer.transform.rotation = Quaternion.identity;
            }
        }

        void Draw(SlotView view)
        {
            var vertices = view.vertices;
            var uvs = view.uvs;
            var colors = view.colors;
            var triangles = view.triangles;
            vertices.Clear(); uvs.Clear(); colors.Clear(); triangles.Clear();
            foreach (var slot in view.skeleton.DrawOrder)
            {
                if (slot.Attachment == null || slot.A <= 0.001f) continue;
                float[] uv;
                int[] indices;
                int count;
                var region = slot.Attachment as Spine.RegionAttachment;
                var mesh = slot.Attachment as Spine.MeshAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, view.world, 0);
                    uv = region.UVs; indices = new[] { 0, 1, 2, 0, 2, 3 }; count = 4;
                }
                else if (mesh != null)
                {
                    count = mesh.WorldVerticesLength / 2;
                    if (view.world.Length < count * 2) view.world = new float[count * 2];
                    mesh.ComputeWorldVertices(slot, view.world);
                    uv = mesh.UVs; indices = mesh.Triangles;
                }
                else continue;
                int start = vertices.Count;
                var root = view.skeleton.RootBone;
                for (int k = 0; k < count; k++)
                {
                    float x = (view.world[k * 2] - root.WorldX) * view.scale * view.face;
                    float y = (view.world[k * 2 + 1] - root.WorldY - view.footOffset) * view.scale;
                    vertices.Add(new Vector3(-x, y, 0f));
                    uvs.Add(new Vector2(uv[k * 2], 1f - uv[k * 2 + 1]));
                    colors.Add(new Color(slot.R, slot.G, slot.B, slot.A * view.alpha));
                }
                foreach (int index in indices) triangles.Add(start + index);
            }
            view.mesh.Clear();
            view.mesh.SetVertices(vertices); view.mesh.SetUVs(0, uvs);
            view.mesh.SetColors(colors); view.mesh.SetTriangles(triangles, 0);
            view.mesh.RecalculateBounds();
        }

        void OnDestroy()
        {
            if (views == null) return;
            foreach (var view in views)
            {
                if (view == null) continue;
                if (view.renderer != null) Destroy(view.renderer.gameObject);
                if (view.mesh != null) Destroy(view.mesh);
                if (view.material != null) Destroy(view.material);
                if (view.texture != null) Destroy(view.texture);
            }
        }
    }
}
