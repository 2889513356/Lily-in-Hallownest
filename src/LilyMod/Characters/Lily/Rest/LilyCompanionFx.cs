// EL 伴随灵光（SpiritCompanionComponent / ZenithCompanionCharacter）的宿主实现。
//
// ============================ 取证依据 ============================
// 【A】运动与状态机：ENDER LILIES EnderLiliesSteam-Win64-Shipping.exe 只读反汇编
//   ZenithCompanionCharacter 静态类注册   0x140d9dc90
//   构造函数                             0x140cc92c0
//     DefaultMoveSpeed      [+0x4e0] = 100 cm/s
//     RotationSpeed         [+0x4e4] = 200 deg/s
//     RangeForSpeedBonus    [+0x4e8] = 200 cm
//   Tick (vtable slot 139)               0x140cf3990 .. 0x140cf3c1d
//   MOVE 追随                            0x140ce5200
//     距离加速 bonus = max(0,(dist-Range)*0.05) ; speed = DefaultMoveSpeed*(1+bonus)
//     turn = RotationSpeed*(1+0.5*(bonus+timeSinceRetarget))
//     预瞄 aim = target + leaderVelocity*(planarDist/speed)
//     每帧按 turn*dt 限转角后 pos += dir*speed*dt
//   目标位置 = leader + 局部偏移          0x140cdf270
//   到达判定 dist^2 <= 100 (10cm)         0x140cd0500
//   AI 换点                              0x140cf3430 .. 0x140cf373a
//     随机局部目标 (x=0, y=±200, z=±50)   0x140ce13c0 / AIC_Companion CDO
//     到达或计时 >= 1s 重新选点           0x140cf360e / 0x140cf364e
//     静止累计 >= 5s 进入待机             0x140cf34c0 / 0x140ce38f0
//   待机位置池 8 个横向偏移               0x1405fbb80（y=-200..200；x=z=0）
//   占用/归还                             0x140ced670
//   装备/卸下/切组/出现/消失              0x140ce7150 / 0x140ce9740 /
//                                          0x140cea0d0 / 0x140ce9010 / 0x140ce90d0
//
// 【B】粒子系统：/Game/_Zenith/Art/Effects/GamePlay/PS_Spirit（CUE4Parse 只读导出）
//   本文件按原版 5 个发射器的真实模块参数重建，参数见下方 Emitter 常量区。
//   材质与贴图（真实资源，已导出到 skin/fx）：
//     MI_Spirit       → /Game/_Zenith/Art/Effects/Textures/T_spirit     128x128 BC1
//                       旋涡光球：亮白核心 + 螺旋烟纹 + 暗缝，Translucent/Unlit
//     MI_BallSoftAdd  → /Game/_Zenith/Art/Effects/Textures/T_BallSoft_G 64x64 G8
//                       径向柔光球，BLEND_Additive
//     MI_Hahen102     → /Game/_Zenith/Art/Effects/Textures/T_Hahen_G   128x128 G8
//                       软云碎片，Translucent
//   ColorOverLife（主体/柔光/破片爆发）：(2,1,0.1) → (1,0,1.5)，TimeScale 2.857
//   ColorOverLife（尘埃）：(1.2,1.2,1.0) → (1,1,0.8)，Alpha 0.25→0，TimeScale 2.5/1.25
//
// ============================ 宿主近似 ============================
//   - UE 三维 (x,y,z) 映射到 HK 二维 (x,y)：局部 y→x，z→y；cm 按莉莉渲染高度/150cm 换算。
//   - UE 材质图（M_ColorMask 的 pow/遮罩节点）未逐节点重建：按“贴图 × 顶点色”复现，
//     混合模式（Additive / Translucent）与贴图本身均为原版。
//   - UE HDR 后处理 bloom / tonemap 不可得；颜色曲线保留原值，超 1 部分由 LDR 截断。
//   - 原版待机落点做两次场景射线/遮挡查询；宿主未复刻 UE 地形查询，只保留共享位置池。
//   - 空技能槽仍保留一颗较暗光点（宿主默认只装备 1 个技能，用户基准图为三颗）。
//   - 预瞄时间上限 0.45s，防止 HK 高速度把光点甩出屏幕；传送/切组按原版重置位置。
//   - 普通灵体“消失”用施放状态 + 最短/最长时长近似；持续驻场的西方商人等待本体结束。
using System;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    internal sealed partial class LilyCompanionFx : MonoBehaviour
    {
        // ---- 运动数值（UE cm / 秒，见文件头 0x140cc92c0） ----
        const float DefaultMoveSpeedCm = 100f;
        const float RotationSpeedDeg = 200f;
        const float RangeForSpeedBonusCm = 200f;
        const float TargetExtentYCm = 200f;
        const float TargetExtentZCm = 50f;
        const float ArriveDistanceCm = 10f;
        const float RetargetSeconds = 1f;
        const float IdleAfterSeconds = 5f;
        const float LilyHeightCm = 150f;
        const float LeadTimeCap = 0.45f;
        // 原版 bonus 没有上限：正是由它让伴随光点追上高速移动的角色。
        const float BonusCap = 60f;
        // 一帧内角色位移超过该值视为传送，重置伴随位置（原版 ResetCurrentSetStateAndLocation）。
        const float TeleportCm = 600f;
        const float StillSpeedCm = 12f;
        const float MinSummonSeconds = 0.28f;
        const float MaxSummonSeconds = 4f;
        const float EmptySlotBrightness = 0.72f;
        // 0x1405fbb80 静态表：8 个待机候选横向偏移（UE cm）
        static readonly float[] IdleSlotYCm = { -200f, -150f, -100f, -50f, 50f, 100f, 150f, 200f };
        const int Count = 3; // SpiritLoadout.SlotCount（当前召唤组三个槽）

        // Legacy declarations below are retired; native simulation/draw uses fresh GPU resources.
        CompanionNativeCurves nativeCurves;
        const float NativeVisualScale = 1f; // Discard previous 1.6x body / 2.5x tail tuning.
        // ---- PS_Spirit 基础发光体（单位 UE cm/s） ----
        // E0 uses the original MI_BallSoftAdd mask; dimensions follow the exported PS_Spirit emitter.
        const float OrbDrawCm = 18f;
        const float OrbAlpha = 1f;
        const float OrbInnerScale = .42f;
        const float OrbInnerAlpha = 0f;
        const float OrbInnerAlphaFloor = 0f;
        const float BallSizeCm = 18f;
        const float BallLife = 1f;
        const float BallBurstSizeMin = .95f, BallBurstSizePeak = 1f, BallBurstSizeMax = .95f;
        // E1 Required_3 / MI_Spirit，局部空间，Burst 1，PeakActiveParticles 3
        //    Size 14..20，Lifetime 0.5，Velocity ±2，SizeMultiplyLife 0.8→1.0，RotationRate 0..1
        const float CoreSizeMinCm = 14f, CoreSizeMaxCm = 20f;
        const float CoreLife = 0.5f;
        const float CoreInterval = 0.2f;
        // E2 Required_4 / MI_Spirit，PSA_Velocity，Rate 2 + Burst 1，PeakActiveParticles 4
        //    Size 25..30，Lifetime 1.0，Velocity ±15，SizeMultiplyLife 1→0，
        //    SizeScaleBySpeed MaxScale (1.0,0.6)，PivotOffset (0,0.1)
        const float GhostSizeMinCm = 25f, GhostSizeMaxCm = 30f;
        const float GhostLife = 1f;
        const float GhostInterval = 0.5f;
        const float GhostSpeedCm = 15f;
        // E3 Required_12 / MI_Hahen102，Rate 20，Lifetime 0.5..1.5
        //    Size 2..4，Velocity (0,±4,±20)，SizeMultiplyLife 1→0，Alpha 0.25→0
        //    LocationPrimitiveSphere + Orbit（Offset 2..20，RotationRate 0..1）
        // E3 Required_12：世界空间，Rate 20，Lifetime 0.5..1.5，Size 2..4，
        // Velocity (0,±4,±20)，LocationPrimitiveSphere 半径 5，Orbit 偏移 (2..20, 8..20, 0..20)。
        // 它是原版长尾里的暖色/金色稀疏颗粒，不是近身装饰。
        const float DustRate = 8f;
        const float DustLifeMin = 0.5f, DustLifeMax = 1.5f;
        const float DustSizeMinCm = 2f, DustSizeMaxCm = 4f;
        const float DustSphereCm = 5f;
        const float DustOrbitMinCm = 8f, DustOrbitMaxCm = 22f;
        // E4 / MI_Hahen102：Rate/Lifetime/StartSize/Location 从 PS_Spirit JSON 核准。
        // 位置沿真实路径插值，世界空间留迹；无额外爆发或薄雾。
        // 下方颜色、alpha、距离淡化、轴向映射仍是宿主拟合，不代表还原了 UE 材质图。
        const float SparkRate = 200f;
        const float SparkLifeMin = .25f, SparkLifeMax = .5f;
        const float SparkSizeMinCm = 2f, SparkSizeMaxCm = 12f;
        const int SparkCap = 104;
        const float SparkStretchX = 1f, SparkStretchY = 1f;
        // User-requested visual multiplier, independent of the companion-body scale.
        const float TailDrawScale = 2.5f;
        const float TailOpacity = 1.0f;
        const float TailColorTimeScale = 2.857143f;
        const float TailDistanceScale = 1f;
        const float TailFarScale = .28f;
        const float TailFarOpacity = .04f;
        const float TrailNearMinCm = 0f, TrailNearMaxCm = 28f;
        const float TrailFarMinCm = 18f, TrailFarMaxCm = 52f;
        const float TrailFadeStartCm = 20f, TrailFadeEndCm = 52f;
        const float SparkWarmChance = .05f;
        const float TailMinFadeStartCm = 16f, TailMinFadeEndCm = 42f;
        const float TailMaxFadeStartCm = 20f, TailMaxFadeEndCm = 52f;
        const float TailSlowSpeedCm = 55f;
        const float TailSpeedReleaseSeconds = .12f;
        const float TailSlowSpacingMinCm = 4f, TailSlowSpacingMaxCm = 6f;
        const float TailFastSpacingMinCm = 5f, TailFastSpacingMaxCm = 11f;

        // ---- 显示色（按截图的近核玫粉、远端紫粉和稀疏暖橙点分层）----
        static readonly Color[] PaletteMain =
        {
            new Color(1.00f, .96f, .82f), // t=0    暖白（实测核心 255,245,205）
            new Color(.93f, .69f, .67f),  // t=0.35 桃粉（实测 r4  238,175,170）
            new Color(.60f, .43f, .47f),  // t=1    粉紫（实测 r8  154,110,119）
        };
        static readonly float[] PaletteMainT = { 0f, .35f, 1f };
        // E3 的 ColorOverLife 是 (1.2,1.2,1.0)→(1,1,0.8)，经 tonemap 后是淡金/暖橙，
        // 这就是目标图尾端那些橙色小点的来源，不是额外加的一层粒子。
        static readonly Color PaletteDust = new Color(1f, .72f, .40f);
        // 尾迹碎屑实测（原版录像 f0300）：峰值 (150,110,125) 附近，比亮核暗 3–4 倍，
        // 饱和度也低，偏“灰玫瑰”而不是糖果粉；远端继续压暗压灰。
        static readonly Color PaletteTailNear = new Color(.82f, .55f, .67f);
        static readonly Color PaletteTailFar = new Color(.46f, .34f, .43f);
        static readonly Color PaletteTailWarm = new Color(.86f, .58f, .34f);
        // Legacy Particles/Additive 自带 2×颜色增益。目标图光球是“暖粉外晕 + 暖白亮芯”，
        // 不是高饱和洋红：r4 实测 (238,175,170) ≈ 0.75 遮罩 × 1.6 增益 × (0.88,0.60,0.58)。
        static readonly Color BallCore = new Color(1f, 1f, 1f);

        // UE bloom 近似：只对亮核与柔光球做多级柔光（等价于 bloom 的亮部提取）。
        // 碎屑数量可达上百颗，若每颗都加柔光会迅速过曝成白团。
        // 按原版径向剖面最小二乘拟合（RMSE 10.7）：两层柔光叠加才复现“亮核外仍有明显粉雾”。
        static readonly float[] GlowScaleBall = { 1.7f, 2.8f };
        static readonly float[] GlowAlphaBall = { .42f, .12f };
        static readonly float[] GlowScaleCore = { 1.08f };
        static readonly float[] GlowAlphaCore = { .012f };
        // Host LDR fit, not source material alpha: let T_spirit contribute the irregular contour.
        const float CoreAlpha = .78f;
        const float GhostAlpha = .08f;
        const float BallAlpha = 0f;

        // 单个伴随对象同时存活的粒子上限（A1 + D3 + E2 + B30 + C80 再留余量）
        const int MaxParticles = 256; // Host allocation headroom; does not change source spawn rates.
        const int KindBall = 0, KindSpirit = 1, KindHahen = 2;
        const int ModeWorld = 0, ModeLocal = 1, ModeOrbit = 2;
        const int CurveMain = 0, CurveDust = 1, CurveTail = 2, CurveGhost = 3;

        struct Particle
        {
            public Vector2 pos;      // 世界坐标（世界模式）
            public Vector2 off;      // 局部偏移（局部/环绕模式）
            public Vector2 vel;      // cm/s
            public Vector2 anchor;   // 环绕中心
            public double nativeBirth;
            public float age, life;
            public float sizeCm, sizeFrom, sizeTo;
            public float alpha0, alpha1;
            public float rot, rotRate;
            public float orbitA, orbitW, orbitR;
            // 0=粉玫瑰 / 1=暖金：原版尾迹碎屑里两种色调共存（E3 暖端 + E4 粉端）。
            public float tint;
            public int kind, mode, curve, capIndex;
            public bool stretch;
        }

        sealed class Mote
        {
            // offset 是相对莉莉的局部目标（原版 0x508），每帧叠加到角色世界位置。
            // 若把目标存成绝对世界点，莉莉移动时光点会追一个已经过期的点。
            public Vector2 pos, target, offset, dir, summonPosition;
            public float targetAge, speed, trailSpeed, idleTimer, brightness = 1f, phase;
            public float lastCastAt = float.NegativeInfinity, castAt;
            public bool idle, hidden;
            public string equippedId;
            public float displayAlpha;
            public int idleSlot = -1;
            // 粒子
            public readonly Particle[] parts = new Particle[MaxParticles];
            public int partCount;
            public uint rng = 0x9E3779B9u;
            public float accBall, accCore, accGhost, accDust, accSpark, accSlowSpark;
            public float lastPosX, lastPosY; // 用于给世界粒子继承发射器速度
            public bool seeded, ballBurstDone;
        }

        readonly Mote[] motes = new Mote[Count];
        readonly bool[] idleSlotTaken = new bool[IdleSlotYCm.Length];
        Material ballMaterial, spiritMaterial, hahenMaterial;
        Mesh ballMesh, spiritMesh, hahenMesh;
        MeshRenderer ballRenderer, spiritRenderer, hahenRenderer;
        Vector3[] ballVerts, spiritVerts, hahenVerts;
        Color[] ballColors, spiritColors, hahenColors;
        Vector2 lastLeader, leaderVelocity;
        float cm, elapsed;
        int activeSet = -1;
        bool ready, hasLeader, calibLogged;
        CompanionIdleSpirit idleSpirits;

        public static LilyCompanionFx Create(MeshRenderer sorting)
        {
            var go = new GameObject("ELSpiritCompanions");
            // 世界空间运动：不挂在莉莉下，避免父变换把追随坐标再变换一次。
            var fx = go.AddComponent<LilyCompanionFx>();
            fx.Build(sorting);
            return fx;
        }

        static Texture2D Load(string name)
        {
            string path = Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "skin", "fx", name + ".png");
            if (!File.Exists(path)) { ModLog.Warn("EL companion texture missing: " + name); return null; }
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, false);
            if (!LilyActor.LoadPngStatic(t, File.ReadAllBytes(path))) { Destroy(t); return null; }
            if (name == "companion_t_spirit_source")
            {
                // Capture SRV6155 is BC1_UNORM_SRGB: decode G before storing in alpha.
                // Alpha is not sRGB-decoded by Unity. White RGB preserves independent vertex color.
                var pixels = t.GetPixels();
                for (int i = 0; i < pixels.Length; i++)
                {
                    float g = pixels[i].g;
                    float mask = g <= .04045f ? g / 12.92f : Mathf.Pow((g + .055f) / 1.055f, 2.4f);
                    pixels[i] = new Color(1f, 1f, 1f, mask);
                }
                t.SetPixels(pixels);
            }
            t.wrapMode = name == "companion_t_spirit_source" ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Bilinear; t.Apply(false, true);
            return t;
        }

        static Shader FindShader(string a, string b, string c)
        {
            var s = Shader.Find(a);
            if (s == null) s = Shader.Find(b);
            if (s == null) s = Shader.Find(c);
            return s;
        }

        void Build(MeshRenderer sorting)
        {
            try
            {
                string root=Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location);
                nativeCurves=CompanionNativeCurves.Load(Path.Combine(root,"skin","fx","companion_native_curves.bin"));
                ballMaterial=NativeMaterial(NativeTexture("companion_native_ballsoft_g"),true,false);
                spiritMaterial=NativeMaterial(NativeTexture("companion_native_spirit"),false,true);
                hahenMaterial=NativeMaterial(NativeTexture("companion_native_hahen_g"),false,false);
            }
            catch(Exception ex) { ModLog.Warn("Native companions unavailable: "+ex.Message); return; }

            int layer = sorting != null ? sorting.gameObject.layer : 0;
            // 每个伴随对象额外预留 16 个四边形容纳柔光层，避免与粒子上限相加后越界
            int cap = Count * (MaxParticles + 24);
            ballVerts = new Vector3[cap * 4]; ballColors = new Color[cap * 4];
            spiritVerts = new Vector3[cap * 4]; spiritColors = new Color[cap * 4];
            hahenVerts = new Vector3[cap * 4]; hahenColors = new Color[cap * 4];

            ballMesh = MakeMesh("CompanionGlow", layer, ballMaterial, ballVerts, ballColors, cap, ref ballRenderer);
            hahenMesh = MakeMesh("CompanionDust", layer, hahenMaterial, hahenVerts, hahenColors, cap, ref hahenRenderer);
            spiritMesh = MakeMesh("CompanionSpirit", layer, spiritMaterial, spiritVerts, spiritColors, cap, ref spiritRenderer);
            if (sorting != null)
            {
                CopySorting(ballRenderer, sorting, 0);
                CopySorting(hahenRenderer, sorting, 1);
                CopySorting(spiritRenderer, sorting, 2);
            }

            for (int i = 0; i < Count; i++)
            {
                var m = new Mote();
                m.phase = i / (float)Count;
                m.dir = new Vector2(Mathf.Cos(i * 2.39996f), Mathf.Sin(i * 2.39996f)).normalized;
                motes[i] = m;
            }
            ready = true;
            ModLog.Info("EL native companion experiment ready count="+Count+"; fresh cooked curves; HDR float UV1; UE postprocess not reproduced");
        }

        // 单个网格容纳三颗的全部同材质粒子；三角形索引固定，未使用的四边形 alpha=0。
        Mesh MakeMesh(string name, int layer, Material mat, Vector3[] verts, Color[] colors, int quads, ref MeshRenderer renderer)
        {
            var go = new GameObject(name);
            go.layer = layer; go.transform.SetParent(transform, false);
            var mesh = new Mesh { name = name }; mesh.MarkDynamic();
            var uv = new Vector2[quads * 4];
            var tri = new int[quads * 6];
            for (int q = 0; q < quads; q++)
            {
                int v = q * 4, t = q * 6;
                uv[v] = new Vector2(0, 0); uv[v + 1] = new Vector2(1, 0);
                uv[v + 2] = new Vector2(1, 1); uv[v + 3] = new Vector2(0, 1);
                tri[t] = v; tri[t + 1] = v + 1; tri[t + 2] = v + 2;
                tri[t + 3] = v; tri[t + 4] = v + 2; tri[t + 5] = v + 3;
            }
            mesh.vertices = verts; mesh.uv = uv; mesh.colors = colors; mesh.triangles = tri;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = mat;
            return mesh;
        }

        static void CopySorting(MeshRenderer target, MeshRenderer source, int bias)
        {
            if (target == null || source == null) return;
            target.sortingLayerID = source.sortingLayerID;
            target.sortingOrder = source.sortingOrder + bias;
        }

        // 由 LilyAura.UpdateLilyAura() 驱动，避免与角色 Update 顺序冲突。
        public void Tick(Bounds lilyBounds, MeshRenderer sorting, bool visible)
        {
            if (!ready) return;
            var lily = LilyActor.Instance;
            var rest = LilyRestMenu.Instance;
            // The bench party owns the companions through its departure fade.
            // Keep this separate from combat summon lifetimes and clear trails
            // before the pause check, so opening a menu cannot leave motes lit.
            bool resting = (lily != null && lily.AtRest) || (rest != null && rest.RestingSpiritCount > 0);
            bool motesVisible = visible && !resting;
            if (!motesVisible)
            {
                if (idleSpirits != null) idleSpirits.HideImmediately();
                ballRenderer.enabled = spiritRenderer.enabled = hahenRenderer.enabled = false;
            }
            if (resting)
                for (int i = 0; i < Count; i++) { motes[i].partCount = 0; motes[i].seeded = false; }
            float dt = Time.deltaTime;
            if (dt <= 0f) return; // Pause freezes both the display and its matching orb alpha.
            elapsed += dt;
            // EL 莉莉约 150cm；按宿主实际渲染高度把 cm 换算成 world unit。
            cm = Mathf.Max(0.001f, lilyBounds.size.y / LilyHeightCm);
            Vector2 leader = new Vector2(lilyBounds.center.x, lilyBounds.center.y);
            if (!hasLeader) { hasLeader = true; lastLeader = leader; ResetAll(leader); }
            Vector2 leaderDelta = leader - lastLeader;
            leaderVelocity = leaderDelta / dt;
            lastLeader = leader;
            // 场景切换/传送：原版 ResetCurrentSetStateAndLocation 把伴随位置拉回角色附近，
            // 同时必须清除待机状态并归还位置池，否则旧槽会永久占用。
            if (leaderDelta.magnitude / cm > TeleportCm) ResetAll(leader);

            var menu = SpiritMenu.Instance;
            bool forbidIdle = !visible || lily == null || lily.SpiritUnavailable || lily.SpiritAir ||
                lily.AttackWindowActive || lily.ComboLocked || resting ||
                (menu != null && (menu.Open || menu.AnySpiritBusy));
            SyncLoadout(leader);
            if (idleSpirits == null && sorting != null)
                idleSpirits = CompanionIdleSpirit.Create(transform, sorting);
            for (int i = 0; i < Count; i++) Step(motes[i], leader, forbidIdle, dt);
            if (!resting) for (int i = 0; i < Count; i++) StepParticles(motes[i], dt);
            UpdateIdleSpirits(sorting, motesVisible, forbidIdle);
            if (idleSpirits != null)
            {
                if (!motesVisible) idleSpirits.HideImmediately();
                idleSpirits.Advance(dt);
                for (int i = 0; i < Count; i++) motes[i].displayAlpha = idleSpirits.GetAlpha(i);
            }
            Draw(lilyBounds, sorting, motesVisible);
            if (!calibLogged && elapsed > 1f) Calibrate(lilyBounds);
        }

        // 一次性标定：把 EL 的 cm 换算成真实屏幕像素，供后续按像素对齐尺寸与尾迹。
        void Calibrate(Bounds lilyBounds)
        {
            var gc = GameCameras.instance;
            var cam = gc != null ? gc.mainCamera : null;
            if (cam == null) return;
            calibLogged = true;
            Vector3 a = cam.WorldToScreenPoint(lilyBounds.center);
            Vector3 b = cam.WorldToScreenPoint(lilyBounds.center + Vector3.right * cm);
            float pxPerCm = (b - a).magnitude;
            float lilyPx = lilyBounds.size.y / Mathf.Max(cm, 1e-5f) * pxPerCm;
            ModLog.Info(string.Format(
                "EL companion calib: pxPerCm={0:F3} scale={1:F2} orbPx={2:F1} corePx={3:F1} trailSpanPx={4:F0} lilyPx={5:F0}",
                pxPerCm, LilyPlugin.CompanionScale,
                BallSizeCm * pxPerCm * LilyPlugin.CompanionScale,
                CoreSizeMaxCm * pxPerCm * LilyPlugin.CompanionScale,
                TrailFadeEndCm * pxPerCm * LilyPlugin.CompanionScale,
                lilyPx));
        }

        void ResetAll(Vector2 leader)
        {
            if (idleSpirits != null) idleSpirits.HideImmediately();
            for (int i = 0; i < Count; i++) ResetMote(motes[i], leader);
        }

        void UpdateIdleSpirits(MeshRenderer sorting, bool visible, bool forbidIdle)
        {
            if (idleSpirits == null) return;
            var menu = SpiritMenu.Instance;
            var loadout = menu != null ? menu.Loadout : null;
            var lily = LilyActor.Instance;
            bool blocked = !visible || forbidIdle || Time.timeScale <= 0f ||
                (menu != null && (menu.Open || menu.AnySpiritBusy));
            int set = loadout != null ? loadout.ActiveSet : -1;
            for (int i = 0; i < Count; i++)
            {
                var m = motes[i];
                string id = loadout != null && set >= 0 ? loadout.Get(set, i) : null;
                bool show = !blocked && !string.IsNullOrEmpty(id) && !m.hidden && m.idle &&
                    m.idleSlot >= 0 && Vector2.Distance(m.pos, m.target) <= Mathf.Max(ArriveDistanceCm * cm, 0.001f);
                float facing = lily != null ? lily.SpiritFacing : 1f;
                Vector3 pos = new Vector3(m.pos.x, m.pos.y, lily != null ? lily.transform.position.z + SpiritSorting.BehindZ : 0f);
                // HK terrain layer 8: reject pits and walls rather than displaying a floating spirit.
                if (show)
                {
                    var ground = Physics2D.Raycast(new Vector2(m.pos.x, lastLeader.y + 40f * cm),
                        Vector2.down, 220f * cm, 1 << 8);
                    var wall = Physics2D.Linecast(lastLeader, new Vector2(m.pos.x, lastLeader.y), 1 << 8);
                    show = ground.collider != null && ground.normal.y > .5f && wall.collider == null;
                    if (show) pos.y = ground.point.y + .015f;
                }
                idleSpirits.SetTarget(i, id, pos, facing, show ? 1f : 0f);
            }
        }

        Vector2 PickRandomOffset()
        {
            // 0x140ce13c0：x=0，y/z 在 ±TargetAreaExtents 内均匀随机，作为局部偏移。
            return new Vector2(
                UnityEngine.Random.Range(-TargetExtentYCm, TargetExtentYCm) * cm,
                UnityEngine.Random.Range(-TargetExtentZCm, TargetExtentZCm) * cm);
        }

        void SyncLoadout(Vector2 leader)
        {
            var menu = SpiritMenu.Instance;
            var loadout = menu != null ? menu.Loadout : null;
            if (loadout == null) return;
            int set = loadout.ActiveSet;
            if (set != activeSet)
            {
                activeSet = set;
                // 0x140ce9740 OnSummonSetSwitch：旧组停用、新组启用并重置位置。
                ResetAll(leader);
                ModLog.Info("EL companions summon set=" + set);
            }
            for (int i = 0; i < Count; i++)
            {
                var m = motes[i];
                string id = loadout.Get(set, i);
                if (m.equippedId != id)
                {
                    ResetMote(m, leader);
                    m.equippedId = id;
                    m.lastCastAt = !string.IsNullOrEmpty(id) ? loadout.LastCastAt(id) : float.NegativeInfinity;
                    if (idleSpirits != null) idleSpirits.HideImmediately();
                }
                bool equipped = !string.IsNullOrEmpty(id);
                m.brightness = equipped ? 1f : EmptySlotBrightness;
                float castAt = equipped ? loadout.LastCastAt(id) : float.NegativeInfinity;
                if (castAt > m.lastCastAt + .0001f)
                {
                    m.lastCastAt = castAt;
                    OnSpiritAppear(m, leader);
                }
                float age = Time.time - m.castAt;
                bool busy = menu.CompanionSpiritBusy(id);
                // Both toggle summons can outlive the ordinary four-second fallback.
                bool manualSummon = id == WesternMerchantData.Id || id == DogData.Id;
                bool persistentSummon = manualSummon && (id == DogData.Id ? busy : WesternMerchantActor.IsSummoned);
                // ResetAll can run after a teleport while the persistent body
                // is still alive. Reconcile presence even without a new cast.
                if (persistentSummon && !m.hidden) OnSpiritAppear(m, leader);
                // The manual summon's body owns its lifetime; unrelated casts
                // must not postpone this slot's return after the body ends.
                if (CompanionMotePolicy.ShouldReappear(m.hidden, age, !manualSummon && busy, persistentSummon, MinSummonSeconds, MaxSummonSeconds))
                    OnSpiritDisappear(m, leader);
            }
        }

        void OnSpiritAppear(Mote m, Vector2 leader)
        {
            // 0x140ce9010：召唤灵体出现时伴随对象 SetActive(false)。
            m.hidden = true;
            m.castAt = Time.time;
            m.summonPosition = leader + new Vector2((LilyActor.Instance != null ? LilyActor.Instance.SpiritFacing : 1f) * 55f * cm, 12f * cm);
            ReleaseIdleSlot(m);
        }

        void OnSpiritDisappear(Mote m, Vector2 leader)
        {
            // 0x140ce90d0：灵体消失时把伴随对象放到灵体最后位置，再重启 AI。
            m.hidden = false;
            m.pos = m.summonPosition;
            m.dir = new Vector2(Mathf.Cos(elapsed * 3.1f + m.phase * 6f), Mathf.Sin(elapsed * 3.1f + m.phase * 6f)).normalized;
            m.offset = PickRandomOffset();
            m.target = leader + m.offset;
            m.targetAge = 0f;
            m.idleTimer = 0f;
            m.idle = false;
            m.partCount = 0;   // 原版伴随重新出现时粒子从头开始
            m.rng = 0x9E3779B9u;
            m.accBall = m.accCore = m.accGhost = m.accDust = m.accSpark = 0f;
            m.seeded = false;
            m.ballBurstDone = false;
        }

        void ResetMote(Mote m, Vector2 leader)
        {
            ReleaseIdleSlot(m);
            m.hidden = false;
            m.idle = false;
            m.idleTimer = 0f;
            m.targetAge = 0f;
            m.offset = PickRandomOffset();
            m.target = leader + m.offset;
            m.pos = leader + new Vector2(UnityEngine.Random.Range(-60f, 60f) * cm, UnityEngine.Random.Range(-25f, 25f) * cm);
            m.partCount = 0;
            m.rng = 0x9E3779B9u;
            m.accBall = m.accCore = m.accGhost = m.accDust = m.accSpark = 0f;
            m.seeded = false;
            m.ballBurstDone = false;
        }

        int AcquireIdleSlot()
        {
            int start = UnityEngine.Random.Range(0, IdleSlotYCm.Length);
            for (int k = 0; k < IdleSlotYCm.Length; k++)
            {
                int idx = (start + k) % IdleSlotYCm.Length;
                if (!idleSlotTaken[idx]) { idleSlotTaken[idx] = true; return idx; }
            }
            return -1;
        }

        void ReleaseIdleSlot(Mote m)
        {
            if (m.idleSlot >= 0 && m.idleSlot < idleSlotTaken.Length) idleSlotTaken[m.idleSlot] = false;
            m.idleSlot = -1;
        }

        void Step(Mote m, Vector2 leader, bool forbidIdle, float dt)
        {
            m.lastPosX = m.pos.x; m.lastPosY = m.pos.y;
            if (m.hidden) return;
            // 0x140ce38f0 / 0x140cf34a4：角色静止且状态允许时累计待机时间。
            float stillLimit = StillSpeedCm * cm;
            bool still = leaderVelocity.sqrMagnitude <= stillLimit * stillLimit && !forbidIdle;
            if (still) m.idleTimer += dt;
            else
            {
                m.idleTimer = 0f;
                if (m.idle) { ReleaseIdleSlot(m); m.idle = false; m.offset = PickRandomOffset(); m.targetAge = 0f; }
            }
            if (!m.idle && !string.IsNullOrEmpty(m.equippedId) && m.idleTimer >= IdleAfterSeconds)
            {
                m.idle = true;
                m.idleSlot = AcquireIdleSlot();
                // 待机落点 = leader + 池中偏移（UE 的 x=z=0，只有横向 y）。
                float y = m.idleSlot >= 0 ? IdleSlotYCm[m.idleSlot] : 0f;
                m.offset = new Vector2(y * cm, 0f);
                m.targetAge = 0f;
            }

            // 0x140cdf270：每帧把局部偏移叠加到角色当前世界位置。
            m.target = leader + m.offset;
            m.targetAge += dt;
            float arrive = ArriveDistanceCm * cm;
            bool arrived = (m.pos - m.target).sqrMagnitude <= arrive * arrive;
            if (!m.idle && (m.targetAge >= RetargetSeconds || arrived))
            {
                m.offset = PickRandomOffset();
                m.target = leader + m.offset;
                m.targetAge = 0f; // 原版 0x140cf0e76 同时重置 0x530 计时
            }
            // 宿主停靠近似：按剩余距离减速，普通跟随保持原有限速转向。
            float distToTarget = Vector2.Distance(m.pos, m.target);
            if (m.idle)
            {
                float stopRadius = Mathf.Max(arrive, 0.001f);
                if (distToTarget <= stopRadius)
                {
                    m.pos = m.target;
                    m.speed = 0f;
                    m.dir = Vector2.zero;
                    return;
                }
                float idleSpeed = Mathf.Min(DefaultMoveSpeedCm * cm, distToTarget * (1f - Mathf.Exp(-3f * dt)) / Mathf.Max(dt, .001f));
                Vector2 toward = (m.target - m.pos).normalized;
                m.pos += toward * idleSpeed * dt;
                m.dir = toward;
                m.speed = idleSpeed;
                return;
            }

            // 0x140ce5200：距离加速 + 预瞄 + 限速转向 + 匀速前进。
            float distCm = Vector2.Distance(m.pos, leader) / cm;
            float bonus = Mathf.Min(BonusCap, Mathf.Max(0f, (distCm - RangeForSpeedBonusCm) * .05f));
            float speed = DefaultMoveSpeedCm * cm * (1f + bonus);
            m.speed = speed;
            float planarDist = Vector2.Distance(m.pos, m.target);
            float leadTime = Mathf.Min(planarDist / Mathf.Max(speed, .0001f), LeadTimeCap);
            Vector2 aim = m.target + leaderVelocity * leadTime;
            Vector2 desired = aim - m.pos;
            if (desired.sqrMagnitude > 1e-8f)
            {
                float turn = RotationSpeedDeg * (1f + .5f * (bonus + m.targetAge));
                float maxAngle = Mathf.Min(180f, turn * dt);
                float from = Mathf.Atan2(m.dir.y, m.dir.x) * Mathf.Rad2Deg;
                float to = Mathf.Atan2(desired.y, desired.x) * Mathf.Rad2Deg;
                float ang = Mathf.MoveTowardsAngle(from, to, maxAngle) * Mathf.Deg2Rad;
                m.dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            }
            m.pos += m.dir * speed * dt;
        }

        // ---------------- 粒子模拟（PS_Spirit 五层） ----------------

        void SpawnTailShard(Mote m, ref int alive, Vector2 birth, float age)
        {
            if (alive >= SparkCap || m.partCount >= MaxParticles) return;
            // PS_Spirit E4: Rate=200, Size=2..12, Life=.25..5, constant alpha.
            // The host caps the active count and samples the measured mote path.
            float size = Rnd(m, SparkSizeMinCm, SparkSizeMaxCm);
            float life = Rnd(m, SparkLifeMin, SparkLifeMax);
            int i = m.partCount;
            Spawn(m, KindHahen, ModeWorld, CurveTail, life, size, 1f, 0f, 1f, 1f);
            if (m.partCount <= i) return;
            var p = m.parts[i];
            p.pos = birth + new Vector2(Rnd(m, -1f, 1f), Rnd(m, -2f, 2f)) * cm;
            p.vel = Vector2.zero;
            p.age = age;
            p.stretch = false;
            p.rotRate = Rnd(m, -1.2f, 1.2f);
            p.tint = Rnd(m) < SparkWarmChance ? 1f : 0f;
            m.parts[i] = p;
            alive++;
        }

        // 三颗必须完全同构：每颗使用相同种子的独立随机流，
        // 因此同一时刻的尺寸、寿命、旋转、散布序列完全一致，只有运动轨迹不同。
        static float Rnd(Mote m) { return Rnd(m, 0f, 1f); }

        static float Rnd(Mote m, float a, float b)
        {
            uint x = m.rng;
            x ^= x << 13; x ^= x >> 17; x ^= x << 5;
            m.rng = x;
            return a + (b - a) * ((x >> 8) / 16777216f);
        }

        void Spawn(Mote m, int kind, int mode, int curve, float life, float sizeCm,
                   float sizeFrom, float sizeTo, float alpha0, float alpha1)
        {
            if (m.partCount >= MaxParticles) return;
            var p = new Particle();
            p.kind = kind; p.mode = mode; p.curve = curve;
            p.life = life; p.age = 0f;
            p.sizeCm = sizeCm; p.sizeFrom = sizeFrom; p.sizeTo = sizeTo;
            p.alpha0 = alpha0; p.alpha1 = alpha1;
            p.rot = Rnd(m, 0f, Mathf.PI * 2f);
            p.rotRate = Rnd(m, 0f, 1f);
            p.capIndex = m.partCount;
            p.pos = m.pos;
            p.off = Vector2.zero;
            p.vel = Vector2.zero;
            p.anchor = m.pos;
            m.parts[m.partCount++] = p;
        }

        void LegacyStepParticlesUnused(Mote m, float dt)
        {
            if (m.hidden) return;
            // 原版世界空间发射器不会把发射器速度传给粒子，粒子留在出生点，
            // 跟随对象移动时才形成身后拖尾。宿主早期把它写成“继承速度”会抹掉尾迹。
            m.seeded = true;

            // E0: one source Burst at time zero; the source data has no repeating rate.
            if (!m.ballBurstDone)
            {
                Spawn(m, KindBall, ModeLocal, CurveMain, BallLife, BallSizeCm, .95f, .95f, .80f, .35f);
                m.ballBurstDone = true;
            }

            // E1 主体旋涡光球：Duration 0.2 + Burst 1，局部空间，0.5s 生命。
            m.accCore += dt;
            while (m.accCore >= CoreInterval)
            {
                m.accCore -= CoreInterval;
                int i = m.partCount;
                Spawn(m, KindSpirit, ModeLocal, CurveMain, CoreLife, Rnd(m, CoreSizeMinCm, CoreSizeMaxCm), .8f, 1f, 1f, 1f);
                if (m.partCount > i)
                {
                    var p = m.parts[i];
                    float a = Rnd(m, 0f, Mathf.PI * 2f);
                    p.vel = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rnd(m, 0f, 2f) * cm;
                    // Required_3 -> RotationRate_7: 0..1 turns/s, not radians/s.
                    p.rotRate *= Mathf.PI * 2f;
                    m.parts[i] = p;
                }
            }

            // E2 主体残影：Rate 2（0.5s 间隔）+ Burst 1，速度对齐，世界空间，1s 生命。
            m.accGhost += dt;
            while (m.accGhost >= GhostInterval)
            {
                m.accGhost -= GhostInterval;
                int i = m.partCount;
                // Required_4 明确 bUseLocalSpace=true：残影跟着亮核走，只沿速度方向拉长。
                Spawn(m, KindSpirit, ModeLocal, CurveGhost, GhostLife,
                    Rnd(m, GhostSizeMinCm, GhostSizeMaxCm), 1f, 0f, 1f, 1f);
                if (m.partCount > i)
                {
                    var p = m.parts[i];
                    float a = Rnd(m, 0f, Mathf.PI * 2f);
                    p.vel = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * Rnd(m, 0f, GhostSpeedCm) * cm;
                    p.stretch = false;
                    p.rot = Mathf.Atan2(p.vel.y, p.vel.x);
                    p.rotRate = 0f;
                    m.parts[i] = p;
                }
            }

            // E3 尘埃：Rate 20/s，球内出生 + 环绕，世界空间。
            m.accDust += dt * DustRate;
            while (m.accDust >= 1f)
            {
                m.accDust -= 1f;
                int i = m.partCount;
                // ColorOverLife_16：Alpha 0.25 → 0（TimeScale 1.25），宿主用顶点 alpha 复现
                Spawn(m, KindHahen, ModeOrbit, CurveDust,
                    Rnd(m, DustLifeMin, DustLifeMax), Rnd(m, DustSizeMinCm, DustSizeMaxCm), 1f, 0f, .25f, 0f);
                if (m.partCount > i)
                {
                    var p = m.parts[i];
                    float a = Rnd(m, 0f, Mathf.PI * 2f);
                    // Orbit OffsetAmount=(2..20, 8..20, 0..20)，投影后取 8..22cm 半径。
                    float r = Rnd(m, DustOrbitMinCm, DustOrbitMaxCm) * cm;
                    // StartRotationRate 0..1 是“每秒转数”，换成弧度是 0..2π。
                    p.orbitR = r; p.orbitA = a; p.orbitW = Rnd(m, .8f, Mathf.PI * 2f) * (Rnd(m) < .5f ? -1f : 1f);
                    p.anchor = m.pos;
                    // LocationPrimitiveSphere：半径 5、仅表面。
                    p.off = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * DustSphereCm * cm;
                    // Velocity=(0,±4,±20)：屏幕横向 ±4、纵向 ±20。
                    p.vel = new Vector2(Rnd(m, -4f, 4f), Rnd(m, -20f, 20f)) * cm;
                    m.parts[i] = p;
                }
            }

            // 积分与回收
            for (int i = m.partCount - 1; i >= 0; i--)
            {
                var p = m.parts[i];
                p.age += dt;
                if (p.age >= p.life) { m.parts[i] = m.parts[--m.partCount]; continue; }
                if (p.mode == ModeLocal)
                {
                    p.off += p.vel * dt;
                    p.pos = m.pos + p.off;
                }
                else if (p.mode == ModeOrbit)
                {
                    p.orbitA += p.orbitW * dt;
                    p.off += p.vel * dt;
                    p.pos = p.anchor + new Vector2(Mathf.Cos(p.orbitA), Mathf.Sin(p.orbitA)) * p.orbitR + p.off * .25f;
                }
                else
                {
                    p.pos += p.vel * dt;
                }
                p.rot += p.rotRate * dt;
                m.parts[i] = p;
            }

            // 先更新旧粒子，再按发射时刻补入本帧新粒子，避免新粒子多老化一帧。
            int alive = 0;
            for (int i = 0; i < m.partCount; i++)
                if (m.parts[i].curve == CurveTail) alive++;
            Vector2 segment = m.pos - new Vector2(m.lastPosX, m.lastPosY);
            float travelledCm = segment.magnitude / Mathf.Max(cm, .0001f);
            float motionSpeedCm = travelledCm / Mathf.Max(dt, .0001f);
            m.trailSpeed = Mathf.Lerp(m.trailSpeed, motionSpeedCm,
                1f - Mathf.Exp(-dt / Mathf.Max(TailSpeedReleaseSeconds, .001f)));
            if (travelledCm > 1e-5f)
            {
                m.accSlowSpark = 0f;
                Vector2 from = new Vector2(m.lastPosX, m.lastPosY);
                float segmentWorld = Vector2.Distance(from, m.pos);
                float covered = m.accSpark;
                float minSpacing = motionSpeedCm < TailSlowSpeedCm ? TailSlowSpacingMinCm : TailFastSpacingMinCm;
                float maxSpacing = motionSpeedCm < TailSlowSpeedCm ? TailSlowSpacingMaxCm : TailFastSpacingMaxCm;
                while (covered <= segmentWorld + 1e-6f)
                {
                    float birthFraction = Mathf.Clamp01(covered / segmentWorld);
                    SpawnTailShard(m, ref alive, Vector2.Lerp(from, m.pos, birthFraction), dt * (1f - birthFraction));
                    covered += Rnd(m, minSpacing, maxSpacing) * cm;
                }
                m.accSpark = covered - segmentWorld;
            }
            else
            {
                m.accSpark = 0f;
                m.accSlowSpark = 0f;
            }
        }

        // 显示色：原版 ColorOverLife 经 UE tonemap+bloom 后的实测落点（见 PaletteMain 注释）。
        static Color CurveColor(int curve, float t, float tint)
        {
            if (curve == CurveDust) return PaletteDust;
            if (curve == CurveTail)
            {
                t = Mathf.Clamp01(t * TailColorTimeScale);
                // Unity vertex colors are LDR here; preserve the source HDR endpoints and let the
                // host's existing additive/alpha material path apply its own clamping.
                return Color.Lerp(new Color(2f, 1f, .1f), new Color(1f, 0f, 1.5f), t);
            }
            // 原版 TimeScale=2.857143：曲线在寿命约 35% 时已经走完，
            // 之前漏乘导致整条拖尾长期停在暖白段，是实机发白的主要原因之一。
            t = Mathf.Clamp01(t * 2.857143f);
            for (int i = 1; i < PaletteMainT.Length; i++)
            {
                if (t <= PaletteMainT[i])
                {
                    float k = (t - PaletteMainT[i - 1]) / (PaletteMainT[i] - PaletteMainT[i - 1]);
                    return Color.Lerp(PaletteMain[i - 1], PaletteMain[i], Mathf.Clamp01(k));
                }
            }
            return PaletteMain[PaletteMain.Length - 1];
        }

        void LegacyDrawUnused(Bounds lilyBounds, MeshRenderer sorting, bool visible)
        {
            float z = lilyBounds.center.z - .02f;
            Array.Clear(ballColors, 0, ballColors.Length);
            Array.Clear(spiritColors, 0, spiritColors.Length);
            Array.Clear(hahenColors, 0, hahenColors.Length);
            int nb = 0, ns = 0, nh = 0;

            for (int i = 0; i < Count; i++)
            {
                var m = motes[i];
                if (m.hidden) continue;
                float bright = m.brightness * (m.idle ? .82f : 1f) * (1f - m.displayAlpha);
                // 暖白亮芯与粉雾外晕已由烘焙贴图 companion_t_orb 一并承担，这里不再单画白芯。
                for (int j = 0; j < m.partCount; j++)
                {
                    var p = m.parts[j];
                    float t = p.age / p.life;
                    // SizeMultiplyLife：柔光球 0.95→1.0→0.95 的呼吸，其余按起点→终点线性。
                    float mul = Mathf.Lerp(p.sizeFrom, p.sizeTo, t);
                    if (p.curve == CurveTail) mul *= 1f - t;
                    if (p.kind == KindBall)
                    {
                        float breath = t <= .5f
                            ? Mathf.SmoothStep(BallBurstSizeMin, BallBurstSizePeak, t * 2f)
                            : Mathf.SmoothStep(BallBurstSizePeak, BallBurstSizeMax, (t - .5f) * 2f);
                        mul *= breath / Mathf.Max(p.sizeFrom, .001f);
                    }
                    // Captured GPU curve endpoints: core 16->20cm, companion 30->0cm.
                    if (p.kind == KindSpirit)
                        mul = (p.curve == CurveGhost ? 30f * (1f - t) : 16f + 4f * t) / Mathf.Max(p.sizeCm, .001f);
                    float visualScale = p.curve == CurveTail ? TailDrawScale : LilyPlugin.CompanionScale;
                    float size = (p.kind == KindBall ? OrbDrawCm : p.sizeCm) * mul * cm * visualScale;
                    if (size <= 0f) continue;
                    var c = p.kind == KindBall ? BallCore : CurveColor(p.curve, t, p.tint);
                    float alphaT = p.curve == CurveDust ? Mathf.Clamp01(t * 1.25f) : t;
                    float sx = size, sy = size;
                    if (p.curve == CurveGhost)
                    {
                        // Required_4 -> SizeScaleBySpeed_0. Screen-plane speed is a host projection.
                        float speedCm = p.vel.magnitude / Mathf.Max(cm, .0001f);
                        sx *= Mathf.Min(Mathf.Max(speedCm, 1f), 1f);
                        sy *= Mathf.Min(Mathf.Max(speedCm, 1f), .6f);
                    }
                    float alpha = Mathf.Lerp(p.alpha0, p.alpha1, alphaT);
                    // 旋涡层压淡：原版亮核主要由加法柔光球构成，旋涡贴图只提供纹理细节
                    if (p.kind == KindBall) alpha = OrbAlpha * (p.alpha0 + (p.alpha1 - p.alpha0) * t);
                    else if (p.kind == KindSpirit)
                        alpha = (1f - t) * (p.curve == CurveGhost ? GhostAlpha : CoreAlpha);
                    if (p.mode != ModeLocal)
                    {
                        float trailCm = Vector2.Distance(p.pos, m.pos) / cm;
                        float renderedTrailCm = p.curve == CurveTail ? trailCm * TailDistanceScale : trailCm;
                        float fadeStart = TrailFadeStartCm, fadeEnd = TrailFadeEndCm;
                        float detailEnd = TrailFarMaxCm;
                        if (p.curve == CurveTail)
                        {
                            // Moving slowly: shorten the spatial footprint instead of letting a long,
                            // sparse high-speed trail hang behind the mote.
                            float speed01 = Mathf.Clamp01(m.trailSpeed / DefaultMoveSpeedCm);
                            float startCm = Mathf.Lerp(TailMinFadeStartCm, TailMaxFadeStartCm, speed01);
                            float endCm = Mathf.Lerp(TailMinFadeEndCm, TailMaxFadeEndCm, speed01);
                            detailEnd = endCm;
                            fadeStart = startCm * TailDistanceScale;
                            fadeEnd = endCm * TailDistanceScale;
                        }
                        float fade = Mathf.SmoothStep(1f, 0f,
                            Mathf.InverseLerp(fadeStart, fadeEnd, renderedTrailCm));
                        if (p.curve == CurveTail)
                        {
                            float near = 1f - Mathf.InverseLerp(TrailNearMinCm, detailEnd, renderedTrailCm);
                            alpha *= fade * Mathf.Lerp(TailFarOpacity, 1f, near) * TailOpacity;
                            float scale = Mathf.Lerp(TailFarScale, 1f, near);
                            // No extra near-core petal stretch: trail length is controlled only by distance.
                            sx = size * SparkStretchX * scale;
                            sy = size * SparkStretchY * scale;
                        }
                        else alpha *= fade;
                        if (alpha <= .001f) continue;
                    }
                    c.a = alpha * bright;
                    c.r *= bright; c.g *= bright; c.b *= bright;

                    // PSA_Velocity：原版按速度轻微拉长（1.0/0.6），落点仍是“点”而不是“条”。
                    // 朝向在生成时已决定（半数沿运动方向、半数随机），这里不再统一改写成
                    // “光球→碎屑”射线——那会把尾迹排成一排同向小棍，正是塑料感的来源。
                    float ang = p.rot;
                    if (p.stretch)
                    {
                        float width = Mathf.Lerp(1f, .82f, t); // 近核略粗，远端收成小点
                        if (p.curve != CurveTail)
                        {
                            sx *= SparkStretchX;
                            sy *= SparkStretchY;
                        }
                        sy *= width;
                    }

                    // 柔光：只给柔光球与旋涡亮核，按 bloom 的多级衰减做两tap
                    // 光球的外晕已烘焙进贴图，不再叠额外柔光（多叠会过曝成平光）
                    float[] gs = null, ga = null;
                    if (p.kind == KindSpirit && p.mode == ModeLocal) { gs = GlowScaleCore; ga = GlowAlphaCore; }
                    if (gs != null && LilyPlugin.CompanionGlow > 0f)
                    {
                        var gc = c;
                        gc.r = Mathf.Min(1f, gc.r * 1.05f);
                        gc.g = Mathf.Min(1f, gc.g * 1.05f);
                        gc.b = Mathf.Min(1f, gc.b * 1.05f);
                        for (int k = 0; k < gs.Length; k++)
                        {
                            gc.a = c.a * ga[k] * LilyPlugin.CompanionGlow;
                            AddQuad(ballVerts, ballColors, ref nb, p.pos, z - .004f - k * .0005f,
                                    sx * gs[k], sy * gs[k], ang, gc);
                        }
                    }

                    if (p.kind == KindBall)
                    {
                        AddQuad(ballVerts, ballColors, ref nb, p.pos, z, sx, sy, ang, c);
                        var inner = c;
                        inner.a = Mathf.Max(alpha * OrbInnerAlpha, OrbInnerAlphaFloor) * bright;
                        AddQuad(ballVerts, ballColors, ref nb, p.pos, z - .0002f,
                            sx * OrbInnerScale, sy * OrbInnerScale, ang, inner);
                    }
                    else if (p.kind == KindSpirit)
                    {
                        // VS pivot (-.5,-.4): center is +0.1 height along rotated Y.
                        Vector2 center = p.pos;
                        if (p.curve == CurveGhost)
                            center += new Vector2(-Mathf.Sin(ang), Mathf.Cos(ang)) * (sy * .1f);
                        AddQuad(spiritVerts, spiritColors, ref ns, center, z - .001f, sx, sy, ang, c);
                    }
                    else AddQuad(hahenVerts, hahenColors, ref nh, p.pos, z - .002f, sx, sy, ang, c);
                }
            }

            ballRenderer.enabled = visible && nb > 0;
            spiritRenderer.enabled = visible && ns > 0;
            hahenRenderer.enabled = visible && nh > 0;
            if (!visible) return;

            if (sorting != null)
            {
                CopySorting(ballRenderer, sorting, 0);
                CopySorting(hahenRenderer, sorting, 1);
                CopySorting(spiritRenderer, sorting, 2);
            }
            ballMesh.vertices = ballVerts; ballMesh.colors = ballColors; ballMesh.RecalculateBounds();
            hahenMesh.vertices = hahenVerts; hahenMesh.colors = hahenColors; hahenMesh.RecalculateBounds();
            spiritMesh.vertices = spiritVerts; spiritMesh.colors = spiritColors; spiritMesh.RecalculateBounds();
        }

        // 未使用的四边形写零尺寸 + 全透明，避免残留上一帧的像素。
        static void AddQuad(Vector3[] verts, Color[] colors, ref int quad, Vector2 p, float z,
                            float w, float h, float ang, Color c)
        {
            if ((quad + 1) * 4 > verts.Length) return;
            int n = quad * 4;
            float ca = Mathf.Cos(ang), sa = Mathf.Sin(ang);
            float ex = ca * (w * .5f), ey = sa * (w * .5f);
            float fx = -sa * (h * .5f), fy = ca * (h * .5f);
            verts[n] = new Vector3(p.x - ex - fx, p.y - ey - fy, z);
            verts[n + 1] = new Vector3(p.x + ex - fx, p.y + ey - fy, z);
            verts[n + 2] = new Vector3(p.x + ex + fx, p.y + ey + fy, z);
            verts[n + 3] = new Vector3(p.x - ex + fx, p.y - ey + fy, z);
            colors[n] = c; colors[n + 1] = c; colors[n + 2] = c; colors[n + 3] = c;
            quad++;
        }
    }
}
