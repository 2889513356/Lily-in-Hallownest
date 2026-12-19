using System;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod
{
    // Lily's feather-blade pogo: layered blades, curved feather wakes and a
    // contact flower follow native actions. This class owns rendering only.
    // All born positions are world-space; turning or moving Lily does not drag
    // already released sparks around. Tick is called after Lily's current mesh.
    internal sealed class HostPogoFx : IDisposable
    {
        const int SlashSlots = 3, SparkCapacity = 96, ArcSegments = 32;
        const float SlashLife = .42f, ContactLife = .42f;
        static readonly int ColorId = Shader.PropertyToID("_Color"), TintId = Shader.PropertyToID("_TintColor");
        static readonly Vector2[] Uv = { Vector2.zero, Vector2.right, Vector2.one, Vector2.up };
        static readonly int[] QuadIndices = { 0, 1, 2, 0, 2, 3 };
        readonly Transform owner;
        readonly MeshRenderer skin;
        readonly Slash[] slashes = new Slash[SlashSlots];
        readonly Spark[] sparks = new Spark[SparkCapacity];
        readonly System.Collections.Generic.List<Texture2D> textures = new System.Collections.Generic.List<Texture2D>(5);
        readonly System.Collections.Generic.List<Material> materials = new System.Collections.Generic.List<Material>(6);
        GameObject root;
        Layer charge, chargeLines, impact, impactPetals, impactRings, sparkBody, sparkGlow;
        Material shadowMaterial, bodyMaterial, coreMaterial, glowMaterial;
        HostActionPhase previousPhase;
        bool ready, disposed, strikeIssued, impactIssued;
        int currentSlash = -1, nextSlash, nextSpark;
        float previousActionAge, previousTime = float.NegativeInfinity, impactBorn = float.NegativeInfinity;
        Vector3 impactAt;
        uint sequence = 0x947A315Bu;

        internal int StrikeCount { get; private set; }
        internal int ImpactCount { get; private set; }
        internal int LiveSparks { get; private set; }
        internal Vector3 LastStrikeAnchor { get; private set; }
        internal Vector3 LastContactAnchor { get; private set; }
        internal bool Ready => ready && !disposed;

        sealed class Layer
        {
            internal GameObject Object;
            internal Mesh Mesh;
            internal MeshRenderer Renderer;
            internal Vector3[] Vertices;
            internal Color[] Colors;
        }
        sealed class Slash
        {
            internal readonly Layer[] Layers = new Layer[6];
            internal bool Live, Follow;
            internal float Born, Facing;
            internal Vector3 Anchor;
            internal Vector2 Size;
        }
        struct Spark
        {
            internal bool Live;
            internal Vector3 At, Velocity;
            internal float Born, Life, Size, Stretch, Turn, Spin, Warmth, Drag, Gravity;
        }

        internal HostPogoFx(Transform owner, MeshRenderer skinRenderer)
        {
            this.owner = owner; skin = skinRenderer;
            try
            {
                if (!owner || !skin) return;
                root = new GameObject("HostPogoFx");
                root.layer = skin.gameObject.layer;
                root.transform.SetParent(owner, false);
                var shard = Load("knight_t_hahen_g");
                var soft = Load("knight_t_ballhard_soft");
                var white = new Texture2D(1, 1, TextureFormat.RGBA32, false) { name = "Lily feather-blade ribbon" };
                white.SetPixel(0, 0, Color.white); white.Apply(false, true); textures.Add(white);
                var alpha = Shader.Find("Sprites/Default");
                if (!alpha || !alpha.isSupported) throw new InvalidOperationException("sprite shader unavailable");
                var additive = Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Particles/Additive");
                if (!additive || !additive.isSupported) additive = alpha;
                shadowMaterial = Material(alpha, white, "violet trailing crescent");
                bodyMaterial = Material(alpha, white, "pearl crescent");
                coreMaterial = Material(alpha, white, "fine champagne edge");
                glowMaterial = Material(additive, white, "lilac ribbon diffusion");
                var shardMaterial = Material(alpha, shard, "EL shards");
                var softMaterial = Material(additive, soft, "EL spark light");
                for (int i = 0; i < SlashSlots; i++)
                {
                    var s = slashes[i] = new Slash();
                    s.Layers[0] = MakeLayer("Slash-" + i + "-diffusion", glowMaterial, ArcSegments * 3);
                    s.Layers[1] = MakeLayer("Slash-" + i + "-residue", shadowMaterial, ArcSegments * 3);
                    s.Layers[2] = MakeLayer("Slash-" + i + "-body", bodyMaterial, ArcSegments * 3);
                    s.Layers[3] = MakeLayer("Slash-" + i + "-edge", coreMaterial, ArcSegments * 3);
                    s.Layers[4] = MakeLayer("Slash-" + i + "-filaments", coreMaterial, 240);
                    s.Layers[5] = MakeLayer("Slash-" + i + "-feather-wake", bodyMaterial, 252);
                }
                charge = MakeLayer("HandGather", softMaterial, 3);
                chargeLines = MakeLayer("GatherFiligree", coreMaterial, 128);
                impact = MakeLayer("Contact", softMaterial, 3);
                impactPetals = MakeLayer("ContactPetals", coreMaterial, 312);
                impactRings = MakeLayer("ContactWave", glowMaterial, 192);
                sparkBody = MakeLayer("SparkFragments", shardMaterial, SparkCapacity);
                sparkGlow = MakeLayer("SparkDiffusion", softMaterial, SparkCapacity);
                ready = true; Reset();
                ModLog.Info("Host pogo FX ready: feather blades, layered filigree, contact flower and expanding waves");
            }
            catch (Exception e)
            {
                Dispose();
                ModLog.Warn("Host pogo FX unavailable: " + e.Message);
            }
        }

        Texture2D Load(string name)
        {
            string directory = Path.GetDirectoryName(typeof(HostPogoFx).Assembly.Location);
            var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false) { name = "HostPogoFx-" + name };
            textures.Add(texture);
            if (!LilyActor.LoadPngStatic(texture, File.ReadAllBytes(Path.Combine(directory, "skin", "fx", name + ".png"))))
                throw new IOException("cannot decode " + name);
            texture.wrapMode = TextureWrapMode.Clamp; texture.filterMode = FilterMode.Bilinear;
            return texture;
        }
        Material Material(Shader shader, Texture texture, string name)
        {
            var result = new Material(shader) { name = "HostPogoFx " + name, mainTexture = texture, renderQueue = 3000 };
            if (result.HasProperty(ColorId)) result.SetColor(ColorId, Color.white);
            if (result.HasProperty(TintId)) result.SetColor(TintId, new Color(.5f, .5f, .5f, .5f));
            materials.Add(result); return result;
        }
        Layer MakeLayer(string name, Material material, int quads)
        {
            var layer = new Layer { Object = new GameObject("HostPogoFx-" + name), Vertices = new Vector3[quads * 4], Colors = new Color[quads * 4] };
            layer.Object.layer = skin.gameObject.layer; layer.Object.transform.SetParent(root.transform, false);
            layer.Mesh = new Mesh { name = "HostPogoFx-" + name }; layer.Mesh.MarkDynamic();
            var uv = new Vector2[quads * 4]; var indices = new int[quads * 6];
            for (int q = 0; q < quads; q++)
            {
                for (int c = 0; c < 4; c++) uv[q * 4 + c] = Uv[c];
                for (int t = 0; t < 6; t++) indices[q * 6 + t] = q * 4 + QuadIndices[t];
            }
            layer.Mesh.vertices = layer.Vertices; layer.Mesh.colors = layer.Colors; layer.Mesh.uv = uv; layer.Mesh.triangles = indices;
            layer.Object.AddComponent<MeshFilter>().sharedMesh = layer.Mesh;
            layer.Renderer = layer.Object.AddComponent<MeshRenderer>(); layer.Renderer.sharedMaterial = material;
            layer.Renderer.shadowCastingMode = ShadowCastingMode.Off; layer.Renderer.receiveShadows = false;
            layer.Renderer.lightProbeUsage = LightProbeUsage.Off; layer.Renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            layer.Renderer.enabled = false; return layer;
        }

        internal void Tick(HostActionPhase phase, float phaseAge, float phaseProgress, float actionAge, Vector3 hand, float facing, Vector3 contactPoint, Bounds strikeBounds)
        {
            if (!Ready || !owner || !skin) return;
            if (!LilyPlugin.AttackFx || !Finite(hand) || !Finite(contactPoint)) { Reset(); return; }
            float now = Time.time;
            if (now < previousTime) Reset();
            previousTime = now;
            bool pogo = phase >= HostActionPhase.PogoWindup && phase <= HostActionPhase.PogoMissRecover;
            bool newAction = pogo && (previousPhase < HostActionPhase.PogoWindup || previousPhase > HostActionPhase.PogoMissRecover || actionAge + .001f < previousActionAge);
            if (newAction || (phase == HostActionPhase.PogoWindup && previousPhase != phase))
            { strikeIssued = impactIssued = false; currentSlash = -1; }
            // PogoRecover is reached only after an accepted native bounce. A
            // long frame may skip the short Bounce phase without losing its FX.
            bool bounced = phase == HostActionPhase.PogoBounce || phase == HostActionPhase.PogoRecover;
            if ((phase == HostActionPhase.PogoDive || bounced) && !strikeIssued)
            { Strike(now, strikeBounds, facing); strikeIssued = true; }
            if (bounced && !impactIssued)
            { Contact(now, contactPoint); impactIssued = true; }
            if (currentSlash >= 0)
            {
                var s = slashes[currentSlash];
                s.Follow = phase == HostActionPhase.PogoDive && !impactIssued;
                if (s.Follow) s.Anchor = strikeBounds.center;
            }
            Matrix4x4 toLocal = root.transform.worldToLocalMatrix;
            RenderSlashes(now, toLocal); RenderSparks(now, toLocal);
            if (phase == HostActionPhase.PogoWindup)
            {
                RenderGather(hand, Mathf.Clamp01(phaseProgress), facing, toLocal);
            }
            else { charge.Renderer.enabled = false; chargeLines.Renderer.enabled = false; }
            float contactAge = now - impactBorn;
            if (contactAge >= 0f && contactAge < .28f)
            {
                float t = contactAge / .28f, fade = (1f-t)*(1f-t);
                Place(impact, 0, impactAt, .58f + 1.1f * t, .36f + .62f * t, 0f, new Color(.82f, .30f, .87f, .42f * fade), toLocal);
                Place(impact, 1, impactAt, .32f + .18f * t, .25f + .20f * t, 0f, new Color(1f, .87f, .60f, .9f * fade), toLocal);
                Place(impact, 2, impactAt + Vector3.up*.08f, .12f, .36f*(1f-t), 0f, new Color(1f, .96f, .83f, .8f * fade), toLocal);
                Upload(impact, 4);
            }
            else impact.Renderer.enabled = false;
            RenderContactPetals(contactAge, toLocal);
            previousPhase = phase; previousActionAge = actionAge;
        }

        void Strike(float now, Bounds bounds, float facing)
        {
            int index = nextSlash; nextSlash = (nextSlash + 1) % SlashSlots;
            var s = slashes[index]; s.Live = s.Follow = true; s.Born = now; s.Anchor = bounds.center; s.Facing = facing >= 0f ? 1f : -1f;
            s.Size = new Vector2(Mathf.Clamp(bounds.size.x, 1.65f, 3.4f), Mathf.Clamp(bounds.size.y, .9f, 2.0f));
            currentSlash = index; LastStrikeAnchor = s.Anchor; StrikeCount++;
            for (int i = 0; i < 15; i++)
            {
                float x = Range(-.7f, .7f);
                Emit(now + Range(0f, .035f), s.Anchor + new Vector3(x * s.Size.x * .45f, -s.Size.y * .24f, 0),
                    new Vector3(x * 1.2f, -Range(.8f, 2.5f), 0), Range(.23f, .46f), Range(.035f, .09f), Range(1.4f, 3.2f), false);
            }
        }
        void Contact(float now, Vector3 at)
        {
            impactAt = at; impactBorn = now; LastContactAnchor = at; ImpactCount++;
            for (int i = 0; i < 24; i++)
            {
                float angle = Range(-15f, 195f) * Mathf.Deg2Rad;
                float speed = i < 6 ? Range(3f, 5.2f) : Range(1.0f, 3.2f);
                float size = i < 6 ? Range(.075f, .12f) : Range(.028f, .065f);
                Emit(now + Range(0f, .035f), at + new Vector3(Range(-.08f, .08f), Range(-.025f, .025f), 0f),
                    new Vector3(Mathf.Cos(angle) * speed, Mathf.Sin(angle) * speed * .78f, 0), Range(.28f, .56f), size, Range(1.2f, 2.8f), true);
            }
        }
        void Emit(float born, Vector3 at, Vector3 velocity, float life, float size, float stretch, bool impactSpark)
        {
            int index = nextSpark; nextSpark = (nextSpark + 1) % SparkCapacity;
            sparks[index] = new Spark { Live = true, Born = born, At = at, Velocity = velocity, Life = life, Size = size, Stretch = stretch,
                Turn = Range(-180f, 180f), Spin = Range(-180f, 180f), Warmth = Range(0f, 1f),
                Gravity = impactSpark ? 4.4f : 1.1f, Drag = impactSpark ? 2.5f : 1.7f };
        }
        void RenderSlashes(float now, Matrix4x4 toLocal)
        {
            for (int i = 0; i < SlashSlots; i++)
            {
                var s = slashes[i]; float age = now - s.Born;
                if (!s.Live || age < 0f || age >= SlashLife)
                { s.Live = false; for (int l = 0; l < s.Layers.Length; l++) s.Layers[l].Renderer.enabled = false; continue; }
                float reveal = Mathf.Lerp(.24f, 1f, Smooth(Mathf.Clamp01(age / .08f)));
                float width = Mathf.Clamp(s.Size.y * .34f, .29f, .48f);
                float residue = Fade(age, .012f, .10f, SlashLife);
                float body = Fade(age, .008f, .09f, .28f);
                float edge = Fade(age, .004f, .06f, .20f);
                float glow = Fade(age, .010f, .08f, .32f);
                Ribbon(s.Layers[0], s, reveal, width * 2.3f, .02f, new Color(.75f, .25f, .82f, .33f * glow), toLocal);
                Ribbon(s.Layers[1], s, reveal, width * 1.5f, .10f + age * .16f, new Color(.35f, .14f, .55f, .65f * residue), toLocal);
                Ribbon(s.Layers[2], s, reveal, width, 0f, Color.Lerp(new Color(1f, .89f, .98f, .95f * body), new Color(.81f, .43f, .79f, .75f * body), age / .30f), toLocal);
                Ribbon(s.Layers[3], s, reveal, width * .19f, -.06f, new Color(1f, .96f, .76f, .99f * edge), toLocal);
                RenderFeatherWake(s, age, toLocal);
                for (int l = 0; l < s.Layers.Length; l++) Upload(s.Layers[l], l == 5 ? 2 : l + 1);
            }
        }

        void ArcPoint(Slash slash, float t, float width, float offset, out Vector3 p, out Vector3 n, out float halfWidth)
        {
            float a = Mathf.Lerp(-1.42f, 1.42f, t);
            float rx = slash.Size.x * .55f, ry = slash.Size.y * .77f;
            p = slash.Anchor + new Vector3(Mathf.Sin(a) * rx * slash.Facing,
                (.30f - Mathf.Cos(a) * .77f) * slash.Size.y + offset, 0f);
            var tangent = new Vector3(Mathf.Cos(a) * rx * slash.Facing, Mathf.Sin(a) * ry, 0f).normalized;
            n = new Vector3(-tangent.y, tangent.x, 0f);
            float taper = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(t * Mathf.PI)), .7f);
            halfWidth = width * .5f * taper * Mathf.Lerp(.55f, 1f, t) * (1f + .08f * Mathf.Sin(t*39f));
        }

        void Ribbon(Layer layer, Slash slash, float reveal, float width, float offset, Color color, Matrix4x4 toLocal)
        {
            // Three bands give a soft edge without a full-screen glow pass.
            for (int i = 0; i < ArcSegments; i++)
            {
                float t0 = reveal * i / ArcSegments, t1 = reveal * (i + 1) / ArcSegments;
                Vector3 a, b, na, nb; float wa, wb;
                ArcPoint(slash, t0, width, offset, out a, out na, out wa);
                ArcPoint(slash, t1, width, offset, out b, out nb, out wb);
                for (int band = 0; band < 3; band++)
                {
                    float lo = band == 0 ? -1f : band == 1 ? -.25f : .25f;
                    float hi = band == 0 ? -.25f : band == 1 ? .25f : 1f;
                    Color c0 = color, c1 = color;
                    c0.a *= band == 0 ? 0f : 1f;
                    c1.a *= band == 2 ? 0f : 1f;
                    Quad(layer, i * 3 + band, a + na * (wa * lo), b + nb * (wb * lo),
                        b + nb * (wb * hi), a + na * (wa * hi), c0, c0, c1, c1, toLocal);
                }
            }
        }

        void RenderContactPetals(float age, Matrix4x4 toLocal)
        {
            if (age < 0f || age >= ContactLife)
            { impactPetals.Renderer.enabled = impactRings.Renderer.enabled = false; return; }
            Clear(impactPetals); Clear(impactRings);
            float t = age / ContactLife, open = Smooth(Mathf.Clamp01(age / .14f));
            float fade = Fade(age, .008f, .065f, ContactLife);
            int q = 0;
            // Petals unfurl sideways and upwards. Their centers are translucent,
            // leaving the enemy readable through the flower instead of a white disc.
            for (int i = 0; i < 8; i++)
            {
                float angle = (-20f + i * 31.5f) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                Vector3 n = new Vector3(-d.y, d.x, 0f);
                float length = (i % 2 == 0 ? 1.15f : .82f) * (.45f + .55f * open);
                Vector3 start = impactAt + d * (.07f + .28f * t);
                q = Curve(impactPetals, q, 10, start, start + d * length * .56f + n * (.23f * open),
                    start + d * length, .13f * (1f - .55f*t),
                    new Color(1f, .76f, .58f, .93f * fade), toLocal);
            }
            for (int i = 0; i < 4; i++)
            {
                float angle = (i * 90f + 13f) * Mathf.Deg2Rad;
                Vector3 d = new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0f);
                float f = Fade(age, .003f, .018f, .13f);
                q = Curve(impactPetals, q, 4, impactAt, impactAt + d * .40f, impactAt + d * .90f,
                    .095f, new Color(1f, .98f, .88f, f), toLocal);
            }
            for (int i = 0; i < 6; i++)
            {
                float a = (15f + i*32f) * Mathf.Deg2Rad;
                Vector3 at = impactAt + new Vector3(Mathf.Cos(a), Mathf.Sin(a),0) * (.4f + .85f*open);
                q = Star(impactPetals,q,at,.055f*(1f-t),new Color(1f,.88f,.65f,fade),toLocal);
            }
            int r = 0;
            r = Ring(impactRings,r,32,impactAt,.32f+1.18f*open,.15f+.40f*open,.075f*(1f-t),
                new Color(.85f,.47f,.91f,.48f*fade),-.08f,Mathf.PI*1.91f,toLocal);
            Ring(impactRings,r,32,impactAt+Vector3.up*.07f,.22f+.96f*open,.18f+.48f*open,.027f,
                new Color(1f,.84f,.52f,.70f*fade),.25f,Mathf.PI*1.65f,toLocal);
            Upload(impactPetals, 5);
            Upload(impactRings, 1);
        }

        void RenderGather(Vector3 hand, float progress, float facing, Matrix4x4 toLocal)
        {
            Clear(chargeLines);
            float p = Smooth(progress), radius = .44f-.23f*p;
            Place(charge,0,hand,.36f+.22f*p,.36f+.22f*p,0,new Color(.85f,.44f,.98f,.4f*p),toLocal);
            Place(charge,1,hand,.12f+.10f*p,.12f+.10f*p,0,new Color(1f,.93f,.72f,.85f*p),toLocal);
            Place(charge,2,hand+Vector3.down*.18f,.13f,.38f,15f*facing,new Color(.84f,.52f,.94f,.20f*p),toLocal);
            int q = Ring(chargeLines,0,18,hand,radius,radius*.58f,.035f,
                new Color(1f,.79f,.57f,.8f*p),progress*2f,Mathf.PI*1.6f,toLocal);
            q = Ring(chargeLines,q,18,hand,radius*.80f,radius*.90f,.020f,
                new Color(.81f,.56f,1f,.6f*p),-progress*3f,Mathf.PI*1.5f,toLocal);
            for(int i=0;i<3;i++)
            {
                float a=(i*120f+progress*90f)*Mathf.Deg2Rad;
                q=Star(chargeLines,q,hand+new Vector3(Mathf.Cos(a),Mathf.Sin(a),0)*radius,.045f,
                    new Color(1f,.9f,.7f,.8f*p),toLocal);
            }
            Upload(charge,2);Upload(chargeLines,4);
        }

        void RenderFeatherWake(Slash slash, float age, Matrix4x4 toLocal)
        {
            Layer feathers=slash.Layers[5], lines=slash.Layers[4];
            Clear(feathers);Clear(lines);
            float f=Fade(age,.014f,.075f,.37f), unfold=Smooth(Mathf.Clamp01(age/.11f));
            float spread=.62f+.38f*unfold;
            float w=slash.Size.x,h=slash.Size.y;
            int q=0;
            for(int side=-1;side<=1;side+=2)for(int j=0;j<3;j++)
            {
                Vector3 a=slash.Anchor+new Vector3(side*w*(.15f+j*.075f),-.12f*h,0);
                Vector3 b=slash.Anchor+new Vector3(side*w*(.67f-j*.055f)*spread,(.02f+j*.18f)*h,0);
                Vector3 c=slash.Anchor+new Vector3(side*w*(.53f-j*.09f)*spread,(.55f+j*.19f)*h,0);
                float alpha=f*(.72f-j*.13f);
                q=Curve(feathers,q,12,a,b,c,.13f-j*.023f,new Color(.90f,.54f,.86f,alpha),toLocal);
            }
            // Two different trailing gestures and a central pointed cut connect
            // the broad crescent to the palm instead of leaving an isolated smile.
            q=0;
            for(int j=0;j<3;j++)
            {
                float sway=slash.Facing*(j-1)*.17f;
                Vector3 a=slash.Anchor+new Vector3(-w*.52f,.30f*h+j*.09f,0);
                Vector3 b=slash.Anchor+new Vector3(sway,-h*(.85f-j*.12f),0);
                Vector3 c=slash.Anchor+new Vector3(w*.55f,.22f*h+j*.09f,0);
                q=Curve(lines,q,20,a,b,c,j==0?.042f:.023f,
                    new Color(1f,.82f-j*.09f,.59f+j*.10f,Fade(age,.01f,.065f,.32f)*(1f-j*.18f)),toLocal);
            }
            float spear=Fade(age,.008f,.045f,.22f);
            Vector3 top=slash.Anchor+Vector3.up*h*.60f;
            Vector3 tip=slash.Anchor+Vector3.down*h*.52f;
            q=Curve(lines,q,12,top,slash.Anchor+new Vector3(slash.Facing*.10f,h*.10f,0),tip,
                .15f,new Color(1f,.94f,.77f,.90f*spear),toLocal);
            for(int i=0;i<6;i++)
            {
                float a=(20f+i*29f)*Mathf.Deg2Rad;
                Vector3 at=slash.Anchor+new Vector3(Mathf.Cos(a)*w*.57f,-Mathf.Sin(a)*h*.38f,0);
                q=Star(lines,q,at,.04f,new Color(1f,.9f,.70f,f*.8f),toLocal);
            }
        }

        static void Clear(Layer layer)
        {
            Array.Clear(layer.Vertices,0,layer.Vertices.Length);
            Array.Clear(layer.Colors,0,layer.Colors.Length);
        }

        int Star(Layer layer,int q,Vector3 at,float size,Color color,Matrix4x4 toLocal)
        {
            Color tip=color;tip.a=0;
            Quad(layer,q++,at+Vector3.left*size*1.5f,at+Vector3.up*size*.26f,
                at+Vector3.right*size*1.5f,at+Vector3.down*size*.26f,tip,color,tip,color,toLocal);
            Quad(layer,q++,at+Vector3.down*size*1.8f,at+Vector3.right*size*.26f,
                at+Vector3.up*size*1.8f,at+Vector3.left*size*.26f,tip,color,tip,color,toLocal);
            return q;
        }

        int Curve(Layer layer,int q,int steps,Vector3 start,Vector3 control,Vector3 end,float width,Color color,Matrix4x4 toLocal)
        {
            for(int i=0;i<steps;i++)
            {
                float t0=(float)i/steps,t1=(float)(i+1)/steps;
                Vector3 a=(1-t0)*(1-t0)*start+2*(1-t0)*t0*control+t0*t0*end;
                Vector3 b=(1-t1)*(1-t1)*start+2*(1-t1)*t1*control+t1*t1*end;
                Vector3 da=((1-t0)*(control-start)+t0*(end-control)).normalized;
                Vector3 db=((1-t1)*(control-start)+t1*(end-control)).normalized;
                Vector3 na=new Vector3(-da.y,da.x,0),nb=new Vector3(-db.y,db.x,0);
                float wa=width*Mathf.Pow(Mathf.Max(0,Mathf.Sin(t0*Mathf.PI)),.75f);
                float wb=width*Mathf.Pow(Mathf.Max(0,Mathf.Sin(t1*Mathf.PI)),.75f);
                q=SoftSegment(layer,q,a,b,na,nb,wa,wb,color,toLocal);
            }
            return q;
        }

        int Ring(Layer layer,int q,int steps,Vector3 center,float rx,float ry,float width,Color color,float start,float sweep,Matrix4x4 toLocal)
        {
            for(int i=0;i<steps;i++)
            {
                float t0=(float)i/steps,t1=(float)(i+1)/steps;
                float aa=start+t0*sweep,ab=start+t1*sweep;
                Vector3 a=center+new Vector3(Mathf.Cos(aa)*rx,Mathf.Sin(aa)*ry,0);
                Vector3 b=center+new Vector3(Mathf.Cos(ab)*rx,Mathf.Sin(ab)*ry,0);
                Vector3 na=new Vector3(Mathf.Cos(aa)/rx,Mathf.Sin(aa)/ry,0).normalized;
                Vector3 nb=new Vector3(Mathf.Cos(ab)/rx,Mathf.Sin(ab)/ry,0).normalized;
                float wa=width*Mathf.Sin(t0*Mathf.PI),wb=width*Mathf.Sin(t1*Mathf.PI);
                q=SoftSegment(layer,q,a,b,na,nb,wa,wb,color,toLocal);
            }
            return q;
        }

        int SoftSegment(Layer layer,int q,Vector3 a,Vector3 b,Vector3 na,Vector3 nb,float wa,float wb,Color color,Matrix4x4 toLocal)
        {
            Color zero=color;zero.a=0;
            Quad(layer,q++,a-na*wa,b-nb*wb,b-nb*wb*.25f,a-na*wa*.25f,zero,zero,color,color,toLocal);
            Quad(layer,q++,a-na*wa*.25f,b-nb*wb*.25f,b+nb*wb*.25f,a+na*wa*.25f,color,color,color,color,toLocal);
            Quad(layer,q++,a+na*wa*.25f,b+nb*wb*.25f,b+nb*wb,a+na*wa,color,color,zero,zero,toLocal);
            return q;
        }

        void Quad(Layer layer, int index, Vector3 a, Vector3 b, Vector3 c, Vector3 d,
            Color ca, Color cb, Color cc, Color cd, Matrix4x4 toLocal)
        {
            a.z = b.z = c.z = d.z = owner.position.z - .002f;
            int v = index * 4;
            layer.Vertices[v] = toLocal.MultiplyPoint3x4(a);
            layer.Vertices[v + 1] = toLocal.MultiplyPoint3x4(b);
            layer.Vertices[v + 2] = toLocal.MultiplyPoint3x4(c);
            layer.Vertices[v + 3] = toLocal.MultiplyPoint3x4(d);
            layer.Colors[v] = ca; layer.Colors[v + 1] = cb; layer.Colors[v + 2] = cc; layer.Colors[v + 3] = cd;
        }
        void RenderSparks(float now, Matrix4x4 toLocal)
        {
            LiveSparks = 0;
            for (int i = 0; i < SparkCapacity; i++)
            {
                var p = sparks[i]; float age = now - p.Born;
                if (!p.Live || age < 0f || age >= p.Life)
                {
                    if (age >= p.Life) { p.Live = false; sparks[i] = p; }
                    ClearQuad(sparkBody, i); ClearQuad(sparkGlow, i); continue;
                }
                LiveSparks++;
                float t = age / p.Life, drag = (1f - Mathf.Exp(-p.Drag * age)) / p.Drag;
                Vector3 at = p.At + p.Velocity * drag + Vector3.down * (.5f * p.Gravity * age * age);
                float fade = Mathf.Clamp01(age / .018f) * Mathf.Pow(1f - t, 1.45f);
                float size = p.Size * Mathf.Lerp(1f, .44f, t);
                Color color = t < .17f
                    ? Color.Lerp(new Color(1f, .94f, .77f), new Color(.95f, .73f, .46f), t / .17f)
                    : Color.Lerp(new Color(.95f, .73f, .46f), new Color(.51f, .36f, .71f), (t - .17f) / .83f);
                color.g *= Mathf.Lerp(.80f, 1.10f, p.Warmth); color.a = .92f * fade;
                Place(sparkBody, i, at, size, size * p.Stretch, p.Turn + age * p.Spin, color, toLocal);
                Place(sparkGlow, i, at, size * 2.6f, size * (2f + p.Stretch * .5f), 0f, new Color(.85f, .62f, .94f, .25f * fade), toLocal);
            }
            if (LiveSparks > 0) { Upload(sparkGlow, 2); Upload(sparkBody, 5); }
            else { sparkBody.Renderer.enabled = false; sparkGlow.Renderer.enabled = false; }
        }

        void Place(Layer layer, int quad, Vector3 at, float width, float height, float angle, Color color, Matrix4x4 toLocal)
        {
            float radians = angle * Mathf.Deg2Rad, c = Mathf.Cos(radians), s = Mathf.Sin(radians);
            Vector3 x = new Vector3(c, s, 0f) * width * .5f, y = new Vector3(-s, c, 0f) * height * .5f;
            // Drawing in front of the body is established by sorting, not by
            // changing the native strike collider or moving its parent object.
            at.z = owner.position.z - .002f; int b = quad * 4;
            layer.Vertices[b] = toLocal.MultiplyPoint3x4(at - x - y);
            layer.Vertices[b + 1] = toLocal.MultiplyPoint3x4(at + x - y);
            layer.Vertices[b + 2] = toLocal.MultiplyPoint3x4(at + x + y);
            layer.Vertices[b + 3] = toLocal.MultiplyPoint3x4(at - x + y);
            for (int n = 0; n < 4; n++) layer.Colors[b + n] = color;
        }
        static void ClearQuad(Layer layer, int quad)
        {
            int b = quad * 4; for (int n = 0; n < 4; n++) { layer.Vertices[b + n] = Vector3.zero; layer.Colors[b + n] = Color.clear; }
        }
        void Upload(Layer layer, int order)
        {
            layer.Mesh.vertices = layer.Vertices; layer.Mesh.colors = layer.Colors; layer.Mesh.RecalculateBounds();
            layer.Renderer.sortingLayerID = skin.sortingLayerID; layer.Renderer.sortingOrder = skin.sortingOrder + order;
            layer.Object.layer = skin.gameObject.layer; layer.Renderer.enabled = true;
        }
        static float Fade(float age, float rise, float hold, float end)
        {
            if (age < 0f || age >= end) return 0f;
            return Mathf.Clamp01(age / rise) * (age <= hold ? 1f : 1f - Smooth(Mathf.Clamp01((age - hold) / (end - hold))));
        }
        static float Smooth(float t) => t * t * (3f - 2f * t);
        float Range(float a, float b)
        {
            sequence ^= sequence << 13; sequence ^= sequence >> 17; sequence ^= sequence << 5;
            return a + (b - a) * ((sequence & 0x00FFFFFFu) / 16777216f);
        }
        static bool Finite(Vector3 p) => !(float.IsNaN(p.x) || float.IsInfinity(p.x) || float.IsNaN(p.y) || float.IsInfinity(p.y) || float.IsNaN(p.z) || float.IsInfinity(p.z));

        internal void Reset()
        {
            previousPhase = HostActionPhase.None; previousActionAge = 0f; previousTime = float.NegativeInfinity;
            strikeIssued = impactIssued = false; currentSlash = -1; LiveSparks = 0; impactBorn = float.NegativeInfinity;
            for (int i = 0; i < sparks.Length; i++) sparks[i].Live = false;
            foreach (var s in slashes) if (s != null) { s.Live = s.Follow = false; foreach (var l in s.Layers) if (l != null && l.Renderer) l.Renderer.enabled = false; }
            Hide(charge); Hide(chargeLines); Hide(impact); Hide(impactPetals); Hide(impactRings); Hide(sparkBody); Hide(sparkGlow);
        }
        static void Hide(Layer layer) { if (layer != null && layer.Renderer) layer.Renderer.enabled = false; }
        public void Dispose()
        {
            if (disposed) return; Reset(); disposed = true; ready = false;
            foreach (var s in slashes) if (s != null) foreach (var layer in s.Layers) if (layer != null) Destroy(layer.Mesh);
            foreach (var layer in new[] { charge, chargeLines, impact, impactPetals, impactRings, sparkBody, sparkGlow }) if (layer != null) Destroy(layer.Mesh);
            foreach (var m in materials) Destroy(m); foreach (var t in textures) Destroy(t);
            materials.Clear(); textures.Clear(); Destroy(root); root = null;
        }
        static void Destroy(UnityEngine.Object value)
        {
            if (!value) return; if (Application.isPlaying) UnityEngine.Object.Destroy(value); else UnityEngine.Object.DestroyImmediate(value);
        }
    }
}
