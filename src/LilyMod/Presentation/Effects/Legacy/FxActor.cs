// EL 攻击特效系统 v3 —— 自研粒子模拟 + MeshRenderer 渲染
//
// 使用自研粒子模拟和 MeshRenderer。已核实 HK 打包 Legacy Shaders/Particles/Additive。
// 旧版本因读取 Shader 名称字段错误而误判缺失；刀光现使用加法材质并记录运行时支持情况。
//
// 粒子参数全部来自 EL 原版 dump（FxPsData.cs，六发射器结构 ps_s5000_*）：
//   Distortion(扭曲) / Liquid(液体) / Dust(碎片) / LineShadow(刀光影) / LineLight(刀光) / Main(主体)
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    [DefaultExecutionOrder(200)]
    public class FxActor : MonoBehaviour
    {
        public static FxActor Instance { get; private set; }

        const float ArcMeshScale = 100f;   // EL 弧光 Size 是相对 mesh 倍率（mesh ≈100UE）
        const float UeToHk = 1f / 200f;    // 1 HK unit ≈ 200 UE
        // EL 技能时间轴 Scale3D = (2.8,1,2)（ca_s5000_attack_inplace_01~03 实测），
        // 刀光四边形尺寸 = 100UE mesh × StartSize × 该缩放 ÷ 200 → HK 单位
        const float SkillScaleX = 2.8f;
        const float SkillScaleZ = 2.0f;

        int _attackId, _particleId, _traceLines, _lastTraceFrame = -1;
        StreamWriter _trace;
        void TraceFx(string text)
        {
            if (_traceLines >= 24000) return;
            try
            {
                if (_trace == null)
                {
                    string path = Path.Combine(Path.GetDirectoryName(typeof(FxActor).Assembly.Location),
                        "fx-trace-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + GetInstanceID() + ".log");
                    _trace = new StreamWriter(path, false) { AutoFlush = true };
                    ModLog.Info("逐刀特效日志: " + path);
                }
                _trace.WriteLine("frame=" + Time.frameCount + " time=" + Time.time.ToString("F4") +
                    " owner=" + GetInstanceID() + " attack=" + _attackId + " " + text);
                _traceLines++;
            }
            catch (Exception e) { ModLog.Warn("特效追踪写入失败: " + e.Message); _traceLines = 24000; }
        }

        class Emitter
        {
            public FxPsData.Em cfg;
            public float startT;
            public float acc;
            public int burstLeft;
            public bool done;
        }

        class Group
        {
            public GameObject go;
            public int attackId;
            public Emitter[] ems;
            public float endAt;
            public float facing = 1f;
            public bool air;
        }

        class P
        {
            public GameObject go;
            public MeshRenderer mr;
            public Material mat;
            public Vector3 pos, vel;
            public float age, life;
            public int bornFrame, knightGeneration;
            public bool originalKnight;
            public float visualRate = 1f;
            public Mesh bladeMesh;
            public readonly Color[] bladeColors = new Color[4];
            public readonly Vector2[] bladeUv = new Vector2[4];
            public readonly Vector3[] bladeVertices = new Vector3[4];
            public float sx, sy;
            public Color c0, c1;
            public float a0, a1;
            public float rot0, rot1, rot;
            public bool local;      // 弧光层（尺寸曲线不同）
            public bool blade;      // 刀光层：用底边轴心 quad（还原 EL S_VerticalPlane_OS01 的扫掠 pivot）
            public bool followSwing;// 挥砍轨迹层：每帧跟随骑士剑尖（SwingPoint/SwingDir）更新圆心/半径/角度
            public bool anchorSword;// 刀光锚在剑骨世界坐标上（EL bUseLocalSpace 行为）：
                                    // 出生时记录剑骨位置，之后每帧把底边中点钉到剑骨当前位置，
                                    // 剑扫过哪里光就扫过哪里 → 挥砍动画感 + 跟剑绑定。
                                    // 旧实现出生后原地站立 0.16~0.4s 就消失 = “直接出现直接消失”
            public Vector3 anchorOffset; // 剑锚偏移（相对出生时剑骨位置，世界偏移，出生时记录一次）
            public bool anchorSnapped;   // 是否已经吸附到剑骨（首帧剑骨未就绪时先等，就绪那一帧直接对位）
            public Vector3 smoothPos;    // 平滑跟随位置（拖尾滞后用：拖影层比白芯层更滞后 → 扇形残影）
            public float lagT;           // 跟随时间常数（秒），越大越滞后
            public float baseSwordAng;   // 上一帧剑角，逐帧展开避免180度边界跳变
            public float swordTurn;
            public string swordSource;
            public float rotSpin;   // 自旋累积量（EL RotRate 只再转几度，相对剑向叠加）
            public float rotOfs;    // 相对带中心的角偏移（拖影层滞后用）
            public float sweep;     // 扫掠方向 ±1（0=未锁定，首帧有效挥砍时锁定）
            public float sizeMul;   // 层尺寸倍率（拖影 1.04 / 边光 1.09 / 主弧 1.0）
            public float range;     // 生成时的攻击范围倍率
            public int blSeg = -1;  // 刀光层所属段（FxBladeData.All 索引）
            public int blIdx = -1;  // 该段内第几层
            public bool active;
            public int id, attackId;
            public string texture;
        }

        // ---------------- 挥砍飘带（EL 刀痕：沿剑尖真实轨迹、前缘厚尾巴细、透视压扁）----------------
        class SwingLayer
        {
            public GameObject go; public Mesh mesh; public MeshRenderer mr; public Material mat;
            public float widthMul, radMul, lag, alpha; public Color tint;
            public Vector3[] v; public Vector2[] uv; public Color[] col; public int[] tri;
        }
        class Swing
        {
            public SwingLayer[] layers;
            public float lead, tail, startLead, radius, s, age, life, idle, range, facing;
            public bool sKnown, fallback, active;
            public float fbFrom, fbTo;
        }
        readonly List<Swing> _swings = new List<Swing>();
        Material _matRibbon, _matRibbonSoft;
        const float Squash = 0.62f;     // 挥砍平面倾斜 → 竖直方向压扁（透视）
        const int Seg = 32;
        const float MaxSpan = 175f;     // 尾巴最多拖多长（度）

        readonly List<Group> _live = new List<Group>();
        readonly List<Group> _idle = new List<Group>();
        readonly List<P> _parts = new List<P>();
        readonly Dictionary<string, Material> _proto = new Dictionary<string, Material>();
        Texture2D[] _texes;
        // 刀光三层用**带发光的 EL 原版贴图**（t_blade_* = t_sword* 加 alpha 增强 + 外发光，补偿 HK 无 bloom）；
        // 其余辅助贴图用裁剪版（居中到 alpha 包围盒，火花/液体粒子 quad 是中心轴心）
        // 刀光三层必须用 EL 原版整图（512×256 全 UV），不能用 *_c 裁剪版：
        // 裁剪会改变 UV 映射，swoosh 在四边形里的位置/朝向会整体跑掉。
        readonly string[] _texNames = { "t_sword01", "t_sword02", "t_sword03", "t_sword04",
                                       "t_liquid_c", "t_hahen100_a_c", "t_ballsoft_g_c", "t_mowa11_g_c", "t_ring_c",
                                       "t_sword01_staff_main", "t_sword02_staff_linelight", "t_sword02_staff_lineshadow",
                                       "t_sword03_staff_main", "t_sword04_staff_linelight", "t_sword04_staff_lineshadow" };
        KnightLiveMaterial _knightMaterials;
        Material _template;
        Material _matArc;
        Material _matArcGlow;         // 程序生成月牙的材质（pogo 专用）
        Mesh _quad;
        Mesh _quadBlade;              // 底边中点轴心 quad（对齐 EL S_VerticalPlane_OS01）
        KnightActor _knight;      // 刀光要跟着他的剑走
        string _sortLayer;
        int _sortOrder;
        bool _ready, _loggedSlash, _loggedHit, _loggedArc;

        public static FxActor Create(Transform hero, string fxDir, KnightActor knight = null)
        {
            if (Instance != null) { Destroy(Instance.gameObject); Instance = null; }
            var go = new GameObject("LilyFx");
            DontDestroyOnLoad(go);
            var f = go.AddComponent<FxActor>();
            if (!f.Init(fxDir, hero)) { Destroy(go); return null; }
            f._knight = knight;
            Instance = f;
            return f;
        }

        bool Init(string fxDir, Transform hero)
        {
            try
            {
                _texes = new Texture2D[_texNames.Length];
                for (int i = 0; i < _texNames.Length; i++)
                {
                    var p = Path.Combine(fxDir, _texNames[i] + ".png");
                    if (!File.Exists(p)) { ModLog.Warn("特效贴图缺失: " + _texNames[i]); continue; }
                    var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                    // 文件名用裁剪版 *_c.png，贴图名注册为原名（FxPsData 里写的是原名）
                    if (LilyActor.LoadPngStatic(tex, File.ReadAllBytes(p)))
                    {
                        tex.name = _texNames[i].EndsWith("_c") ? _texNames[i].Substring(0, _texNames[i].Length - 2) : _texNames[i];
                        // Keep original mask pixels. Procedural recolouring destroys material semantics.
                        tex.wrapMode = TextureWrapMode.Clamp;
                        tex.filterMode = FilterMode.Bilinear;
                        _texes[i] = tex;
                    }
                }
                if (_texes[0] == null) { ModLog.Warn("弧光贴图缺失，特效初始化失败"); return false; }

                var src = hero != null ? hero.GetComponent<MeshRenderer>() : null;
                _template = src != null ? src.sharedMaterial : null;
                if (_template != null)
                    ModLog.Info("特效材质模板: " + _template.shader.name);
                if (src != null) { _sortLayer = src.sortingLayerName; _sortOrder = src.sortingOrder + 3; }
                else _sortOrder = 3;

                _quad = BuildQuad();
                _quadBlade = BuildBladeQuad();
                _knightMaterials = new KnightLiveMaterial(fxDir);

                // 刀光月牙：EL 的 t_sword* 是细火花线（alpha 覆盖 6%~17%），
                // 撑多大都只是一条细缝 → 视觉上永远"小弧形"。
                // 改为运行时程序化生成一张真正的厚月牙（白热芯 → 橙 → 深红 + 外辉光）。
                var arcTex = BuildArcTexture(320, false);
                var arcGlow = BuildArcTexture(320, false);
                _matArc = MakeMat(arcTex);
                _matArcGlow = MakeMat(arcGlow);
                if (_matArc == null) ModLog.Warn("程序化月牙材质创建失败，刀光将不可用");

                _ready = true;
                ModLog.Info("EL 烈焰特效 v4.2 就绪（程序化厚月牙 + 自研粒子，layer=" + _sortLayer + " order=" + _sortOrder +
                            " 主弧=" + (_matArc != null) + " 辉光=" + (_matArcGlow != null) + "）");
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("特效初始化失败: " + e);
                return false;
            }
        }

        Material MakeMat(Texture2D tex)
        {
            if (tex == null) return null;
            if (_template != null)
            {
                var m = new Material(_template) { mainTexture = tex, color = Color.white };
                if (m.HasProperty("_FlashAmount")) m.SetFloat("_FlashAmount", 0f);
                return m;
            }
            Shader sh = Shader.Find("Sprites/Default-ColorFlash");
            if (sh == null) sh = Shader.Find("Sprites/Default");
            if (sh == null) return null;
            return new Material(sh) { mainTexture = tex, color = Color.white };
        }

        static Mesh BuildQuad()
        {
            var m = new Mesh { name = "FxQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 1, 2, 2, 1, 3 };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// EL S_VerticalPlane_OS01 同款网格：1×1 正方形，轴心在**底边中点**。
        /// ExtendedBounds Origin=(0,0,50) Extent=(50,0,50) 实锤 pivot 在底边。
        /// 刀光 quad 绕底边中点旋转 = 绕骑士身体扫掠，而不是绕弧心自转。
        /// </summary>
        static Mesh BuildBladeQuad()
        {
            var m = new Mesh { name = "FxBladeQuad" };
            m.vertices = new[]
            {
                new Vector3(-0.5f, 0f, 0f), new Vector3(0.5f, 0f, 0f),
                new Vector3(-0.5f, 1f, 0f), new Vector3(0.5f, 1f, 0f)
            };
            m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(0, 1), new Vector2(1, 1) };
            m.triangles = new[] { 0, 1, 2, 2, 1, 3 };
            m.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            m.RecalculateBounds();
            return m;
        }

        /// <summary>
        /// 张角 ±78°，厚度沿角度按 sin 曲线收成两头尖的月牙。
        /// 颜色：带中心白热 → 边缘橙 → 带外深红，带外还有一圈很淡的辉光。
        /// 这样一张 quad 就是一片"厚月牙"，不再依赖 EL 的细火花线贴图。
        /// </summary>
        static Texture2D BuildArcTexture(int n, bool soft)
        {
            var tex = new Texture2D(n, n, TextureFormat.RGBA32, false, false);
            tex.name = soft ? "fx_arc_glow" : "fx_arc_proc";
            tex.wrapMode = TextureWrapMode.Clamp;
            tex.filterMode = FilterMode.Bilinear;
            var px = new Color32[n * n];

            const double R = 0.390;              // 弧半径（贴图归一化）
            const double HALF = 1.361;           // 半张角 78°
            const double TMAX = 0.215;           // 最大厚度

            for (int y = 0; y < n; y++)
            {
                double v = (y + 0.5) / n - 0.5;
                for (int x = 0; x < n; x++)
                {
                    double u = (x + 0.5) / n - 0.5;
                    double r = Math.Sqrt(u * u + v * v);
                    double th = Math.Atan2(v, u);
                    double a = 0, cr = 0, cg = 0, cb = 0;

                    if (th > -HALF && th < HALF)
                    {
                        double s = (th + HALF) / (2 * HALF);
                        double taper = Math.Pow(Math.Sin(s * Math.PI), 0.5);   // 两头收尖
                        double half = Math.Max(0.0035, TMAX * taper * (soft ? 2.1 : 0.5));
                        double d = Math.Abs(r - R) / half;                     // 0=带中心 1=带边

                        if (soft)
                        {
                            // 柔化版：同半径的宽高斯辉光，用于主弧底衬（不会变成第二条弧）
                            a = Math.Exp(-d * d * 2.0) * 0.72 * taper;
                            cr = 1.00; cg = 0.30; cb = 0.08;
                        }
                        else if (d < 1.0)
                        {
                            a = Math.Pow(1.0 - d, 0.55) * (0.62 + 0.38 * taper);
                            if (d < 0.30)
                            {
                                double t = d / 0.30;
                                cr = 1.0; cg = 0.97 - 0.33 * t; cb = 0.88 - 0.70 * t;   // 白热
                            }
                            else
                            {
                                double t = (d - 0.30) / 0.70;
                                cr = 1.00 - 0.28 * t;
                                cg = 0.64 - 0.54 * t;
                                cb = 0.18 - 0.16 * t;                                    // 橙 → 深红
                            }
                        }
                        else
                        {
                            double over = d - 1.0;
                            a = Math.Exp(-over * over * 10.0) * 0.26 * taper;         // 带外辉光
                            cr = 0.82; cg = 0.14; cb = 0.03;
                        }
                    }

                    px[y * n + x] = new Color32(
                        (byte)(Mathf.Clamp01((float)cr) * 255f),
                        (byte)(Mathf.Clamp01((float)cg) * 255f),
                        (byte)(Mathf.Clamp01((float)cb) * 255f),
                        (byte)(Mathf.Clamp01((float)a) * 255f));
                }
            }
            tex.SetPixels32(px);
            tex.Apply(false, false);
            return tex;
        }

        readonly Dictionary<string, Vector2> _bladeCenters = new Dictionary<string, Vector2>();
        readonly Dictionary<string, float> _bladeAxes = new Dictionary<string, float>();

        Texture2D BuildLayeredBlade(Texture2D source)
        {
            int w = source.width, h = source.height;
            var src = source.GetPixels();
            float mass = 0f, cx = 0f, cy = 0f;
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++)
            { float a = src[y*w+x].a; mass += a; cx += a*x; cy += a*y; }
            cx /= Mathf.Max(mass, 0.001f); cy /= Mathf.Max(mass, 0.001f);
            _bladeCenters[source.name] = new Vector2(cx/w - 0.5f, cy/h);
            float xx=0f, yy=0f, xy=0f;
            for (int y=0;y<h;y++) for(int x=0;x<w;x++)
            { float a=src[y*w+x].a, dx=(x-cx)/w*2f, dy=(y-cy)/h*0.6f; xx+=a*dx*dx; yy+=a*dy*dy; xy+=a*dx*dy; }
            _bladeAxes[source.name] = 0.5f*Mathf.Atan2(2f*xy,xx-yy)*Mathf.Rad2Deg;
            // 在同一张纹理内恢复暖白芯、橙色柔光、红色尾部，不增加独立刀光对象。
            var pixels = new Color[src.Length];
            for (int y=0;y<h;y++) for(int x=0;x<w;x++)
            {
                float halo=0f;
                for(int oy=-3;oy<=3;oy++) for(int ox=-3;ox<=3;ox++)
                    halo += src[Mathf.Clamp(y+oy*2,0,h-1)*w+Mathf.Clamp(x+ox*2,0,w-1)].a/49f;
                float core=src[y*w+x].a;
                float a=Mathf.Clamp01(core+halo*0.8f);
                float hot=core/Mathf.Max(0.001f,core+halo*0.8f);
                Color rgb=Color.Lerp(new Color(1f,0.09f,0.015f),new Color(1f,0.85f,0.58f),hot);
                rgb.a=a; pixels[y*w+x]=rgb;
            }
            var result=new Texture2D(w,h,TextureFormat.RGBA32,false,false);
            result.name=source.name; result.wrapMode=TextureWrapMode.Clamp;
            result.SetPixels(pixels); result.Apply();
            return result;
        }

        Material Proto(string texName)
        {
            if (_proto.TryGetValue(texName, out var m)) return m;
            var tex = Array.Find(_texes, t => t != null && t.name == texName);
            if (tex == null)
            {
                ModLog.Warn("跳过缺失特效贴图，禁止替换成刀光: " + texName);
                return null;
            }
            if (texName.StartsWith("t_sword", StringComparison.Ordinal))
            {
                // MI_Sword01..04 explicitly override BLEND_Translucent.
                // Sprite shader approximates blending only, not M_AtkBase or UE tonemapping.
                var translucent = Shader.Find("Sprites/Default");
                if (translucent == null || !translucent.isSupported)
                { ModLog.Warn("Blade translucent shader unavailable: " + texName); return null; }
                m = new Material(translucent) { mainTexture = tex, color = Color.white };
                _proto[texName] = m;
                ModLog.Info("Blade translucent approximation: " + texName);
                return m;
            }
            if (_template != null)
            {
                m = new Material(_template) { mainTexture = tex, color = Color.white };
                if (m.HasProperty("_FlashAmount")) m.SetFloat("_FlashAmount", 0f);
            }
            else
            {
                Shader sh = Shader.Find("Sprites/Default-ColorFlash");
                if (sh == null) sh = Shader.Find("Sprites/Default");
                if (sh == null) return null;
                m = new Material(sh) { mainTexture = tex, color = Color.white };
            }
            _proto[texName] = m;
            ModLog.Info("辅助粒子材质: requested=" + texName + " actual=" + tex.name + " shader=" + m.shader.name);
            return m;
        }

        // ---------------- 对外 API ----------------

        public void SpawnSlash(int comboIdx, bool air, Vector3 at, float facing, string attackDir, bool pogo = false)
        {
            if (!_ready || !LilyPlugin.AttackFx) return;
            // 莉莉自身攻击（含 pogo）不产生视觉；所有附属碎片也从骑士剑位发射。
            if (pogo || _knight == null || !_knight.Ready) return;
            at = _knight.SwordValid ? _knight.SwordPos :
                _knight.transform.position + new Vector3(0.5f * facing, 0.4f, 0f);
            _attackId++;
            TraceFx("BEGIN segment=" + comboIdx + " air=" + air + " facing=" + facing +
                " swordValid=" + _knight.SwordValid + " sword=" + _knight.SwordPos.ToString("F3") +
                " angle=" + _knight.SwordAngle + " caller=" + Environment.StackTrace.Replace('\n', '|'));
            // 不仅统计本控制器：捕获其他实例、原版攻击对象及孤儿渲染器。
            foreach (var r in UnityEngine.Object.FindObjectsOfType<Renderer>())
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.forceRenderingOff) continue;
                var material = r.sharedMaterial;
                string tex = material != null && material.mainTexture != null ? material.mainTexture.name : "";
                string name = r.gameObject.name;
                if (name.IndexOf("slash", StringComparison.OrdinalIgnoreCase) < 0 &&
                    !name.StartsWith("FxP") && !IsBladeTexture(tex)) continue;
                TraceFx("RENDERER id=" + r.GetInstanceID() + " name=" + name + " tex=" + tex +
                    " pos=" + r.transform.position.ToString("F3") + " parent=" +
                    (r.transform.parent != null ? r.transform.parent.name : "<root>"));
            }
            // User override: airborne D/E reuse ground visual presets only.
            // Animation, strike timing and damage remain on the airborne actor timeline.
            if (air && comboIdx >= 3) air = false;
            var table = Pick(comboIdx, air);
            if (table == null) return;

            float rot = 0f;
            bool up = string.Equals(attackDir, "upward", StringComparison.OrdinalIgnoreCase);
            bool dn = string.Equals(attackDir, "downward", StringComparison.OrdinalIgnoreCase);
            if (up) rot = 90f;
            else if (dn) rot = -90f;

            // Previous source particles finish their own lifetimes; never truncate on next attack.

            // 一次挥砍使用共用姿态的三层材质，而非三道独立飞行的刀光。
            SpawnArc(comboIdx, air, at, facing, rot, pogo, table);
            // Knight refraction is emitted by SpawnArc from the same visual pivot.
            // Do not spawn a second, unscaled patch at the old attack-front anchor.

            // Liquid remains in the existing simulator; Dust uses full source curves above.
            var g = GetGroup(table.Length);
            g.attackId = _attackId;
            g.go.transform.position = at;
            g.go.transform.rotation = Quaternion.Euler(0f, 0f, up ? -90f : (dn ? 90f : 0f));
            g.facing = facing >= 0f ? 1f : -1f;
            g.air = air;
            g.ems = new Emitter[table.Length];
            float maxT = 0f;
            for (int i = 0; i < table.Length; i++)
            {
                if (table[i].local || IsBladeTexture(table[i].tex) || table[i].tex.StartsWith("t_hahen"))
                {
                    // 旧表的非local扭曲替代层也用了剑纹理，会持续喷射随机朝向的小刀光。
                    // 所有剑纹理只能由 SpawnBlade 创建，普通粒子只保留液体/碎片。
                    g.ems[i] = new Emitter { cfg = table[i], done = true };
                    continue;
                }
                g.ems[i] = new Emitter
                {
                    cfg = table[i],
                    startT = Time.time,
                    burstLeft = table[i].burst,
                    done = false,
                };
                maxT = Mathf.Max(maxT, table[i].delay + table[i].dur + table[i].life1 + 0.1f);
            }
            g.endAt = Time.time + Mathf.Max(maxT, 0.1f);
            _live.Add(g);
            if (!_loggedSlash)
            {
                _loggedSlash = true;
                ModLog.Info("首发烈焰 v4: idx=" + comboIdx + " air=" + air + " pos=" + at +
                            " 层数=" + table.Length + " 月牙材质=" + (_matArc != null ? "ok" : "null"));
            }
        }

        public void SpawnHit(Vector3 at, float facing, string attackDir)
        {
            if (!_ready || !LilyPlugin.AttackFx) return;
            if (!_loggedHit)
            {
                _loggedHit = true;
                ModLog.Info("首发命中 v3: pos=" + at);
            }
            // 命中冲击：14 颗速度扩散的火球（EL ps_hit_common）
            int n = 14;
            for (int i = 0; i < n; i++)
            {
                float ang = UnityEngine.Random.Range(0f, 360f) * Mathf.Deg2Rad;
                float sp = UnityEngine.Random.Range(0.6f, 1.8f);
                var p = Rent();
                if (p == null) return;
                ResetShape(p);
                p.pos = at;
                p.vel = new Vector3(Mathf.Cos(ang) * sp, Mathf.Sin(ang) * sp, 0f);
                p.age = 0f;
                p.life = UnityEngine.Random.Range(0.12f, 0.22f);
                float sz = UnityEngine.Random.Range(0.35f, 0.6f);
                p.sx = sz; p.sy = sz;
                p.c0 = new Color(1f, 0.55f, 0.3f, 0.9f);
                p.c1 = new Color(0.6f, 0.08f, 0.02f, 0f);
                p.a0 = 0.9f; p.a1 = 0f;
                p.rot0 = p.rot1 = 0f; p.rot = UnityEngine.Random.Range(0f, 360f);
                p.local = false;
                SetMat(p, "t_ballsoft_g");
                p.active = true;
                p.go.SetActive(true);
            }
        }

        FxPsData.Em[] Pick(int idx, bool air)
        {
            if (air)
            {
                if (idx == 0) return FxPsData.Air0;
                if (idx == 1) return FxPsData.Air1;
                return FxPsData.Air2;
            }
            if (idx <= 0) return FxPsData.Ground0;
            if (idx == 1) return FxPsData.Ground1;
            if (idx == 2) return FxPsData.Ground2;
            if (idx == 3) return FxPsData.Ground3;
            return FxPsData.Ground4;
        }

        // ---------------- 粒子池 ----------------

        P Rent()
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                if (!_parts[i].active) return _parts[i];
            }
            var go = new GameObject("FxP");
            DontDestroyOnLoad(go);
            var mf = go.AddComponent<MeshFilter>();
            mf.sharedMesh = _quad;
            var p = new P { go = go, mr = go.AddComponent<MeshRenderer>() };
            p.mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            p.mr.receiveShadows = false;
            if (!string.IsNullOrEmpty(_sortLayer)) p.mr.sortingLayerName = _sortLayer;
            go.SetActive(false);
            _parts.Add(p);
            return p;
        }

        void SetMat(P p, string tex)
        {
            var proto = Proto(tex);
            if (proto == null) return;
            if (p.mat != null) Destroy(p.mat);
            p.mat = new Material(proto);
            SetParticleColor(p, new Color(p.c0.r, p.c0.g, p.c0.b, p.a0));
            p.mr.sharedMaterial = p.mat;
            p.mr.sortingOrder = _sortOrder;
        }

        /// <summary>粒子从池里取出时清掉上一位使用者的形状/跟随状态（否则刀光留在普通粒子上或反之）。</summary>
        void ResetShape(P p)
        {
            p.originalKnight = false;
            p.visualRate = 1f;
            p.followSwing = false;
            p.anchorSword = false;
            p.blade = false;
            p.sweep = 0f;
            p.rotOfs = 0f;
            p.sizeMul = 1f;
            p.local = false;
            p.blSeg = -1;
            p.blIdx = -1;
            var mf = p.go.GetComponent<MeshFilter>();
            if (mf != null) mf.sharedMesh = _quad;
        }

        void Release(P p)
        {
            TraceFx("END particle=" + p.id + " sourceAttack=" + p.attackId + " tex=" + p.texture +
                " age=" + p.age.ToString("F3") + " reason=" + (p.age >= p.life ? "expired" : "replaced"));
            p.active = false;
            p.followSwing = false;
            p.anchorSword = false;
            p.blade = false;
            p.sweep = 0f;
            p.rotOfs = 0f;
            p.sizeMul = 1f;
            p.local = false;
            p.go.SetActive(false);
        }

        Group GetGroup(int n)
        {
            Group g = null;
            for (int i = _idle.Count - 1; i >= 0; i--)
            {
                if (_idle[i].ems == null || _idle[i].ems.Length == n) { g = _idle[i]; _idle.RemoveAt(i); break; }
            }
            if (g == null)
            {
                var go = new GameObject("FxGroup");
                DontDestroyOnLoad(go);
                g = new Group { go = go };
            }
            g.go.SetActive(true);
            g.go.transform.localScale = Vector3.one;
            return g;
        }

        // ---------------- 每帧：发射 + 模拟 ----------------

        void LateUpdate()
        {
            if (!_ready) return;
            float dt = Time.deltaTime;
            if (dt > 0.05f) dt = 0.05f;

            for (int gi = _live.Count - 1; gi >= 0; gi--)
            {
                var g = _live[gi];
                for (int ei = 0; ei < g.ems.Length; ei++)
                {
                    var em = g.ems[ei];
                    if (em.done) continue;
                    float t = Time.time - em.startT - em.cfg.delay;
                    if (t < 0f) continue;
                    if (t > em.cfg.dur + 0.01f) { em.done = true; continue; }

                    // 首发爆发
                    while (em.burstLeft > 0)
                    {
                        SpawnParticle(g, em.cfg, Time.time, 0f);
                        em.burstLeft--;
                    }
                    // 持续发射（液体/碎屑密度压低：原版密度叠在红焰上会显得"乱"）
                    if (em.cfg.rate > 0f)
                    {
                        float dens = 1f;
                        if (em.cfg.tex != null && em.cfg.tex.StartsWith("t_liquid")) dens = 0.40f;
                        else if (em.cfg.tex != null && em.cfg.tex.StartsWith("t_hahen")) dens = 0.65f;
                        em.acc += em.cfg.rate * dens * dt;
                        while (em.acc >= 1f)
                        {
                            SpawnParticle(g, em.cfg, Time.time, 0f);
                            em.acc -= 1f;
                        }
                    }
                }
                if (Time.time >= g.endAt)
                {
                    for (int k = 0; k < g.ems.Length; k++) g.ems[k].done = true;
                    g.go.SetActive(false);
                    _live.RemoveAt(gi);
                    _idle.Add(g);
                }
            }

            UpdateParticles(dt);
            if (_lastTraceFrame != Time.frameCount)
            {
                _lastTraceFrame = Time.frameCount;
                int blades = 0;
                foreach (var p in _parts)
                {
                    if (!p.active || !p.blade) continue;
                    blades++;
                    TraceFx("POSE particle=" + p.id + " sourceAttack=" + p.attackId + " tex=" + p.texture +
                        " pos=" + p.pos.ToString("F3") + " angle=" + p.rot.ToString("F2") +
                        " age=" + p.age.ToString("F3") + " life=" + p.life.ToString("F3") +
                        " swordValid=" + (_knight != null && _knight.SwordValid));
                }
                if (blades > 0) TraceFx("ACTIVE source-blade-layers=" + blades);
            }
        }

        /// <summary>
        /// 一次挥砍的刀光 —— 完全按 EL ps_s5000_* 三层网格刀光还原（参数取自游戏本体 unity_fx.json）：
        ///   三张底边轴心 quad（S_VerticalPlane_OS01），挂点=骑士脚底+(前方0.5,上方0.4)，
        ///   尺寸 7.0×2.5 HK，各自绕轴心按 EL 的 StartRotation + RotationRateOverLife 曲线扫掠。
        ///   贴图用 EL 原版 t_sword（已做 alpha 增强+外发光，补偿 HK 无 bloom）。
        /// 三层（EL 实参）：
        ///   LineShadow 拖影  Sword02 0.40s  暗红(0.8,0,0)→(0.05,0,0)  α0→1  起始38° -2→-0.1 rad/s
        ///   LineLight  边光  Sword02 0.16s  紫罗兰HDR(1,0,15)→红      α1      -7→-0.2 rad/s
        ///   Main       白热芯 Sword01 0.155s 白热HDR(250,20,10)→红     α1      -7→-0.2 rad/s
        /// pogo：莉莉本人下劈，维持程序化小月牙。
        /// </summary>
        void SpawnArc(int idx, bool air, Vector3 at, float facing, float rot, bool pogo, FxPsData.Em[] table)
        {
            float f = facing >= 0f ? 1f : -1f;
            float range = Mathf.Max(0.5f, LilyPlugin.AttackRangeMultiplier);

            if (pogo)
            {
                if (_matArc == null) return;
                Vector3 cp = new Vector3(at.x, at.y + 0.15f, 0f);
                float sz = 2.05f * range;
                float angp = rot - 10f;
                if (f < 0f) angp = 180f - angp;
                var pp = Rent();
                if (pp == null) return;
                ResetShape(pp);
                pp.pos = cp; pp.vel = Vector3.zero;
                pp.age = 0f; pp.life = 0.24f;
                pp.sx = sz; pp.sy = sz;
                pp.c0 = Color.white; pp.c1 = new Color(1f, 0.72f, 0.52f, 1f);
                pp.a0 = 1f; pp.a1 = 0f;
                pp.local = true; pp.blade = false;
                pp.rot0 = -3.6f * f; pp.rot1 = -0.4f * f; pp.rot = angp;
                Launch(pp, _matArc, _sortOrder + 1);
                return;
            }

            // EL 挂点：技能时间轴 Translation (100,0,80) → 脚底 + (前方 0.5, 上方 0.4)
            Vector3 pivot;
            var placement = FxBladeData.Place((air ? KnightActor.ComboAir : KnightActor.Combo)[idx]);
            if (_knight != null && _knight.Ready)
                pivot = _knight.BladeEffectAnchor(idx) + new Vector3(f * placement.x * UeToHk * KnightBladeGeometry.PresentationScale, placement.y * UeToHk * KnightBladeGeometry.PresentationScale, 0f);
            else
                pivot = new Vector3(at.x - f * 0.50f * range, at.y + 0.40f * range, 0f);

            // Use this strike's actual blade placement for emitter coordinates. Individual flecks
            // keep their own screen size and detach at birth, including on the next combo hit.
            var dustAnchor = new GameObject("KnightSourceDust");
            dustAnchor.layer = gameObject.layer;
            dustAnchor.transform.SetPositionAndRotation(pivot,Quaternion.Euler(0,0,placement.angle*f));
            dustAnchor.transform.localScale = new Vector3(f*placement.sx,placement.sy,1f)*KnightBladeGeometry.PresentationScale;
            var dust = EleineFx.CreateKnightDust(dustAnchor.transform,idx,_knight.GetComponentInChildren<MeshRenderer>());
            dust.FollowKnightDustOrigin(_knight,idx,pivot);
            Destroy(dustAnchor,3f);

            // Refraction is a separate camera-facing sprite system, not the thin
            // projected blade mesh: preserve its existing source sprite aspect.
            // Apply the SAME presentation enlargement and visual pivot as the blade,
            // rather than a 1x patch at the legacy attack-front anchor.
            string distortionKey = "ps_s5000_" + (idx == 4 ? "e_01" : new[]{"a","b","c","d"}[Mathf.Clamp(idx,0,3)]);
            float waveUnits = UeToHk * KnightBladeGeometry.PresentationScale;
            DistortionFx.Spawn(distortionKey,pivot,new Vector3(f*SkillScaleX*waveUnits,SkillScaleZ*waveUnits,1),
                Quaternion.Euler(0,0,placement.angle*f),_knight.GetComponentInChildren<Renderer>());

            // 每段的三层参数（贴图/角度/寿命/转动/渐变）全部来自 EL 原始发射器，
            // 不同连段本来就不同（第 2 刀用 Sword04+Sword03、起始角 56° 等），不能写死一套。
            var layers = FxBladeData.Get(idx, air);
            // Keep separate source material layers. Each presentation branch aligns
            // their geometry; second-strike shadow must not form a detached lower arc.
            if (layers != null && layers.Length > 0)
            {
                for (int layer = 0; layer < layers.Length; layer++)
                    SpawnBlade(layers[layer], idx, air, layer, f, pivot, range);
            }

            if (!_loggedArc)
            {
                _loggedArc = true;
                ModLog.Info("EL三层刀光: idx=" + idx + " air=" + air + " 挂点=" + pivot +
                            " 层数=" + (layers != null ? layers.Length : 0) + " facing=" + f);
            }
        }

        /// <summary>
        /// 一颗粒子 = EL 的一个刀光网格层。
        /// EL 原始数据：Rate=0、Burst{Count:1,Time:0}，即每次挥砍每层只发 1 个网格；
        /// 尺寸恒定（无 SizeOverLife）；StartRotation 给定角，RotRateOverLife 只再转几度。
        /// 所以刀光的"弧形"来自原版贴图本身，四边形只做定角摆放，不能再靠扫掠动画去画弧。
        /// </summary>
        void SpawnBlade(FxBladeData.Layer lay, int idx, bool air, int layerIdx, float f, Vector3 pivot, float range)
        {
            if (BladePresentation.UseOriginalKnightBlade(idx))
            {
                SpawnOriginalKnightBlade(lay, idx, air, layerIdx, f, pivot);
                return;
            }
            var layers = FxBladeData.Get(idx, air);
            // User-approved silhouette: composite the colour layers on the main blade,
            // rather than rendering the shadow as a second independently rotating slash.
            var pose = layers[layers.Length - 1];
            for (int n = 0; n < Math.Min(1, lay.count); n++)
            {
                var p = Rent();
                if (p == null) return;
                ResetShape(p);

                // 尺寸：100UE mesh × StartSize × 技能缩放(2.8,1,2) ÷ 200 → HK
                // roll 是出画倾角，按 cos 做纵向压缩 = 透视缩短
                var placement = FxBladeData.Place((air ? KnightActor.ComboAir : KnightActor.Combo)[idx]);
                float w = 100f * pose.sx * placement.sx * UeToHk * 4f;
                float h = 100f * pose.sy * placement.sy * UeToHk * Mathf.Cos(pose.roll) * 4f;

                p.pos = pivot; p.vel = Vector3.zero;
                p.age = 0f;
                var timing = ExecutionerBladeLayer(layerIdx);
                p.life = timing.Delay + timing.Life.At(0f); // Visual residue only; damage windows unchanged.
                p.sx = w * f;            // 带符号：朝左时整体水平镜像（连同贴图方向）
                p.sy = h;
                p.rot0 = lay.r0 * f; p.rot1 = lay.r1 * f;
                p.local = true; p.blade = true;
                p.blSeg = air ? 5 + idx : idx;
                p.blIdx = layerIdx;

                // ---- 关键（v8.1）：刀光绑在剑骨上，跟剑扫过去 ----
                // 旧实现只摆了出生位置，之后完全静止 0.155~0.4s 再消失 →
                // 用户看到的就是「贴纸闪一下、不绑剑、没有动画感」。
                p.anchorSword = false; // Source local emitter anchor is not the visible sword centre.
                p.anchorSnapped = false;
                p.baseSwordAng = 0f;
                p.swordTurn = 0f;
                p.swordSource = null;
                p.rotSpin = 0f;
                p.smoothPos = pivot;
                p.lagT = 0.018f; // 同一剑位，同一跟随时间，不能让三层散开
                // Relative to v11.17: first slash +12 degrees, ground fourth -14.
                p.rotOfs = pose.ang * f + BladePresentation.AngleOffset(idx, air, f);
                p.rot = p.rotOfs;
                p.anchorOffset = _knight != null ? pivot - _knight.BladeEffectAnchor(idx) : Vector3.zero;
                p.knightGeneration = _knight != null ? _knight.StrikeGeneration : -1;
                // BeginAttack早于骨架LateUpdate；不要用上一刀的缓存姿态初始化。
                // 第一次LateUpdate取得当前动画的剑姿态后再显示。

                // 首帧就按曲线起点着色：否则材质初值是纯白 alpha1，暗影层（起手 α=0）会闪一下
                float cr, cg, cb;
                CurveRGB(lay.col, lay.cts, lay.ctb, 0f, out cr, out cg, out cb);
                p.c0 = p.c1 = ExecutionerBladeColor(layerIdx, 0f);
                p.a0 = p.a1 = FxBladeData.Curve(lay.alp, lay.ats, lay.atb, 0f);

                var staffLayer = ExecutionerBladeLayer(layerIdx);
                p.a0 = p.a1 = staffLayer.Delay > 0f ? 0f : Mathf.Clamp01(staffLayer.Alpha.At(0f));
                Launch(p, Proto(lay.tex + "_staff_" + staffLayer.Name.ToLowerInvariant()), _sortOrder + layerIdx);
                // Match executioner translucent blending, not the old additive staff path.
                p.mat.shader = Shader.Find("Sprites/Default");
            }
        }

        // Only second strike: original PS_S5000_B masks and per-layer timelines.
        // UE X/Z plane is mapped to Unity X/Y; reverse B's screen rotation so
        // its visible right-hand arc rises with attack_B instead of sweeping down.
        void SpawnOriginalKnightBlade(FxBladeData.Layer lay, int idx, bool air, int layerIdx, float facing, Vector3 pivot)
        {
            var source = KnightBladeSource.All[idx][layerIdx];
            var proto = _knightMaterials != null ? _knightMaterials.Get(idx, layerIdx) : null;
            if (proto == null) return;
            var p = Rent();
            if (p == null) return;
            ResetShape(p);
            p.originalKnight = true;
            p.visualRate = _knight != null ? _knight.StrikePlaybackRate : 1f;
            p.pos = pivot; p.vel = Vector3.zero; p.age = 0f;
            p.life = KnightBladeBrightness.VisualLife(source.Life, layerIdx, p.visualRate);
            // Facing is applied once by object scale; source geometry lives in mesh.
            p.sx = facing; p.sy = 1f;
            p.local = true; p.blade = true; p.blSeg = air ? 5 + idx : idx; p.blIdx = layerIdx;
            p.rotOfs = 0f; p.rot = 0f;
            p.anchorOffset = _knight != null ? pivot - _knight.BladeEffectAnchor(idx) : Vector3.zero;
            p.knightGeneration = _knight != null ? _knight.StrikeGeneration : -1;
            // Live shader samples original material curves; mesh colour remains neutral.
            p.c0 = p.c1 = Color.white; p.a0 = p.a1 = 1f;
            Launch(p,proto,_sortOrder+layerIdx);
            UpdateOriginalKnightGeometry(p);
        }

        static void UpdateOriginalKnightGeometry(P p)
        {
            if (p.bladeMesh == null) return;
            int segment = KnightBladeGeometry.Segment(p.blSeg);
            bool air = p.blSeg >= 5;
            var placement = FxBladeData.Place((air ? KnightActor.ComboAir : KnightActor.Combo)[segment]);
            var source = KnightBladeSource.All[segment][p.blIdx];
            for (int i=0;i<4;i++)
            {
                float x,y;
                KnightBladeGeometry.Point(source,placement,p.age,(i&1),i/2,1f,out x,out y);
                p.bladeVertices[i]=new Vector3(x,y,0f);
            }
            p.bladeMesh.vertices=p.bladeVertices;
            p.bladeMesh.RecalculateBounds();
        }

        /// <summary>取某颗粒子所属的刀光层参数（索引越界时返回默认值，调用方需判空）。</summary>
        static ShadowBladeData.Layer ExecutionerBladeLayer(int layer) => ShadowBladeData.Layers[layer];

        static void UpdateBladeMaterial(P p, float t)
        {
            if (p.bladeMesh == null) return;
            if (p.originalKnight)
            {
                // Full source UVs; geometry and facing remain in their existing path.
                if (!p.active)
                {
                    p.bladeUv[0]=new Vector2(0,0); p.bladeUv[1]=new Vector2(1,0);
                    p.bladeUv[2]=new Vector2(0,1); p.bladeUv[3]=new Vector2(1,1);
                    p.bladeMesh.uv=p.bladeUv;
                }
                KnightLiveMaterial.Apply(p.mat,KnightBladeGeometry.Segment(p.blSeg),p.blIdx,t);
                return;
            }
            // Legacy executioner-style atlas path only.
            int frame = Mathf.Clamp((int)(t * 31f), 0, 31);
            var atlas = p.mat != null ? p.mat.mainTexture : null;
            bool hdKnight = p.originalKnight && (p.blSeg % 5 == 1 || p.blSeg % 5 == 2) && atlas != null
                && atlas.width == 2064 && atlas.height == 2080;
            int columns = hdKnight ? 4 : 8, rows = hdKnight ? 8 : 4;
            float cellX = hdKnight ? 516f : 260f, cellY = 260f;
            float u = ((frame % columns) * cellX + 2f) / (cellX * columns);
            float v = 1f - ((frame / columns + 1) * cellY - 2f) / (cellY * rows);
            float du = (cellX-4f) / (cellX * columns), dv = 256f / (cellY * rows);
            p.bladeUv[0] = new Vector2(u,v); p.bladeUv[1] = new Vector2(u+du,v);
            p.bladeUv[2] = new Vector2(u,v+dv); p.bladeUv[3] = new Vector2(u+du,v+dv);
            p.bladeMesh.uv = p.bladeUv;
        }

        static Color ExecutionerBladeColor(int layer, float t)
        {
            // User-selected executioner style; geometry remains the approved knight blade.
            var rgb = ExecutionerBladeLayer(layer).Color.V(t, 0.5f);
            return new Color(rgb.x, rgb.y, rgb.z, 1f);
        }

        static FxBladeData.Layer LayerOf(P p)
        {
            if (p.blSeg < 0 || p.blSeg >= FxBladeData.All.Length) return default(FxBladeData.Layer);
            var arr = FxBladeData.All[p.blSeg];
            if (arr == null || p.blIdx < 0 || p.blIdx >= arr.Length) return default(FxBladeData.Layer);
            return arr[p.blIdx];
        }

        /// <summary>按 EL 的 TimeScale/TimeBias 时间域采样 RGB 颜色曲线（3 通道交错存储）。</summary>
        static void CurveRGB(float[] v, float ts, float tb, float t, out float r, out float g, out float b)
        {
            if (v == null || v.Length < 3) { r = g = b = 1f; return; }
            int n = v.Length / 3;
            if (n == 1) { r = v[0]; g = v[1]; b = v[2]; return; }
            float x = Mathf.Clamp((t - tb) * ts, 0f, n - 1);
            if (x >= n - 1) { int e = (n - 1) * 3; r = v[e]; g = v[e + 1]; b = v[e + 2]; return; }
            int i = (int)x;
            float k = x - i;
            int a = i * 3, c = (i + 1) * 3;
            r = v[a] + (v[c] - v[a]) * k;
            g = v[a + 1] + (v[c + 1] - v[a + 1]) * k;
            b = v[a + 2] + (v[c + 2] - v[a + 2]) * k;
        }


        /// <summary>用指定材质激活一颗粒子（每颗独立材质实例，颜色可单独淡出）。blade 层换底边轴心 quad。</summary>
        void Launch(P p, Material proto, int order)
        {
            if (p == null || proto == null) return;
            if (p.mat != null) Destroy(p.mat);
            p.mat = new Material(proto);
            // 初始就带上首帧颜色/透明度：旧代码固定 Color.white，暗影层（起手 α=0）会闪一帧不透明白
            SetParticleColor(p, new Color(p.c0.r, p.c0.g, p.c0.b, p.a0));
            p.mr.sharedMaterial = p.mat;
            p.mr.sortingOrder = order;
            var mf = p.go.GetComponent<MeshFilter>();
            if (p.blade && p.bladeMesh == null) p.bladeMesh = Instantiate(_quadBlade);
            if (mf != null) mf.sharedMesh = p.blade ? p.bladeMesh : _quad;
            if (p.blade)
            {
                UpdateBladeMaterial(p, 0f);
                SetParticleColor(p, new Color(p.c0.r,p.c0.g,p.c0.b,p.a0));
            }
            p.bornFrame = Time.frameCount;
            p.id = ++_particleId;
            p.attackId = _attackId;
            p.texture = p.mat != null && p.mat.mainTexture != null ? p.mat.mainTexture.name : "missing";
            TraceFx("SPAWN particle=" + p.id + " sourceAttack=" + p.attackId + " blade=" + p.blade +
                " tex=" + p.texture + " pos=" + p.pos.ToString("F3") + " size=" + p.sx + "," + p.sy +
                " life=" + p.life + " shader=" + (p.mat != null ? p.mat.shader.name : "missing"));
            p.active = true;
            p.go.SetActive(true);
            p.go.transform.position = p.pos;
            p.go.transform.rotation = Quaternion.Euler(0f, 0f, p.rot);
            p.go.transform.localScale = new Vector3(p.sx, p.sy, 1f);   // sx 带符号=镜像
        }

        static bool IsBladeTexture(string tex)
        {
            return !string.IsNullOrEmpty(tex) && tex.StartsWith("t_sword", StringComparison.OrdinalIgnoreCase);
        }

        void SpawnParticle(Group g, in FxPsData.Em e, float spawnTime, float extra)
        {
            // 防御性检查：即使其他入口传入旧配置，也不得把剑纹理当散射粒子发射。
            if (IsBladeTexture(e.tex) || Proto(e.tex) == null) return;
            var p = Rent();
            if (p == null) return;
            ResetShape(p);
            float f = g.facing;
            var basePos = g.go.transform.position;
            float rotZ = g.go.transform.eulerAngles.z * Mathf.Deg2Rad;
            var rotV = new Vector3(Mathf.Cos(rotZ), Mathf.Sin(rotZ), 0f);
            var perpV = new Vector3(-Mathf.Sin(rotZ), Mathf.Cos(rotZ), 0f);

            // 位置：初始偏移（EL StartLocation 盒状范围）
            float ox = UnityEngine.Random.Range(Mathf.Min(0f, e.ox), Mathf.Max(0f, e.ox)) * UeToHk * f;
            p.pos = basePos + rotV * ox;

            // 速度：EL StartVelocity 范围（X 沿面向，Y 垂直）
            float vx = UnityEngine.Random.Range(e.vx0, e.vx1) * UeToHk * f;
            float vy = UnityEngine.Random.Range(e.vy0, e.vy1) * UeToHk;
            p.vel = rotV * vx + perpV * vy;

            p.age = extra;
            p.life = UnityEngine.Random.Range(e.life0, Mathf.Max(e.life0, e.life1));
            // 尺寸：弧光层 size 是相对 mesh 倍率（带符号，负号=朝左镜像）
            float mul = e.local ? ArcMeshScale : 1f;
            p.sx = e.sx * mul * UeToHk * LilyPlugin.AttackRangeMultiplier * f;
            p.sy = e.sy * mul * UeToHk * LilyPlugin.AttackRangeMultiplier;
            // 颜色（EL HDR 值 → 0-1，按最大分量归一；冷色辅助层转红）
            p.c0 = FixColor(NormColor(e.cr0, e.cg0, e.cb0));
            p.c1 = FixColor(NormColor(e.cr1, e.cg1, e.cb1));
            p.a0 = Mathf.Clamp01(e.a0) * 0.7f;
            p.a1 = Mathf.Clamp01(e.a1) * 0.7f;
            p.rot0 = e.rot0;
            p.rot1 = e.rot1;
            p.rot = e.local ? 0f : UnityEngine.Random.Range(0f, 360f);
            p.local = e.local;
            SetMat(p, e.tex);
            p.bornFrame = Time.frameCount;
            p.id = ++_particleId;
            p.attackId = g.attackId;
            p.texture = p.mat != null && p.mat.mainTexture != null ? p.mat.mainTexture.name : "missing";
            TraceFx("SPAWN particle=" + p.id + " sourceAttack=" + p.attackId + " blade=" + p.blade +
                " tex=" + p.texture + " pos=" + p.pos.ToString("F3") + " size=" + p.sx + "," + p.sy +
                " life=" + p.life + " shader=" + (p.mat != null ? p.mat.shader.name : "missing"));
            p.active = true;
            p.go.SetActive(true);
            p.go.transform.position = p.pos;
            p.go.transform.rotation = Quaternion.Euler(0f, 0f, p.rot);
            p.go.transform.localScale = new Vector3(p.sx * f, p.sy, 1f);
        }

        static void SetParticleColor(P p, Color color)
        {
            // Apply AFTER baked display compression, at spawn and every update.
            // Never scale alpha or lifetime: the existing dissolve remains intact.
            // Live knight shader owns source HDR colour/alpha; never apply atlas gains.
            if (p.originalKnight) return;
            if (p.blade && p.bladeMesh != null)
            {
                // Match Eleine's HDR vertex-colour path, with a white material tint.
                if (p.mat.HasProperty("_Color")) p.mat.SetColor("_Color", Color.white);
                for (int k=0;k<4;k++) p.bladeColors[k]=color;
                p.bladeMesh.colors=p.bladeColors;
                return;
            }
            if (p.mat.HasProperty("_TintColor")) p.mat.SetColor("_TintColor", color);
            else if (p.mat.HasProperty("_Color")) p.mat.SetColor("_Color", color);
        }

        void UpdateParticles(float dt)
        {
            for (int i = 0; i < _parts.Count; i++)
            {
                var p = _parts[i];
                if (!p.active) continue;
                // A particle emitted in this LateUpdate has not lived a whole frame yet.
                if (p.bornFrame == Time.frameCount) continue;
                // Blade material time follows actual scaled elapsed time, not the
                // auxiliary physics step cap (which otherwise stretches fades on stalls).
                p.age += p.blade ? Time.deltaTime * (p.originalKnight ? p.visualRate : 1f) : dt;
                if (p.age >= p.life) { Release(p); continue; }
                float lt = p.age / p.life;

                p.pos += p.vel * dt;
                p.vel *= (1f - 1.2f * dt);   // 轻阻力（EL AccelerationDrag 0.2）

                // 尺寸/颜色：刀光层尺寸恒定，颜色与透明度按 EL 原始曲线（含 TimeScale/TimeBias）采样
                float s;
                Color c;
                if (p.blade)
                {
                    s = 1f;
                    var lay = LayerOf(p);
                    float cr, cg, cb, aa;
                    if (lay.col != null && lay.alp != null)
                    {
                        CurveRGB(lay.col, lay.cts, lay.ctb, lt, out cr, out cg, out cb);
                        aa = FxBladeData.Curve(lay.alp, lay.ats, lay.atb, lt);
                    }
                    else
                    {
                        cr = p.c0.r; cg = p.c0.g; cb = p.c0.b;
                        aa = Mathf.Lerp(p.a0, p.a1, lt);
                    }
                    // 本版使用真实加法材质；包络是 HK 观感适配，不宣称为 EL 原始曲线。
                    // 保留暗影亮度，主刃增加暖白热芯，避免峰值归一后仅剩纯红片。 
                    // Preserve original HDR channels; no invented warm-white replacement.
                    // 真正加法材质保留亮度，不把HDR挤进被Clamp01截断的alpha。
                    // 单一轮廓内部从暖白芯过渡到橙红，不添加独立偏位的弧面。
                    if (p.originalKnight)
                    {
                        // Source colour/alpha/dissolve are updated by the live material.
                        // Existing host tail timing stays unchanged pending matched video.
                        c = Color.white;
                        var source = KnightBladeSource.All[KnightBladeGeometry.Segment(p.blSeg)][p.blIdx];
                        float materialTime = KnightBladeBrightness.MaterialTime(p.age, source.Life, p.blIdx, p.visualRate);
                        UpdateBladeMaterial(p, materialTime);
                        UpdateOriginalKnightGeometry(p);
                    }
                    else
                    {
                        var staff = ExecutionerBladeLayer(p.blIdx);
                        float materialLife = staff.Life.At(0f);
                        float materialTime = BladePresentation.MaterialTime(p.age, staff.Delay, materialLife);
                        c = ExecutionerBladeColor(p.blIdx, materialTime);
                        c.a = BladePresentation.MaterialVisible(p.age, staff.Delay, materialLife)
                            ? Mathf.Clamp01(staff.Alpha.At(materialTime)) : 0f;
                        UpdateBladeMaterial(p, materialTime);
                    }
                }
                else
                {
                    if (p.local)
                    {
                        s = lt < 0.22f ? Mathf.Lerp(0.86f, 1.03f, lt / 0.22f)
                                       : Mathf.Lerp(1.03f, 0.96f, (lt - 0.22f) / 0.78f);
                    }
                    else
                    {
                        s = 1f - 0.3f * lt;
                    }
                    c = Color.Lerp(p.c0, p.c1, lt);
                    c.a = Mathf.Lerp(p.a0, p.a1, lt);
                }
                if (p.mat != null) SetParticleColor(p, c);

                // 自旋（角速度也按 EL 的 TimeScale 采样，旧实现按整段寿命线性插值 → 转动过快）
                float u = p.blade ? Mathf.Clamp01(lt * LayerOf(p).rts) : lt;
                float rv = Mathf.Lerp(p.rot0, p.rot1, u);
                if (p.blade)
                {
                    var bladeLayers = FxBladeData.All[p.blSeg];
                    var rotationLayer = bladeLayers[bladeLayers.Length - 1];
                    float facing = p.sx < 0f ? -1f : 1f;
                    p.rotSpin = p.originalKnight
                        ? 0f // Source local rotation and emitter scale are already in the mesh.
                        : BladePresentation.RotationIntegral(rotationLayer.rotation,
                            rotationLayer.rotationScale, rotationLayer.rotationBias, p.age, rotationLayer.life)
                            * facing * Mathf.Rad2Deg;
                    p.rot = p.rotOfs + p.rotSpin;
                    // Old afterimages finish in place; a new summon must not drag
                    // the previous attack's surviving particles to its new origin.
                    if (_knight != null && _knight.Ready && p.knightGeneration == _knight.StrikeGeneration)
                        p.pos = _knight.BladeEffectAnchor(KnightBladeGeometry.Segment(p.blSeg)) + p.anchorOffset;
                }
                else p.rot += rv * Mathf.Rad2Deg * dt;

                // ---- 刀光绑剑：每帧把底边中点钉到剑骨，剑扫到哪里光就扫到哪里 ----
                // 三层滞后不同（拖影 55ms / 边光 30ms / 白芯 18ms），挥动时自然拉成扇形残影。
                if (p.anchorSword)
                {
                    var kn = _knight;
                    if (kn != null && kn.Ready && kn.SwordValid)
                    {
                        // 每帧使用当帧可见剑刃长度；首帧召唤变形不能锁死整刀尺寸。
                        float face = p.sx < 0f ? -1f : 1f;
                        p.sx = kn.SwordLength * 2f * face;
                        p.sy = kn.SwordLength * 0.6f;
                        p.anchorSnapped = true;
                        p.swordSource = kn.SwordSource;
                        // UV定义有向的刃根->剑尖，不再用180度等价轴猜方向。
                        float textureAxis;
                        _bladeAxes.TryGetValue(p.texture, out textureAxis);
                        float mirroredAxis = p.sx < 0f ? 180f - textureAxis : textureAxis;
                        float desired = kn.SwordAngle - mirroredAxis;
                        p.rot = desired;
                        p.smoothPos = kn.SwordPos;
                        Vector2 center;
                        _bladeCenters.TryGetValue(p.texture, out center);
                        Vector3 visibleCenter = new Vector3(center.x*p.sx, center.y*p.sy, 0f);
                        // 对齐实际发光像素中心，不能把空白四边形的底边钉在剑上。
                        p.pos = p.smoothPos - Quaternion.Euler(0f,0f,p.rot)*visibleCenter;
                        TraceFx("ANCHOR particle=" + p.id + " source=" + kn.SwordSource +
                            " base=" + kn.SwordBase.ToString("F3") + " tip=" + kn.SwordTip.ToString("F3") +
                            " center=" + kn.SwordPos.ToString("F3") + " length=" + kn.SwordLength.ToString("F3") +
                            " textureCenter=" + center.ToString("F3"));
                    }
                    else if (!p.anchorSnapped && p.mat != null)
                    {
                        // 没拿到当刀剑姿态时不在默认挂点闪现；失去剑后保持末次姿态淡出。
                        SetParticleColor(p, Color.clear);
                    }
                }

                // 挥砍轨迹层：每帧跟着骑士剑尖走——圆心=胸口、半径=到剑尖、前沿贴剑尖、向后拖
                if (p.followSwing && _knight != null && _knight.Ready && _knight.SwingActive)
                {
                    var cen = _knight.transform.position + new Vector3(0f, 1.05f * p.range, 0f);
                    var rs = new Vector2(_knight.SwingPoint.x - cen.x, _knight.SwingPoint.y - cen.y);
                    if (rs.sqrMagnitude > 0.04f)
                    {
                        if (p.sweep == 0f)
                            p.sweep = (rs.x * _knight.SwingDir.y - rs.y * _knight.SwingDir.x) >= 0f ? 1f : -1f;
                        float rr = Mathf.Max(1.3f * p.range, rs.magnitude);
                        float angS = Mathf.Atan2(rs.y, rs.x) * Mathf.Rad2Deg;
                        p.pos = cen;
                        p.rot = angS - p.sweep * 78f + p.rotOfs * p.sweep;
                        float ed = rr / 0.39f * p.sizeMul;
                        p.sx = ed;
                        p.sy = ed * 0.52f;
                        p.rot0 = 0f; p.rot1 = 0f;   // 跟随模式下角度完全由剑尖驱动
                    }
                }

                float f = p.sx < 0f ? -1f : 1f;
                p.go.transform.position = p.pos;
                p.go.transform.rotation = Quaternion.Euler(0f, 0f, p.rot);
                p.go.transform.localScale = new Vector3(Mathf.Abs(p.sx) * s * f, p.sy * s, 1f);
            }
        }

        /// <summary>刀光角度跟随剑向的比例（0=完全不跟，1=刚性绑死；大弧面取 0.3 最稳）。</summary>
        const float BladeRotFollow = 0.3f;

        /// <summary>
        /// 刀光亮度包络：起手 10% 淡入、末尾 45% 淡出。
        /// EL 原版靠加法混合 + 泛光把「到点消失」糊过去，空洞骑士没有泛光，
        /// 必须补一段真实的淡出，否则就是硬切闪现。
        /// </summary>
        static float FadeEnv(float lt)
        {
            if (lt < 0.10f) return Mathf.SmoothStep(0f, 1f, lt / 0.10f);
            if (lt > 0.55f) return Mathf.SmoothStep(1f, 0f, (lt - 0.55f) / 0.45f);
            return 1f;
        }

        /// <summary>EL HDR 颜色 → Unity 颜色（按最大分量归一到 1，保留饱和与相对亮度）。</summary>
        static Color NormColor(float r, float g, float b)
        {
            float m = Mathf.Max(Mathf.Abs(r), Mathf.Max(Mathf.Abs(g), Mathf.Abs(b)));
            if (m < 0.0001f) return Color.black;
            if (m > 1f) { r /= m; g /= m; b /= m; }
            return new Color(Mathf.Clamp01(r), Mathf.Clamp01(g), Mathf.Clamp01(b), 1f);
        }

        /// <summary>
        /// 冷色辅助层转红：EL 原版的洋红边光 (1,0,15) 和蓝色液体 (0,0.5,2) 在红焰主题下
        /// 会形成刺眼的蓝紫斑块（实拍截图对比确认），统一压成红色系。
        /// </summary>
        static Color FixColor(Color c)
        {
            // 冷色辅助层（洋红边光/蓝色液体）转红，并压亮度防刺眼
            if (c.b > 0.3f && c.b > c.r * 0.45f)
                return new Color(0.85f, Mathf.Clamp01(c.g * 0.5f + 0.15f), 0.08f, c.a);
            return new Color(c.r * 0.78f, c.g * 0.78f, c.b * 0.78f, c.a);
        }

        void OnDestroy()
        {
            TraceFx("OWNER_DESTROY particles=" + _parts.Count + " liveGroups=" + _live.Count);
            if (_trace != null) { _trace.Dispose(); _trace = null; }
            if (_matArc != null) Destroy(_matArc);
            if (_matArcGlow != null) Destroy(_matArcGlow);
            foreach (var kv in _proto) if (kv.Value != null) Destroy(kv.Value);
            _proto.Clear();
            for (int i = 0; i < _parts.Count; i++)
            {
                if (_parts[i].go != null) { _parts[i].go.SetActive(false); Destroy(_parts[i].go); }
                if (_parts[i].mat != null) Destroy(_parts[i].mat);
                if (_parts[i].bladeMesh != null) Destroy(_parts[i].bladeMesh);
            }
            foreach (var g in _live) if (g.go != null) { g.go.SetActive(false); Destroy(g.go); }
            foreach (var g in _idle) if (g.go != null) Destroy(g.go);
            _parts.Clear(); _live.Clear(); _idle.Clear();
            if (_knightMaterials != null) { _knightMaterials.Dispose(); _knightMaterials=null; }
            if (Instance == this) Instance = null;
        }
    }
}
