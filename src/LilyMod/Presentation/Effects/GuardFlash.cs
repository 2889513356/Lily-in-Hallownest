using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod
{
    // A single world-space burst. The centre stays on the original contact point
    // while the counter moves past it. All spark motion uses scaled game time.
    internal sealed class GuardFlash
    {
        const int SparkCount = 24;
        const int QuadCount = 4 + 2 * SparkCount;
        const float Lifetime = .35f;
        readonly Vector3[] vertices = new Vector3[4 * QuadCount];
        readonly Color32[] colors = new Color32[4 * QuadCount];
        readonly Mesh mesh;
        readonly MeshRenderer renderer;
        readonly Material material;
        readonly Texture2D falloff;
        double birth;
        int cursor;

        internal bool Visible => renderer != null && renderer.enabled;

        internal GuardFlash()
        {
            var shader = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Particles/Additive");
            if (shader == null || !shader.isSupported) shader = Shader.Find("Sprites/Default");
            if (shader == null || !shader.isSupported) return;
            falloff = MakeFalloff();
            material = new Material(shader) { name = "Guard radiance", mainTexture = falloff, renderQueue = 3000 };
            if (material.HasProperty("_TintColor")) material.SetColor("_TintColor", new Color(.5f,.5f,.5f,.5f));
            var go = new GameObject("LilyGuardFlash");
            Object.DontDestroyOnLoad(go);
            renderer = go.AddComponent<MeshRenderer>();
            renderer.enabled = false;
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            mesh = new Mesh { name = "Guard contact and sparks" };
            mesh.MarkDynamic();
            var uv = new Vector2[vertices.Length];
            var indices = new int[6 * QuadCount];
            for (int i = 0; i < QuadCount; i++)
            {
                int v = i * 4, k = i * 6;
                uv[v] = Vector2.zero; uv[v + 1] = Vector2.up;
                uv[v + 2] = Vector2.one; uv[v + 3] = Vector2.right;
                indices[k] = v; indices[k + 1] = v + 1; indices[k + 2] = v + 2;
                indices[k + 3] = v; indices[k + 4] = v + 2; indices[k + 5] = v + 3;
            }
            mesh.vertices = vertices;
            mesh.uv = uv;
            mesh.triangles = indices;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
        }

        static Texture2D MakeFalloff()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) {
                name = "Guard soft falloff", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (2f * x + 1) / size - 1, dy = (2f * y + 1) / size - 1;
                float radial = Mathf.Max(0, 1 - dx * dx - dy * dy);
                pixels[y * size + x] = new Color(1, 1, 1, radial * radial * radial);
            }
            tex.SetPixels32(pixels);
            tex.Apply(false, true);
            return tex;
        }

        internal void Play(Vector3 centre, MeshRenderer skin, int face, float unit)
        {
            if (renderer == null) return;
            renderer.gameObject.layer = skin.gameObject.layer;
            renderer.sortingLayerID = skin.sortingLayerID;
            renderer.sortingOrder = skin.sortingOrder + 1;
            renderer.transform.position = centre + new Vector3(35 * face * unit, 0, -.003f);
            renderer.transform.localScale = new Vector3(face * unit, unit, 1);
            birth = Time.timeAsDouble;
            Draw(0);
            renderer.enabled = true;
        }

        internal void Tick()
        {
            if (!Visible) return;
            float age = Mathf.Max(0, (float)(Time.timeAsDouble - birth));
            if (age >= Lifetime || !LilyPlugin.AttackFx) Hide();
            else Draw(age);
        }

        void Draw(float age)
        {
            cursor = 0;
            float peak = Mathf.Exp(-age * 116f);
            float afterglow = Mathf.Exp(-age * 17f);
            Quad(Vector3.zero, Vector3.right, 111, 100, new Color(.26f,.22f,1,.24f * afterglow + .32f * peak));
            // Keep the contact point readable at the peak. The previous core was
            // wide enough to wash out Lily's upper body in the first frame.
            Quad(Vector3.zero, Vector3.right, 48, 46, new Color(.72f,.82f,1,.72f * peak));
            Quad(Vector3.zero, Vector3.right, 75, 2.6f, new Color(1,.61f,.34f,.65f * afterglow));
            Quad(Vector3.zero, Vector3.right, 16, 15, new Color(1,.96f,.94f,.78f * peak + .10f * afterglow));
            for (int i = 0; i < SparkCount; i++)
            {
                float angle = i * 2.399963f + .13f * Mathf.Sin(i * 7.9f);
                var axis = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
                float speed = .5f + .5f * Mathf.Sin(1.4f + i * 5.13f);
                float life = .1f + .25f * Mathf.Repeat(i * .41421f, 1);
                float t = Mathf.Clamp01(age / life);
                float fade = 1 - t * t;
                float distance = (9 + 10 * speed) + (48 + 88 * speed) * t * (2 - t);
                var pos = axis * distance - Vector3.up * (age * age * 245);
                float length = (14 + speed * 21) * (1 - .85f * t);
                float width = (i % 4 == 0 ? 1.7f : 3.2f) * fade;
                Color tint = i % 3 == 0 ? new Color(1,.35f,.085f) : new Color(.56f,.63f,1);
                tint.a = .32f * fade;
                Quad(pos, axis, length * 1.45f, width * 3.5f, tint);
                tint.a = .98f * fade;
                Quad(pos, axis, length, width, Color.Lerp(tint, new Color(1,1,1,tint.a), .15f + .6f * peak));
            }
            mesh.vertices = vertices;
            mesh.colors32 = colors;
            mesh.RecalculateBounds();
        }

        void Quad(Vector3 centre, Vector3 axis, float length, float width, Color color)
        {
            Vector3 x = axis * length, y = new Vector3(-axis.y, axis.x, 0) * width;
            vertices[cursor] = centre - x - y;
            vertices[cursor + 1] = centre - x + y;
            vertices[cursor + 2] = centre + x + y;
            vertices[cursor + 3] = centre + x - y;
            for (int j = 0; j < 4; j++) colors[cursor++] = color;
        }

        internal void Hide() { if (renderer != null) renderer.enabled = false; }
        internal void Dispose()
        {
            if (renderer != null) Object.Destroy(renderer.gameObject);
            if (mesh != null) Object.Destroy(mesh);
            if (material != null) Object.Destroy(material);
            if (falloff != null) Object.Destroy(falloff);
        }
    }
}
