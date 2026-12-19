using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // Render one independently anchored spirit. The command runner supplies the exact
    // phase clock, including the transition into the hold loop and into the release.
    public sealed class SilvaActor : MonoBehaviour
    {
        const string Prefix = "s5020_Old_Sister/";
        // Both use 0.2 on the source renderer. The character data assets, however,
        // multiply Lily's artwork by 1.196 and Silva's by 1.04 before world placement.
        public const float SilvaToLilyScale = 1.04f / 1.196f;
        static readonly int[] Quad = { 0, 1, 2, 2, 3, 0 };
        readonly Dictionary<string, Spine.Animation> clips = new Dictionary<string, Spine.Animation>(StringComparer.Ordinal);
        readonly List<Vector3> points = new List<Vector3>(1800);
        readonly List<Vector2> texCoords = new List<Vector2>(1800);
        readonly List<Color32> colors = new List<Color32>(1800);
        readonly List<int> triangles = new List<int>(4200);
        readonly Spine.SkeletonClipping clipper = new Spine.SkeletonClipping();
        float[] scratch = new float[2048];
        Spine.Skeleton pose;
        SilvaRootMotion rootMotion;
        GameObject renderRoot;
        Mesh mesh;
        Texture2D atlasTexture;
        Material material;
        MeshRenderer visual;
        KnightSpiritBodyFx arrival;
        float faceNow, scaleNow;
        Vector3 originNow;
        bool playing;
        public bool Ready { get; private set; }
        public MeshRenderer BodyRenderer => visual;
        public string CurrentAnimation { get; private set; }
        public float SampleTime { get; private set; }
        public static SilvaActor Create(GameObject owner) => owner == null ? null : owner.AddComponent<SilvaActor>();

        void Awake()
        {
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(typeof(SilvaActor).Assembly.Location), "skin", "silva");
                Spine.SkeletonData data;
                using (var reader = File.OpenText(Path.Combine(dir, "s5020_old_sister.atlas")))
                using (var stream = File.OpenRead(Path.Combine(dir, "s5020_old_sister.skel")))
                {
                    var atlas = new Spine.Atlas(reader, dir, new LilyActor.NullTextureLoader());
                    data = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
                }
                var specific = data.FindSkin("s5020_Old_Sister");
                if (specific == null) throw new InvalidDataException("Missing authored Silva skin");
                var merged = new Spine.Skin("silva");
                var common = data.FindSkin("default");
                if (common == null) throw new InvalidDataException("Missing default Silva skin");
                merged.AddSkin(common);
                merged.AddSkin(specific);
                pose = new Spine.Skeleton(data);
                rootMotion = new SilvaRootMotion(data);
                pose.SetSkin(merged);
                foreach (var clip in data.Animations)
                    if (clip.Name.StartsWith(Prefix, StringComparison.Ordinal)) clips.Add(clip.Name.Substring(Prefix.Length), clip);
                foreach (var q in SilvaData.Charges)
                    if (!clips.ContainsKey(q.SourceSpiritStart) || !clips.ContainsKey(q.SourceSpiritLoop) || !clips.ContainsKey(q.SpiritMoveAnimation))
                        throw new InvalidDataException("Missing Silva charge phase: " + q.ChargeEntryClass);
                foreach (var q in SilvaData.Releases)
                    if (!clips.ContainsKey(q.SourceSpiritAnimation)) throw new InvalidDataException("Missing Silva release: " + q.SourceSpiritAnimation);
                atlasTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!LilyActor.LoadPngStatic(atlasTexture, File.ReadAllBytes(Path.Combine(dir, "s5020_Old_Sister.png"))))
                    throw new InvalidDataException("Cannot decode Silva atlas texture");
                atlasTexture.wrapMode = TextureWrapMode.Clamp;
                atlasTexture.filterMode = FilterMode.Bilinear;
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) throw new InvalidDataException("Cannot locate sprite material");
                material = new Material(shader) { name = "EL Silva body", mainTexture = atlasTexture };
                renderRoot = new GameObject("EL_SilvaSpine");
                if (Application.isPlaying) DontDestroyOnLoad(renderRoot);
                mesh = new Mesh { name = "EL Silva Spine" };
                mesh.MarkDynamic();
                renderRoot.AddComponent<MeshFilter>().sharedMesh = mesh;
                visual = renderRoot.AddComponent<MeshRenderer>();
                visual.sharedMaterial = material;
                visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                visual.receiveShadows = false;
                visual.enabled = false;
                arrival = new KnightSpiritBodyFx(visual);
                SpiritWarmAura.Attach(visual);
                Ready = true;
                ModLog.Info("Silva Spine ready: " + clips.Count + " source clips; skin=" + specific.Name);
            }
            catch (Exception e) { Dispose(); ModLog.Error("Silva actor: " + e); }
        }

        public bool Show(string sourceAnimation, float localTime, bool loop, Vector3 worldOrigin,
            float face, float lilySkeletonScale, MeshRenderer lilyRenderer)
        {
            if (!Ready || !isActiveAndEnabled || string.IsNullOrEmpty(sourceAnimation) || !Finite(localTime) || localTime < 0f ||
                !Finite(lilySkeletonScale) || lilySkeletonScale <= 0f || !Finite(face) || !Finite(worldOrigin.x) || !Finite(worldOrigin.y) || !Finite(worldOrigin.z)) return false;
            string key = sourceAnimation.StartsWith(Prefix, StringComparison.Ordinal) ? sourceAnimation.Substring(Prefix.Length) : sourceAnimation;
            if (!clips.TryGetValue(key, out var clip)) { Hide(); return false; }
            scaleNow = lilySkeletonScale * SilvaToLilyScale;
            faceNow = face >= 0f ? 1f : -1f;
            // Source capsule center +50 cm and renderer translation -50 cm cancel:
            // the skeleton's (0,0) is already the world foot anchor, including in air.
            originNow = worldOrigin;
            renderRoot.transform.position = worldOrigin;
            if (lilyRenderer != null)
            {
                renderRoot.layer = lilyRenderer.gameObject.layer;
                SpiritSorting.Apply(visual, lilyRenderer);
                originNow = renderRoot.transform.position;
            }
            CurrentAnimation = key;
            SampleTime = loop ? localTime : Mathf.Min(localTime, clip.Duration);
            pose.SetToSetupPose();
            clip.Apply(pose, 0f, SampleTime, loop, null, 1f, Spine.MixBlend.Setup, Spine.MixDirection.In);
            pose.UpdateWorldTransform();
            Draw();
            if (!playing)
            {
                SpiritRetirementFx.Reappear(visual);
                arrival.Strike(true);
                SpiritWarmAura.StartAppearance(visual, true);
            }
            visual.enabled = true;
            playing = true;
            return true;
        }

        // Silva's original artwork faces left. Mirror the whole source pose once;
        // root motion (and hammer travel) remains authored inside the skeleton.
        Vector3 Point(float x, float y) => new Vector3(-faceNow * x * scaleNow, y * scaleNow, 0f);
        internal Vector3 RootMotionOffset(string sourceAnimation,float localTime)
        {
            if(rootMotion==null || sourceAnimation==null)return Vector3.zero;
            string key=sourceAnimation.StartsWith(Prefix,StringComparison.Ordinal)?sourceAnimation.Substring(Prefix.Length):sourceAnimation;
            if(!clips.TryGetValue(key,out var clip))return Vector3.zero;
            var delta=rootMotion.Sample(clip,localTime);return Point(delta.X,delta.Z);
        }
        public bool TryBoneWorld(string name, out Vector3 world)
        {
            world = originNow;
            var bone = playing && !string.IsNullOrEmpty(name) ? pose.FindBone(name) : null;
            if (bone == null) return false;
            world += Point(bone.WorldX, bone.WorldY);
            return true;
        }

        void Draw()
        {
            points.Clear(); texCoords.Clear(); colors.Clear(); triangles.Clear();
            for (int i = 0; i < pose.DrawOrder.Count; i++)
            {
                var slot = pose.DrawOrder.Items[i];
                if (!slot.Bone.Active) { clipper.ClipEnd(slot); continue; }
                var att = slot.Attachment;
                if (att is Spine.ClippingAttachment clip) { clipper.ClipStart(slot, clip); continue; }
                int count; int[] idx; float[] uv; Color rgba;
                if (att is Spine.RegionAttachment region)
                {
                    count = 8; idx = Quad; uv = region.UVs;
                    rgba = new Color(region.R, region.G, region.B, region.A);
                    region.ComputeWorldVertices(slot.Bone, scratch, 0);
                }
                else if (att is Spine.MeshAttachment deform)
                {
                    count = deform.WorldVerticesLength; idx = deform.Triangles; uv = deform.UVs;
                    rgba = new Color(deform.R, deform.G, deform.B, deform.A);
                    if (scratch.Length < count) Array.Resize(ref scratch, count);
                    deform.ComputeWorldVertices(slot, scratch);
                }
                else { clipper.ClipEnd(slot); continue; }
                Color32 color = new Color(pose.R * slot.R * rgba.r, pose.G * slot.G * rgba.g, pose.B * slot.B * rgba.b, pose.A * slot.A * rgba.a);
                if (color.a > 0)
                {
                    float[] xy = scratch; int indexCount = idx.Length;
                    if (clipper.IsClipping)
                    {
                        clipper.ClipTriangles(scratch, count, idx, indexCount, uv);
                        xy = clipper.ClippedVertices.Items; count = clipper.ClippedVertices.Count;
                        uv = clipper.ClippedUVs.Items; idx = clipper.ClippedTriangles.Items; indexCount = clipper.ClippedTriangles.Count;
                    }
                    int first = points.Count;
                    for (int k = 0; k < count; k += 2)
                    { points.Add(Point(xy[k], xy[k + 1])); texCoords.Add(new Vector2(uv[k], 1f - uv[k + 1])); colors.Add(color); }
                    for (int k = 0; k < indexCount; k++) triangles.Add(first + idx[k]);
                }
                clipper.ClipEnd(slot);
            }
            clipper.ClipEnd();
            mesh.Clear(); mesh.SetVertices(points); mesh.SetUVs(0, texCoords); mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
        }

        void Update() { if (playing) arrival.Tick(Time.deltaTime); }
        public void Hide(bool natural = false)
        {
            if (visual != null)
            {
                if (natural && playing) SpiritRetirementFx.SoftReturn(visual, originNow, "s5020");
                else SpiritRetirementFx.Clear(visual);
                visual.enabled = false;
            }
            arrival?.Reset(); playing = false; CurrentAnimation = null; SampleTime = 0f;
        }
        void OnDisable() { Hide(); }
        void OnDestroy() { Dispose(); }
        void Dispose()
        {
            Hide(); Ready = false;
            arrival?.Dispose(); arrival = null;
            Free(renderRoot); Free(mesh); Free(material); Free(atlasTexture);
            renderRoot = null; visual = null; mesh = null; material = null; atlasTexture = null;
        }
        static bool Finite(float x) => !float.IsNaN(x) && !float.IsInfinity(x);
        static void Free(UnityEngine.Object obj) { if (obj == null) return; if (Application.isPlaying) Destroy(obj); else DestroyImmediate(obj); }
    }
}
