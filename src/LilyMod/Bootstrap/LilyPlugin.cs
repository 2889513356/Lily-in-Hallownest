// 完整移植版入口：游戏启动后自动把莉莉的骨骼骨架挂到主角上。
// 旧的序列帧换皮（SkinPlugin）已停用，莉莉的渲染/行为全部由 LilyActor 接管。
using System.IO;
using BepInEx;
using BepInEx.Configuration;
using UnityEngine;

namespace LilyMod
{
    [BepInPlugin("com.lilymod.actor", "Lily Mod - Full Port", "0.2.0")]
    public class LilyPlugin : BaseUnityPlugin
    {
        public static float Scale = 1.25f;
        public static float EleineFxScale = 1.8f;
        // 三颗伴随光点（PS_Spirit）的屏幕倍率与柔光强度。
        // 原版 EL 的莉莉在 1080p 约 200px 高，光球约 24px；HK 里人物像素更少，
        // 1:1 物理尺寸会让光球只有 10px 左右、看不出旋涡与碎屑结构，故默认放大。
        public static float CompanionScale = 1.6f;
        public static float CompanionGlow = .55f;
        public static float EleineStaffFxScale = 3.6f;
        void OnDestroy() => LilyRuntimeResources.Release();
        public static float YOffset = 0f;
        public static int SortOffset = 0;
        public static bool UseKnight = true;
        public static float AttackDuration = 0.55f; // 保底值（表没配全时用）
        // EL 的五刀节奏各不相同：前三刀极快，第四刀略顿，第五刀是慢收招
        public static float[] AttackDurations = new float[]
        {
            0.5f,
            0.5f,
            0.5f,
            0.5f,
            0.933f
        };
        public static float ComboEndLock = 1.0f;
        public static float LockTail = 0.4f;
        // EL 原作数据（ca_s5000_lv3_attack_fowerd_*）：DashDistance = 40（厘米）
        // 莉莉身高约 150cm ≈ 2.54 个空洞骑士单位 ⇒ 40cm ≈ 0.68 单位
        public static float AttackLungeDistance = 0.68f;
        public static float AttackLungeTime = 0.15f;
        public static float SitYOffset = 0f; // 坐下时整体上下微调（正数上移）       // 出招窗口结束后仍保持禁移动的时长（秒）
        public static float HitDelay = 0.25f; // 保底值
        // 实测原值（追踪剑骨骼纵向速度最快的那一帧），不做任何人工调整：
        //   A/B/C = 0.033s、D = 0.100s、E = 0.467s
        public static float[] HitDelays = new float[]
        {
            0.033f,
            0.033f,
            0.033f,
            0.1f,
            0.467f
        }; // 五段收招后的禁刀时长（EL 动画 0.933s + 收招）
        public static float SwingSpeed = 0.75f; // 挥砍动画速度倍率（1=原速，越小越慢）
        public static bool HideNailFx = true; // EL 弧光特效接管时隐藏 HK 原生斩击
        // ---- EL 攻击特效 v2（Unity 粒子系统，六发射器复刻 EL ps_s5000_*，数据见 FxPsData.cs）----
        public static bool AttackFx = true; // EL 攻击特效总开关（弧光/液体/碎片/扭曲）
        // 伴随灵光独立于挥刀火星和角色本体柔光。
        public static bool AmbientFx = true;
        // Host playtest controls, not claimed original EL coefficients.
        public static float KnightDustDensity = 2f, KnightDustExposure = .045f, KnightDustHalo = .70f;
        // EL 空战经济（原版规则，数据实锤于 enderlilies/content/_zenith/gameplay/commandactions/
        //   spirits/s5000_unknown/ 下的 ca_s5000_airattack01/02/03）：
        //   - 空中连击是独立的三段（地上五段），每次升空只能出 3 次空中攻击
        //   - 每个空中命令动作都带 bResetVelocity=True（地上攻击没有）⇒ 出招瞬间重置速度，
        //     角色滞留空中，这就是原作"空攻悬停"的来源
        //   - 落地/爬墙回复次数
        // pogo（空中下劈）不占次数：它是空洞骑士的硬性通行条件，单独一批处理。
        public static int AirAttackCount = 5; // 每次升空的空中攻击次数（EL 原版=3，0=不限）
        public static bool ExperimentalLedgeClimb = false;
        // EL 原版爬墙：贴墙由 s5070 狼骑士抓住并悬停，可按上攀爬；不再是 HK 的贴墙下滑。
        public static bool WallClimb = true;
        // EL 原版抓墙只有 wall_grab_start/loop 两个动作，没有循环攀爬动画：
        // 上升靠 CA_JumpFromWall（跳跃、方向含 Up）连续墙跳，所以默认不提供"按住上匀速爬"。
        public static float WallClimbSpeed = 0f; // >0 时按住上可匀速上爬（非原版，辅助选项）
        public static bool WallClimbAutoCatch = true; // EL 的 WallGrabComponent 自动吸附墙面
        public static float WolfScale = 0.76f; // 狼相对莉莉骨架的显示比例（EL 原版实测：暖色轮廓高=莉莉1.93倍）
        public static float WallGrabGap = 0.26f; // 抓墙时莉莉"身体边缘"到墙面的可见空隙（狼的爪子扣墙、莉莉被抱在怀里）
        public static float WallGrabDrop = 0.20f; // 抓墙时莉莉整体再往下沉一点（世界单位，狼的位置不受影响）
        public static float WallWolfLift = 0.06f; // 抓墙时狼整体上移一点（世界单位）
        public static bool WallWolfKeepFacing = false; // true=狼不镜像（手会离开墙面）；false=按墙侧镜像，让爪/刀抵住墙面
        public static bool AirAttackHover = true; // 空中攻击期间悬停（EL 的 bResetVelocity）
        // 攻击范围倍率。HK 的骨钉判定在 NailSlash 组件的 PolygonCollider2D 上，
        // StartSlash() 按 localScale 缩放（原版：长钉×1.15 / 螳螂×1.25 / 双×1.4）。
        // 1.0 = 原版长度；EL 的骑士大剑明显更长，默认 1.5。
        public static float AttackRangeMultiplier = 1.5f;
        void Awake()
        {
            ModLog.Log = Logger;
            SpiritMenu.SetWesternMerchantEnabled(true);
            EleineFxScale = Mathf.Clamp(Config.Bind("Eleine", "FxScale", 1.8f, "魔女球体、蓄能、挥杖特效视觉倍率；不改变角色、弹道或伤害判定。重启生效。").Value, .5f, 4f);
            CompanionScale = Mathf.Clamp(Config.Bind("Companion", "Scale", 1.6f, "莉莉身边三颗伴随光点的视觉倍率。1.6 按目标图亮核约 22–26px 校准；" + "只改视觉，不改移动、显隐或技能逻辑。重启生效。").Value, .35f, 4f);
            CompanionGlow = Mathf.Clamp(Config.Bind("Companion", "Glow", .55f, "伴随光点的柔光/bloom 近似强度（0 关闭，0.55 为实机校准值）。重启生效。").Value, 0f, 2.5f);
            EleineStaffFxScale = Mathf.Clamp(Config.Bind("Eleine", "StaffFxScale", 3.6f, "仅挥杖光弧视觉倍率，独立于魔法球FxScale；默认较v11.6挥杖放大两倍。").Value, .5f, 8f);
            try
            {
                EleineFx.Preload();
            }
            catch (System.Exception e)
            {
                ModLog.Error("Eleine FX preload failed: " + e.Message);
            }

            try
            {
                SpiritWarmAura.Warm();
            }
            catch (System.Exception e)
            {
                ModLog.Warn("Spirit warm aura preload failed: " + e.Message);
            }

            try
            {
                KnightSpiritBodyFx.Warm();
                KnightSpiritTransitionFx.Warm();
            }
            catch (System.Exception e)
            {
                ModLog.Warn("Knight transition preload failed: " + e.Message);
            }

            try
            {
                WesternMerchantNativeMaterial.Warm();
                WesternMerchantFx.Warm();
            }
            catch (System.Exception e)
            {
                ModLog.Error("Western Merchant source FX preload failed: " + e);
            }

            // Fifth-strike ground atlases are 3x48 MiB RGBA and used to be decoded
            // on the sword-contact frame (measured 333 ms there on 2026-11-10).
            try
            {
                KnightGroundRebuiltFx.Warm();
            }
            catch (System.Exception e)
            {
                ModLog.Warn("Knight ground warm failed: " + e.Message);
            }

            ExperimentalLedgeClimb = Config.Bind("Movement", "ExperimentalLedgeClimb", true, "Static-terrain ledge climb playtest. Conservative route differs from EL; set false to disable.").Value;
            WallClimb = Config.Bind("Movement", "WallClimb", true, "EL 原版爬墙：贴墙时由狼骑士（s5070）抓住并悬停，按住上可向上攀爬，到顶翻越。" + "设为 false 回到空洞骑士的贴墙下滑。").Value;
            WallClimbSpeed = Mathf.Clamp(Config.Bind("Movement", "WallClimbSpeed", 0f, "抓墙时按住上的上升速度（世界单位/秒）。EL 原版没有循环攀爬动画（上升靠连续墙跳），默认 0 = 原版行为；" + "设为 >0 可额外获得匀速上爬（辅助选项）。").Value, 0f, 8f);
            WallClimbAutoCatch = Config.Bind("Movement", "WallClimbAutoCatch", true, "EL 的 WallGrabComponent 会自动吸附墙面：空中下落贴近墙壁即抓住，不需要一直按住方向。" + "需要螳螂爪（HK 的墙跳能力）。设为 false 则只在贴墙滑落时抓墙。").Value;
            WallGrabDrop = Mathf.Clamp(Config.Bind("Movement", "WallGrabDrop", 0.20f, "抓墙时莉莉整体往下沉多少（世界单位）：只下沉她本人，狼的位置不动。" + "0 = 不下沉；莉莉身高约 2.5，0.20 约为身高的 8%。").Value, 0f, 1f);
            WallWolfKeepFacing = Config.Bind("Movement", "WallWolfKeepFacing", false, "抓墙时狼是否保持原始朝向（不镜像）。true=左右墙都是同一只手举刀、同一个侧面" + "（靠墙那侧变成身体/披风，骨刃朝外）；false=按墙在哪侧自动镜像，让骨刃抵在墙上。").Value;
            WallWolfLift = Mathf.Clamp(Config.Bind("Movement", "WallWolfLift", 0.06f, "抓墙时狼整体上移多少（世界单位）：正数=更高，负数=更低。").Value, -1f, 1f);
            WallGrabGap = Mathf.Clamp(Config.Bind("Movement", "WallGrabGap", 0.26f, "抓墙时莉莉身体边缘到墙面的可见空隙（世界单位）：狼的爪子扣在墙上，莉莉被抱在怀里，不和墙贴死。" + "空洞骑士的单位里莉莉身高约 2.5，0.26 ≈ 身高的 0.10；调大 = 离墙更远。").Value, 0f, 1.5f);
            WolfScale = Mathf.Clamp(Config.Bind("Movement", "WolfScale", 0.76f, "爬墙时狼骑士的骨架比例（EL 原版实测 0.76：狼的暖色轮廓高≈莉莉的1.93倍）。").Value, 0.2f, 2f);
            Scale = Config.Bind("General", "Scale", 1.25f, "莉莉整体缩放。1.0 ≈ 小骑士身高，1.25 为默认（比小骑士高一点，接近原作比例）。").Value;
            YOffset = Config.Bind("General", "YOffset", 0f, "站位上下微调。正数上移、负数下移；单位≈世界单位。").Value;
            SortOffset = Config.Bind("General", "SortingOrderOffset", 0, "渲染层级偏移。0 = 与小骑士完全一致；若莉莉被前景挡住可设为 1，若挡住前景设为 -1。").Value;
            string durStr = Config.Bind("Combat", "AttackDurations", "0.5,0.5,0.5,0.5,0.933", "五段连击每一刀的时长（秒，逗号分隔）。" + "前三刀很快，第五刀是慢收招。").Value;
            var parts = (durStr ?? "").Split(new[] { ',', ' ', ';', '	' }, System.StringSplitOptions.RemoveEmptyEntries);
            var list = new System.Collections.Generic.List<float>();
            foreach (var s in parts)
            {
                float v;
                if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                    list.Add(v);
            }

            if (list.Count >= 5)
                AttackDurations = list.ToArray();
            ModLog.Info("逐刀时长: " + string.Join(" / ", System.Linq.Enumerable.Select(AttackDurations, x => x.ToString("0.##"))));
            string hdStr = Config.Bind("Combat", "HitDelays", "0.033,0.033,0.033,0.1,0.467", "五刀各自的落剑延迟（秒，逗号分隔）。" + "数值来自对剑骨骼运动的实测。").Value;
            var hp = (hdStr ?? "").Split(new[] { ',', ' ', ';', '	' }, System.StringSplitOptions.RemoveEmptyEntries);
            var hl = new System.Collections.Generic.List<float>();
            foreach (var s in hp)
            {
                float v;
                if (float.TryParse(s, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v))
                    hl.Add(v);
            }

            if (hl.Count >= 5)
                HitDelays = hl.ToArray();
            HitDelay = Config.Bind("Combat", "HitDelay", 0.25f, "按下攻击到剑勈下、伤害生效的延迟（秒）。" + "0 = 空洞骑士原版（按下就出伤害），0.25 约为 EL 的手感。").Value;
            AttackLungeDistance = Config.Bind("Combat", "AttackLungeDistance", 0.68f, "\u51fa\u62db\u65f6\u9a91\u58eb\u6289\u7740\u8389\u8389\u524d\u51b2\u7684\u8ddd\u79bb\uff08EL \u539f\u4f5c DashDistance=40\uff09\u3002").Value;
            SitYOffset = Config.Bind("General", "SitYOffset", 0f, "\u5750\u6905\u5b50\u65f6\u4e0a\u4e0b\u5fae\u8c03\uff0c\u8ba9\u8389\u8389\u5750\u5728\u6905\u9762\u4e0a\u800c\u975e\u60ac\u7a7a\u3002").Value;
            AttackLungeTime = Config.Bind("Combat", "AttackLungeTime", 0.15f, "\u524d\u51b2\u7528\u65f6\uff08\u79d2\uff09\u3002").Value;
            LockTail = Config.Bind("Combat", "LockTail", 0.4f, "出招窗口结束后仍保持禁止移动的时长（秒）。" + "调大可以避免连续挥砍时能够行动。").Value;
            ComboEndLock = Config.Bind("Combat", "ComboEndLock", 1.0f, "第五段收招后的禁刀时长（秒）。").Value;
            AttackDuration = Config.Bind("Combat", "AttackDuration", 0.55f, "一次出刀的总时长（秒），同时决定锁定与冷却。EL 原作约 0.55，空洞骑士原版 0.35。").Value;
            SwingSpeed = Config.Bind("Combat", "SwingSpeed", 0.75f, "黑骑士挥砍动画的播放速度。1 = 原速，0.75 = 明显变慢（更有重量）。").Value;
            UseKnight = Config.Bind("Combat", "UseKnight", true, "平A由黑骑士（黄昏骑士）执行，莉莉播召唤动作。设为 false 则改回莉莉本体挥击。").Value;
            HideNailFx = Config.Bind("Combat", "HideNailSlashFx", true, "隐藏小骑士的骨钉斩击特效（白色弧光）。EL 移植版默认 true —— 斩击观感由黑骑士挥砍 + EL 粒子弧光负责；" + "设为 false 会额外保留原版特效（叠加显示）。").Value;
            DistortionFx.Enabled = Config.Bind("Refraction", "Enabled", true, "Independent background refraction; disable if incompatible.").Value;
            DistortionFx.Strength = Mathf.Clamp(Config.Bind("Refraction", "Strength", 2f, "Host peak displacement pixels per wave at 1080p, summed before background sampling; not an original EL projection coefficient (0..6). The shader restores PS21191's 4x output gain, so effective peak pixels = 4x this value.").Value, 0f, 6f);
            KnightDustDensity = Mathf.Clamp(Config.Bind("KnightParticles", "Density", 2f, "Host playtest density multiplier, not source rate. Only five-strike Dust (0.5..4).").Value, .5f, 4f);
            KnightDustExposure = Mathf.Clamp(Config.Bind("KnightParticles", "Exposure", .045f, "Host HDR display exposure, not original UE exposure (0.005..0.2).").Value, .005f, .2f);
            KnightDustHalo = Mathf.Clamp(Config.Bind("KnightParticles", "Halo", .70f, "Co-located soft halo strength; no extra particles (0..2).").Value, 0f, 2f);
            AmbientFx = Config.Bind("Combat", "AmbientFx", true, "莉莉的伴随灵光；独立于挥刀火星和莉莉的本体柔光。").Value;
            AttackFx = Config.Bind("Combat", "AttackFx", true, "EL 攻击特效（Unity 粒子系统）：斩击弧光三层 + 液体拖尾 + 碎片雨 + 扭曲热浪，" + "六发射器结构复刻 EL 原版 ps_s5000_*（数据见 FxPsData.cs）。设为 false 关闭。").Value;
            AttackRangeMultiplier = Config.Bind("Combat", "AttackRangeMultiplier", 1.5f, "攻击范围倍率。空洞骑士的骨钉判定是 NailSlash 的碰撞体（原版：长钉护符×1.15、螳螂×1.25）。" + "EL 的骑士大剑更长，默认 1.5；1.0 = 原版长度。").Value;
            AirAttackCount = Config.Bind("Combat", "AirAttackCount", 5, "每次升空可以发出的空中攻击次数。满级黑骑士为5段（ca_s5000_lv3_airattack01~05），" + "落地或爬墙后回复。pogo（空中下劈）不占次数。设为 0 关闭限制。").Value;
            AirAttackHover = Config.Bind("Combat", "AirAttackHover", true, "空中攻击期间悬停：出招时把纵向速度归零，角色滞留空中。 " + "对应 EL 原版空中命令动作的 bResetVelocity=True（地上攻击没有这个标志）。").Value;
            ModLog.Info($"EL 空战经济: 每次升空 {AirAttackCount} 次空中攻击（pogo 不占次数），悬停={(AirAttackHover ? "开" : "关")}");
            ModLog.Info($"EL 粒子特效={(AttackFx ? "开" : "关")} 攻击范围x{AttackRangeMultiplier:0.##} " + $"原版斩击特效={(HideNailFx ? "隐藏" : "保留")}");
            var go = new GameObject("LilyLoader");
            ImportedAudioMix.Install();
            LilyLoadArrival.Install();
            LilyHurtEffects.Install();
            LilyDeathPresentation.Install();
            MainWeaponBalance.Install();
            SpiritSceneContacts.Install();
            NewSpiritHitEffects.Install();
            MimicHooks.Install();
            HeadlessHooks.Install();
            RisingHooks.Install();
            DontDestroyOnLoad(go);
            SpiritBindings.Install();
            go.AddComponent<SpiritBindings>();
            go.AddComponent<MenuCursor>();
            go.AddComponent<SpiritHitStop>();
            go.AddComponent<LilyVitals>();
            go.AddComponent<LilyLoadRecovery>();
            go.AddComponent<LilyLoader>();
            ModLog.Info($"LilyMod 移植验证版 v11.13-TaperedContinuousTrail 已启动（骨骼动画方案） scale={Scale} yOffset={YOffset} sortOffset={SortOffset} 骑士站位={LilyActor.KnightFrontX}");
        }
    }

