using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // Gerrod's innate pound presentation only. The Lily owner supplies the
    // stage, absolute source-animation time, source anchor and unit mapping.
    // This actor never owns input, damage, movement, or a spirit equipment slot.
    public sealed class PoundSpiritActor : MonoBehaviour
    {
        static readonly int[] Quad = { 0, 1, 2, 0, 2, 3 };
        // MI_SpineTransEmulatedLit_Spirit's authored outline, in atlas color space.
        static readonly Color32 Ember = new Color32(255, 87, 20, 0);
        const float SummonFadeDuration = .5f;
        const float BodyOpacity = .85f;
        Spine.SkeletonData data;
        Spine.Skeleton skeleton;
        Spine.Bone rootMotion;
        float setupRootMotionY;
        Spine.AnimationState state;
        Spine.TrackEntry track;
        GameObject renderRoot;
        Mesh mesh;
        MeshRenderer visual, contour;
        Material material, contourMaterial;
        Texture2D texture, contourTexture;
        readonly List<Vector3> vertices = new List<Vector3>();
        readonly List<Vector2> uvs = new List<Vector2>();
        readonly List<Color> colors = new List<Color>();
        readonly List<int> triangles = new List<int>();
        readonly HashSet<string> missing = new HashSet<string>();
        float[] world = new float[8192];
        string currentAnimation;
        bool currentLoop, ready, playing;
        float sampleTime;

        public bool Ready => ready;
        public bool Playing => playing;
        public string CurrentAnimation => currentAnimation;
        public float SampleTime => sampleTime;

        public static PoundSpiritActor Create(GameObject owner)
        {
            if (owner == null) throw new ArgumentNullException(nameof(owner));
            return owner.AddComponent<PoundSpiritActor>();
        }

        void Awake()
        {
            try
            {
                string directory = Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "skin", "giant");
                using (var reader = new StreamReader(Path.Combine(directory, "s5050_giant.atlas")))
                {
                    var atlas = new Spine.Atlas(reader, directory, new LilyActor.NullTextureLoader());
                    using (var stream = File.OpenRead(Path.Combine(directory, "s5050_giant.skel")))
                        data = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
                }
                skeleton = new Spine.Skeleton(data);
                var skin = new Spine.Skin("giant-pound");
                foreach (var sourceSkin in data.Skins) skin.AddSkin(sourceSkin);
                skeleton.SetSkin(skin);
                skeleton.SetToSetupPose();
                skeleton.UpdateWorldTransform();
                rootMotion = skeleton.FindBone("root_y");
                if (rootMotion == null) throw new InvalidDataException("Giant pound root_y bone missing");
                setupRootMotionY = rootMotion.WorldY;
                state = new Spine.AnimationState(new Spine.AnimationStateData(data));
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!LilyActor.LoadPngStatic(texture, File.ReadAllBytes(Path.Combine(directory, "s5050_giant.png"))))
                    throw new Exception("Giant pound PNG decode failed");
                texture.wrapMode = TextureWrapMode.Clamp;
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) throw new Exception("Giant pound sprite shader missing");
                material = new Material(shader) { mainTexture = texture };

                mesh = new Mesh { name = "EL-GiantPoundMesh" };
                mesh.MarkDynamic();
                EnsureRenderers();
                ready = true;
                // Keep the original Spine mesh/material usable if the optional contour fails.
                try { CreateContour(shader); }
                catch (Exception e)
                {
                    DisposeContour();
                    ModLog.Warn("Giant pound contour unavailable: " + e.Message);
                }
            }
            catch (Exception e)
            {
                Dispose();
                ModLog.Error("Giant pound presentation init: " + e);
            }
        }

        public bool HasAnimation(string animation)
        {
            return ready && !string.IsNullOrEmpty(animation) && data.FindAnimation(animation) != null;
        }

        public float Duration(string animation)
        {
            var found = ready && !string.IsNullOrEmpty(animation) ? data.FindAnimation(animation) : null;
            return found != null ? found.Duration : 0f;
        }

        public bool Show(string animation, float trackTime, bool loop, Vector3 worldAnchor,
            float face, float skeletonScale, MeshRenderer sortingSource)
        {
            if (!ready || !isActiveAndEnabled || !Finite(trackTime) || trackTime < 0f ||
                !Finite(face) || !Finite(skeletonScale) || skeletonScale <= 0f ||
                !Finite(worldAnchor.x) || !Finite(worldAnchor.y) || !Finite(worldAnchor.z))
                return false;
            var clip = string.IsNullOrEmpty(animation) ? null : data.FindAnimation(animation);
            if (clip == null)
            {
                if (missing.Add(animation ?? "<null>")) ModLog.Warn("Giant pound source animation missing: " + animation);
                Hide();
                return false;
            }
            EnsureRenderers();
            if (!playing) SpiritRetirementFx.Reappear(visual);
            if (!playing || currentAnimation != animation || currentLoop != loop)
            {
                state.ClearTracks();
                track = state.SetAnimation(0, animation, loop);
                track.MixDuration = 0f;
                currentAnimation = animation;
                currentLoop = loop;
            }
            sampleTime = loop ? trackTime : Mathf.Min(trackTime, clip.Duration);
            // An absolute sample starts from the source setup pose. Repeated,
            // backward and large time steps cannot accumulate prior poses.
            skeleton.SetToSetupPose();
            track.TrackTime = sampleTime;
            state.Apply(skeleton);
            skeleton.UpdateWorldTransform();
            visual.transform.SetPositionAndRotation(worldAnchor, Quaternion.identity);
            visual.transform.localScale = Vector3.one;
            if (sortingSource != null)
            {
                visual.sortingLayerID = sortingSource.sortingLayerID;
                visual.sortingOrder = sortingSource.sortingOrder;
                visual.gameObject.layer = sortingSource.gameObject.layer;
            }
            float coverage = Appearance(animation, trackTime, clip.Duration);
            Draw(face >= 0f ? 1f : -1f, skeletonScale, coverage);
            playing = true;
            visual.enabled = true;
            return true;
        }

        float Appearance(string animation, float age, float duration)
        {
            bool landing = animation.IndexOf("attack_pound_landing", StringComparison.Ordinal) >= 0;
            float coverage;
            if (landing)
            {
                // The landing actor stays visible until its last pose is copied.
                // The independent retirement renderer owns the entire outgoing fade.
                coverage = 1f;
            }
            else
            {
                // CurveFloat_3 (0 -> 1 in .5s), cubic with authored endpoint tangents.
                // Track time includes the completed charge while in the dive loop.
                float u = Mathf.Clamp01(age / SummonFadeDuration);
                float u2 = u * u, u3 = u2 * u;
                coverage = Mathf.Clamp01(-2f * u3 + 3f * u2 +
                    (u3 - 2f * u2 + u) * (3.8875914f * SummonFadeDuration) +
                    (u3 - u2) * (.072719164f * SummonFadeDuration));
            }

            // The orange edge peaks during the transition and leaves the neutral
            // original texture intact during the visible strike.
            float rim = Mathf.Clamp01(3.3f * coverage * (1f - coverage));
            // The native arrival reveals the armor well before the fringe is gone.
            float reveal = landing ? coverage : Mathf.Clamp01(coverage * 1.8f);
            material.color = new Color(1f, 1f - .075f * rim, 1f - .14f * rim,
                BodyOpacity * Mathf.SmoothStep(0f, 1f, reveal));
            if (contour != null)
            {
                contour.sortingLayerID = visual.sortingLayerID;
                contour.sortingOrder = Mathf.Max(short.MinValue, visual.sortingOrder - 1);
                contour.gameObject.layer = visual.gameObject.layer;
                contourMaterial.color = new Color(1f, 1f, 1f, rim * .82f);
                contour.enabled = rim > .006f;
            }
            return reveal;
        }

        // The owner can outlive the active room. Keep the independently scaled
        // world root with it across scene loads; OnDestroy explicitly releases it.
        void EnsureRenderers()
        {
            if (renderRoot == null)
            {
                renderRoot = new GameObject("EL-GiantPoundSpine");
                if (Application.isPlaying) DontDestroyOnLoad(renderRoot);
            }
            if (visual == null)
            {
                var filter = renderRoot.GetComponent<MeshFilter>();
                if (filter == null) filter = renderRoot.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                visual = renderRoot.AddComponent<MeshRenderer>();
                visual.sharedMaterial = material;
                SpiritWarmAura.Attach(visual);
                visual.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                visual.receiveShadows = false;
                visual.enabled = false;
            }
            if (contourMaterial != null && contour == null) AttachContour();
        }

        void CreateContour(Shader shader)
        {
            // Sample alpha around each source texel; this traces the artwork
            // instead of outlining the attachment's polygon or rectangular UV.
            Color32[] source = texture.GetPixels32();
            int width = texture.width, height = texture.height;
            int maskWidth = Mathf.Max(1, width / 2), maskHeight = Mathf.Max(1, height / 2);
            var mask = new Color32[maskWidth * maskHeight];
            for (int y = 0; y < maskHeight; y++)
            {
                int row = (y * 2) * width, top = Mathf.Max(0, y * 2 - 3) * width;
                int bottom = Mathf.Min(height - 1, y * 2 + 3) * width;
                for (int x = 0; x < maskWidth; x++)
                {
                    int cx = x * 2;
                    int l = Mathf.Max(0, cx - 3), r = Mathf.Min(width - 1, cx + 3);
                    int c = source[row + cx].a;
                    if (c == 0) continue;
                    int inner = Math.Min(Math.Min(source[row + l].a, source[row + r].a),
                        Math.Min(source[top + cx].a, source[bottom + cx].a));
                    var pixel = Ember;
                    pixel.a = (byte)Math.Max(0, c - inner);
                    mask[y * maskWidth + x] = pixel;
                }
            }
            contourTexture = new Texture2D(maskWidth, maskHeight, TextureFormat.RGBA32, false)
            {
                name = "EL-GiantPoundContourAtlas", wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear
            };
            contourTexture.SetPixels32(mask);
            contourTexture.Apply(false, true);
            contourMaterial = new Material(shader) { mainTexture = contourTexture };
            AttachContour();
        }

        void AttachContour()
        {
            var go = new GameObject("EL-GiantPoundContour");
            go.transform.SetParent(visual.transform, false);
            contour = go.AddComponent<MeshRenderer>();
            contour.enabled = false;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            contour.sharedMaterial = contourMaterial;
            contour.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            contour.receiveShadows = false;
        }

        // Atlas-space mottling stays on the original artwork when the figure
        // moves or mirrors. Re-evaluation at the same clip time is stable.
        static float DissolveCoverage(Vector2 uv, int slotIndex, float coverage)
        {
            if (coverage >= 1f) return 1f;
            if (coverage <= 0f) return 0f;
            float noise = Mathf.PerlinNoise(uv.x * 25f + slotIndex * .491f, uv.y * 25f + 9.73f);
            return Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((coverage - noise * .66f) / .32f));
        }

        void Draw(float face, float scale, float coverage)
        {
            vertices.Clear(); uvs.Clear(); colors.Clear(); triangles.Clear();
            // The caller's anchor already moves with the dive. Gerrod stores
            // his vertical root motion in root_y, unlike Lily's root bone.
            // Remove that translation at this exact sample so all other bone
            // motion and Gerrod's grounded pose offsets remain intact.
            float rootMotionY = rootMotion.WorldY - setupRootMotionY;
            foreach (var slot in skeleton.DrawOrder)
            {
                if (slot.Attachment == null || slot.A <= 0f) continue;
                float[] uv; int[] indices; int count;
                Color attachment;
                var region = slot.Attachment as Spine.RegionAttachment;
                var deform = slot.Attachment as Spine.MeshAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, world, 0);
                    uv = region.UVs; indices = Quad; count = 4;
                    attachment = new Color(region.R, region.G, region.B, region.A);
                }
                else if (deform != null)
                {
                    count = deform.WorldVerticesLength / 2;
                    if (world.Length < count * 2) world = new float[count * 2];
                    deform.ComputeWorldVertices(slot, world);
                    uv = deform.UVs; indices = deform.Triangles;
                    attachment = new Color(deform.R, deform.G, deform.B, deform.A);
                }
                else continue;
                int first = vertices.Count;
                var color = new Color(skeleton.R * slot.R * attachment.r,
                    skeleton.G * slot.G * attachment.g, skeleton.B * slot.B * attachment.b,
                    skeleton.A * slot.A * attachment.a);
                for (int k = 0; k < count; k++)
                {
                    vertices.Add(new Vector3(world[k * 2] * scale * -face,
                        (world[k * 2 + 1] - rootMotionY) * scale, 0f));
                    var pointUv = new Vector2(uv[k * 2], 1f - uv[k * 2 + 1]);
                    uvs.Add(pointUv);
                    var visible = color;
                    visible.a *= DissolveCoverage(pointUv, slot.Data.Index, coverage);
                    colors.Add(visible);
                }
                foreach (int index in indices) triangles.Add(first + index);
            }
            mesh.Clear(); mesh.SetVertices(vertices); mesh.SetUVs(0, uvs);
            mesh.SetColors(colors); mesh.SetTriangles(triangles, 0); mesh.RecalculateBounds();
        }

        public void Hide(bool natural = false)
        {
            if (natural) {
                if (playing && visual != null && visual.enabled)
                    SpiritRetirementFx.SoftReturn(visual, visual.transform.position, "s5050");
            } else if (visual != null) SpiritRetirementFx.Clear(visual);
            playing = false; currentAnimation = null; track = null;
            if (state != null) state.ClearTracks();
            if (visual != null) visual.enabled = false;
            if (contour != null) contour.enabled = false;
        }

        void DisposeContour()
        {
            if (contour != null) DestroyOwned(contour.gameObject);
            if (contourMaterial != null) DestroyOwned(contourMaterial);
            if (contourTexture != null) DestroyOwned(contourTexture);
            contour = null; contourMaterial = null; contourTexture = null;
        }

        public void Dispose()
        {
            Hide(); ready = false;
            DisposeContour();
            if (renderRoot != null) DestroyOwned(renderRoot);
            renderRoot = null;
            if (mesh != null) DestroyOwned(mesh);
            if (material != null) DestroyOwned(material);
            if (texture != null) DestroyOwned(texture);
            visual = null; mesh = null; material = null; texture = null;
            rootMotion = null; skeleton = null; state = null; data = null;
        }

        static bool Finite(float value) { return !float.IsNaN(value) && !float.IsInfinity(value); }
        static void DestroyOwned(UnityEngine.Object value)
        {
            if (Application.isPlaying) UnityEngine.Object.Destroy(value);
            else UnityEngine.Object.DestroyImmediate(value);
        }
        void OnDisable() { Hide(); }
        void OnDestroy() { Dispose(); }
    }
}
