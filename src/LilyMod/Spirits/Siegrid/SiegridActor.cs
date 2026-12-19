using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // Render one independently anchored spirit. The command runner supplies the exact
    // clip clock. The ordinary attack runner owns the truncated segment.
    public sealed class SiegridActor : MonoBehaviour
    {
        const string Prefix = "s5010_Younger_Sister/";
        // Both use 0.2 on the source renderer. The character data assets, however,
        // multiply Lily's artwork by 1.196 and Siegrid's by 1.04 before world placement.
        public const float SiegridToLilyScale = 1.04f / 1.196f;
        static readonly int[] Quad = { 0, 1, 2, 2, 3, 0 };
        readonly Dictionary<string, Spine.Animation> clips = new Dictionary<string, Spine.Animation>(StringComparer.Ordinal);
        readonly List<Vector3> points = new List<Vector3>(1800);
        readonly List<Vector2> texCoords = new List<Vector2>(1800);
        readonly List<Color32> colors = new List<Color32>(1800);
        readonly List<int> triangles = new List<int>(4200);
        readonly Spine.SkeletonClipping clipper = new Spine.SkeletonClipping();
        float[] scratch = new float[2048];
        Spine.Skeleton pose;
        SiegridPose sampler;
        GameObject renderRoot;
        Mesh mesh;
        Texture2D atlasTexture;
        Material material;
        MeshRenderer visual;
        OriginalSpiritAppearance arrival;
        float faceNow, scaleNow;
        Vector3 originNow;
        bool playing;
        public bool Ready { get; private set; }
        public MeshRenderer BodyRenderer => visual;
        public string CurrentAnimation { get; private set; }
        public float SampleTime { get; private set; }
        public static SiegridActor Create(GameObject owner) => owner == null ? null : owner.AddComponent<SiegridActor>();
        internal void BeginSegment(string clip,float start,float end,float blend,bool reset)
        {if(Ready)sampler.Begin(clip,start,end,blend,reset);}

        void Awake()
        {
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(typeof(SiegridActor).Assembly.Location), "skin", "siegrid");
                Spine.SkeletonData data;
                using (var reader = File.OpenText(Path.Combine(dir, "s5010_younger_sister.atlas")))
                using (var stream = File.OpenRead(Path.Combine(dir, "s5010_younger_sister.skel")))
                {
                    var atlas = new Spine.Atlas(reader, dir, new LilyActor.NullTextureLoader());
                    data = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
                }
                sampler = new SiegridPose(data);
                pose = sampler.Skeleton;
                foreach (var clip in data.Animations)
                    if (clip.Name.StartsWith(Prefix, StringComparison.Ordinal)) clips.Add(clip.Name.Substring(Prefix.Length), clip);
                atlasTexture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!LilyActor.LoadPngStatic(atlasTexture, File.ReadAllBytes(Path.Combine(dir, "s5010_younger_sister.png"))))
                    throw new InvalidDataException("Cannot decode Siegrid atlas texture");
                atlasTexture.wrapMode = TextureWrapMode.Clamp;
                atlasTexture.filterMode = FilterMode.Bilinear;
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) throw new InvalidDataException("Cannot locate sprite material");
                material = new Material(shader) { name = "EL Siegrid body", mainTexture = atlasTexture };
                renderRoot = new GameObject("EL_SiegridSpine");
                if (Application.isPlaying) DontDestroyOnLoad(renderRoot);
                mesh = new Mesh { name = "EL Siegrid Spine" };
                mesh.MarkDynamic();
                renderRoot.AddComponent<MeshFilter>().sharedMesh = mesh;
                visual = renderRoot.AddComponent<MeshRenderer>();
                visual.sharedMaterial = material;
                visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                visual.receiveShadows = false;
                visual.enabled = false;
                arrival = new OriginalSpiritAppearance(visual);
                SpiritWarmAura.Attach(visual);
                Ready = true;
                ModLog.Info("Siegrid Spine ready: " + clips.Count + " source clips; skin=" + "s5010_Younger_Sister");
            }
            catch (Exception e) { Dispose(); ModLog.Error("Siegrid actor: " + e); }
        }

        public bool Show(string sourceAnimation, float localTime, bool loop, Vector3 worldOrigin,
            float face, float lilySkeletonScale, MeshRenderer lilyRenderer, bool rootMotion=true)
        {
            if (!Ready || !isActiveAndEnabled || string.IsNullOrEmpty(sourceAnimation) || !Finite(localTime) || localTime < 0f ||
                !Finite(lilySkeletonScale) || lilySkeletonScale <= 0f || !Finite(face) || !Finite(worldOrigin.x) || !Finite(worldOrigin.y) || !Finite(worldOrigin.z)) return false;
            string key = sourceAnimation.StartsWith(Prefix, StringComparison.Ordinal) ? sourceAnimation.Substring(Prefix.Length) : sourceAnimation;
            if (!clips.TryGetValue(key, out var clip)) { Hide(); return false; }
            scaleNow = lilySkeletonScale * SiegridToLilyScale;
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
            sampler.SampleClip(key,SampleTime);
            if(rootMotion)originNow += Point(sampler.RootX,sampler.RootY);
            renderRoot.transform.position = originNow;
            Draw();
            if (!playing)
            {
                OriginalSpiritReturnPose.Clear(visual);
                arrival.Strike(true);
                SpiritWarmAura.StartAppearance(visual, true);
            }
            visual.enabled = true;
            playing = true;
            return true;
        }

        // Siegrid's original artwork faces left. Mirror the whole source pose once;
        // root motion is extracted into originNow, never applied a second time to vertices.
        Vector3 Point(float x, float y) => new Vector3(-faceNow * x * scaleNow, y * scaleNow, 0f);
        internal Vector3 Feet => originNow;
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
            arrival?.UpdateBounds(faceNow);
        }

        void Update() { if (playing) arrival.Tick(Time.deltaTime); }
        public void Hide(bool natural = false)
        {
            if (visual != null)
            {
                if (natural && playing) OriginalSpiritReturnPose.Begin(visual, originNow, faceNow, "s5010");
                else OriginalSpiritReturnPose.Clear(visual);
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