    public class LilyLoader : MonoBehaviour
    {
        Component _hero;
        float _retry;
        void Update()
        {
            if (LilyActor.Instance != null)
            {
                // 场景切换 / 角色重建后重新挂载
                if (_hero == null || LilyActor.Instance.transform.parent != _hero.transform)
                {
                    if (Time.time > _retry)
                        TryAttach();
                }

                return;
            }

            if (Time.time < _retry)
                return;
            TryAttach();
        }

        void TryAttach()
        {
            _retry = Time.time + 1f;
            try
            {
                var hero = HeroAccess.GetHeroInstance() as Component;
                if (hero == null)
                    return;
                string dir = Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "skin", "lily");
                if (!File.Exists(Path.Combine(dir, "p0001_Lily-data.skel")))
                {
                    ModLog.Warn("缺少莉莉骨架文件: " + dir);
                    _retry = Time.time + 30f;
                    return;
                }

                _hero = hero;
                if (LilyVitals.Instance == null)
                    gameObject.AddComponent<LilyVitals>();
                LilyActor.Attach(hero.gameObject, dir, LilyPlugin.Scale);
                if (SpiritMenu.Instance == null)
                    gameObject.AddComponent<SpiritMenu>();
            }
            catch (System.Exception e)
            {
                ModLog.Error("挂载失败: " + e.Message);
            }
        }
    }
}
