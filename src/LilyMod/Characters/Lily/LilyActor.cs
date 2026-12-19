// 莉莉完整移植的核心：在游戏内直接运行 Spine 骨骼动画。
// 与序列帧换皮方案的根本区别：
//   - 不占用小骑士图集，不烘焙帧，莉莉是 60fps 骨骼动画原样驱动
//   - 朝向 / 位移 / 缩放全部在骨架层面处理，不存在"图集矩形装不下"的问题
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using UnityEngine;
using SSkeleton = Spine.Skeleton;
using SAnim = Spine.Animation;
using SState = Spine.AnimationState;
using SStateData = Spine.AnimationStateData;
using SSkin = Spine.Skin;

namespace LilyMod
{
    public partial class LilyActor : MonoBehaviour
    {
        // 莉莉 idle 身高 519.4 骨架单位；小骑士约 2.03 世界单位
        public const float UnitsPerSkeleton = 2.03f / 519.4f;
        // 小骑士精灵的脚底并不在 hero 原点上（tk2d 锚点偏上），实测 Idle 帧 pos_y0 = -1.406。
        // 莉莉必须下移同样的量，否则会站在小骑士头上。
        public const float HeroFootOffsetY = -1.406f;
        // 坐姿抬升量，从游戏帧数据算出来的（不是估的）：
        //   站姿 Idle    pos_y0 = -1.406（精灵底边 = 地面）
        //   坐姿 Sit Idle pos_y0 = -1.156（最低点 = 悬空的脚，比地面高 0.25）
        // 所以坐下时要把莉莉整体抬高 0.25，否则她会像坐在地上。
        public const float SitLift = 0.25f;
        // 骑士的站位：负值 = 莉莉身后（原作里是莉莉在前、骑士在后方挥剑）
        public const float KnightBehindX = -0.45f;
        // 现在所有平A都由骑士发起 —— 他站到莉莉**前方**，攻击判定、刀光、身体在同一条线上。
        // 只保留 pogo（空中下劈）由莉莉本人出手。
        public const float KnightFrontX = 0.62f;

        static LilyActor _instance;
        public static LilyActor Instance { get { return _instance; } }
        /// <summary>五段连击收招中（供 Harmony 拦截出刀使用）。</summary>
        public bool ComboLocked { get { return _knightControlled ? KnightAttackLocked : _comboLock > 0f; } }
        public float HudComboRecoveryStarted { get; private set; }
        public float HudComboRecoveryDuration { get; private set; }
        public float HudComboRecoveryLeft => _knightControlled
            ? (HudComboRecoveryDuration > 0f ? Mathf.Max(0f, _knightCombat.AttackLockUntil - Time.time) : 0f)
            : Mathf.Max(0f,_comboLock);

        /// <summary>
        /// EL 空战经济：这一刀能不能出。
        /// 规则（原版数据：ca_s5000_airattack01/02/03 三段 + bResetVelocity）：
        ///   - 每次升空只有 AirAttackCount 次空中攻击，落地/爬墙回复
        ///   - pogo（AttackDirection.downward）不占次数 —— 它是空洞骑士的通行手段
        ///   - 游泳中不算"升空"，不受限制
        /// 返回 false 时，调用方必须整个吃掉这次出刀（不出动画也不出伤害）。
        /// </summary>
        public bool CanStartAttack(string attackDir)
        {
            if (PoundActive) return false;
            if (LilyPlugin.AirAttackCount <= 0) return true;          // 0 = 不限制
            if (CS("onGround") || CS("swimming")) return true;        // 地面/水里没有"升空"
            if (string.Equals(attackDir, "downward", StringComparison.OrdinalIgnoreCase)) return true;  // pogo 豁免
            if (_airAttacksLeft > 0) return true;
            if (_airBlockLog < 6)
            {
                _airBlockLog++;
                ModLog.Info("空中攻击次数用完（EL 规则：每次升空 " + LilyPlugin.AirAttackCount +
                            " 次，落地/爬墙回复，pogo 不占次数）—— 不出刀也不出伤害");
            }
            return false;
        }

        /// <summary>当前这一刀是不是空中下劈（pogo）。pogo 不悬停、不压速度 —— 反弹是通行手段。</summary>
        public bool PogoAttackActive { get { return _attackIsPogo && _attackTimer > 0f; } }

        /// <summary>
        /// EL 空攻悬停：非 pogo 的空中攻击期间把纵向速度归零。
        /// 对应原版空中命令动作的 bResetVelocity=True（出招瞬间重置速度，角色滞留空中）。
        /// </summary>
        public bool AirHoverActive
        {
            get
            {
                return LilyPlugin.AirAttackHover && Time.time < _airHoverUntil && !_attackIsPogo && SpiritAir && !SpiritUnavailable && !CS("wallSliding");
            }
        }
        /// <summary>
        /// 攻击窗口供出招判定使用，覆盖三段：
        ///   出招窗口（挥砍+后摇）→ 收招禁刀期 → 窗口结束后的 LockTail 尾巴。
        /// 加上尾巴是为了让"连续挥砍之间"也不能行动。
        /// </summary>
        public bool AttackWindowActive
        {
            get
            {
                if (_knightControlled) return KnightMoveLocked;
                if (_attackTimer > 0f) return true;
                if (_comboLock > 0f) return true;
                if (_lastAttackAt > -9f && Time.time - _lastAttackAt < LilyPlugin.LockTail) return true;
                return false;
            }
        }
        // 下劈结束后 LockTail 可能仍在计时。整个窗口都保留原生移动和反弹。
        internal bool AttackMoveLocked => !_attackIsPogo && AttackWindowActive;

        /// <summary>当前这一刀的时长（供 Harmony 改写游戏出刀）。</summary>
        public float CurrentAttackDuration { get { return _attackTotal > 0.05f ? _attackTotal : LilyPlugin.AttackDuration; } }
        /// <summary>骑士挥砍本身的时长（不含起手延迟）。</summary>
        public float SwingDuration { get { return _swingDur > 0.05f ? _swingDur : LilyPlugin.AttackDuration; } }

        /// <summary>
        /// 玩家按下攻击（由 Harmony 拦截到）。只播动作，**不出伤害**；
        /// 等剑落下（HitDelay）后由 AttackPatch.Flush() 补发游戏真正的出刀。
        /// attackDir 是被拦截的 Attack(AttackDirection) 参数名（normal/upward/downward），
        /// 用来识别 pogo；为空时按普通攻击处理。
        /// </summary>
        public void OnAttackPressed(string attackDir)
        {
            if (CS("dead") || HeroState().ToLower().Contains("dead")) return;
            if (CS("dashing") || CS("shadowDashing") || CS("backDashing")) return;
            if (CS("recoiling")) return;
            // 游泳中不算"升空"：水里既没有次数限制，也不该切空中动画
            bool air = !CS("onGround") && !CS("swimming");
            BeginAttack(air, air && string.Equals(attackDir, "downward", StringComparison.OrdinalIgnoreCase), attackDir);
        }

        // ---- 骨架 ----
        Spine.SkeletonData _data;
        SSkeleton _skeleton;
        SSkeleton _probe;              // 用于朝向判定的独立骨架，不干扰渲染
        SState _state;
        float _scale = 1.25f;

        // ---- 渲染 ----
        Mesh _mesh;
        MeshRenderer _renderer;
        Material _mat;
        Transform _hero;
        readonly List<Renderer> _hidden = new List<Renderer>(4);
        float _footDelta;              // 脚底相对 root 骨的高度（用 setup pose 测一次，固定值）
        readonly List<Vector3> _verts = new List<Vector3>(2048);
        readonly List<Vector2> _uvs = new List<Vector2>(2048);
        readonly List<Color32> _cols = new List<Color32>(2048);
        readonly List<int> _tris = new List<int>(4096);
        float[] _wv = new float[2048];

        // ---- 朝向判定缓存：动画名 -> 是否原生朝左 ----
        static readonly Dictionary<string, bool> _flipCache = new Dictionary<string, bool>();

        // ---- HK 状态反射缓存 ----
        // 用游戏当前播放的动画名判断"坐在椅子上"，和原版状态完全同步
        object _animator;
        PropertyInfo _piCurrentClip;
        FieldInfo _fiClipName;
        string _curClip;

        FieldInfo _fiHeroState, _fiCState, _fiMoveInput, _fiVertInput, _fiVelocity,
                  _fiAttackTime, _fiHardLand, _fiDashTimer,
                  _fiAttackCooldown, _fiAttackDuration, _fiAltAttackTime;
        Dictionary<string, FieldInfo> _cStateBools;

        // ---- 行为状态 ----
        string _curAnim;
        bool _curLoop;
        bool _wasAirborne;
        float _landTimer;
        float _damageTimer;

        // ---------------- 装配 ----------------

        public static LilyActor Attach(GameObject hero, string elDir, float scale)
        {
            if (_instance != null) { UnityEngine.Object.Destroy(_instance.gameObject); _instance = null; }

            var go = new GameObject("LilyActor");
            go.transform.SetParent(hero.transform, false);
            go.transform.localPosition = new Vector3(0f, HeroFootOffsetY + LilyPlugin.YOffset, 0f);
            go.transform.localScale = Vector3.one;
            go.transform.localRotation = Quaternion.identity;
            var a = go.AddComponent<LilyActor>();
            if (!a.Init(hero, elDir, scale))
            {
                UnityEngine.Object.Destroy(go);
                return null;
            }
            _instance = a;
            return a;
        }

        bool Init(GameObject hero, string elDir, float scale)
        {
            _hero = hero.transform;
            _scale = scale > 0.01f ? scale : 1.25f;

            try
            {
                var loader = new NullTextureLoader();
                var atlas = new Spine.Atlas(new StreamReader(Path.Combine(elDir, "p0001_Lily_1024.atlas")), elDir, loader);
                var bin = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)) { Scale = 1f };
                using (var fs = File.OpenRead(Path.Combine(elDir, "p0001_Lily-data.skel")))
                    _data = bin.ReadSkeletonData(fs);

                _skeleton = new SSkeleton(_data);
                var combined = new SSkin("lily_all");
                foreach (var s in _data.Skins) combined.AddSkin(s);
                _skeleton.SetSkin(combined);
                _skeleton.SetSlotsToSetupPose();
                _probe = new SSkeleton(_data);
                var pskin = new SSkin("lily_probe");
                foreach (var s in _data.Skins) pskin.AddSkin(s);
                _probe.SetSkin(pskin);
                _probe.SetSlotsToSetupPose();
                _probe.UpdateWorldTransform();

                MeasureFootOffset();

                var sd = new SStateData(_data) { DefaultMix = 0.10f };
                _state = new SState(sd);

                CacheHeroReflection(hero);
                // 用 Harmony 直接改写游戏的出刀（时长/冷却/拒绝），不再靠反射改字段
                AttackPatch.Install(Obj());
                InstallPoundHooks();
                InstallHostActionHooks();

                // 贴图
                var tex = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!LoadPngStatic(tex, File.ReadAllBytes(Path.Combine(elDir, "p0001_Lily.png"))))
                {
                    ModLog.Warn("莉莉贴图加载失败");
                    return false;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                // 材质：克隆小骑士本体的 tk2d 材质，光照/色调与场景完全一致
                MeshRenderer srcR = hero.GetComponent<MeshRenderer>();
                if (srcR != null && srcR.sharedMaterial != null)
                {
                    _mat = new Material(srcR.sharedMaterial) { mainTexture = tex };
                    ModLog.Info("使用小骑士 tk2d 材质克隆: " + srcR.sharedMaterial.shader.name);
                }
                else
                {
                    Shader sh = Shader.Find("Sprites/Default");
                    if (sh == null) sh = Shader.Find("Unlit/Transparent");
                    if (sh == null) sh = Shader.Find("Unlit/Texture");
                    _mat = new Material(sh) { mainTexture = tex, color = Color.white };
                    ModLog.Info("回退到 Sprites/Default 材质");
                }

                // 网格物体（挂在自身 GameObject 上）
                var self = gameObject;
                var mf = self.AddComponent<MeshFilter>();
                _mesh = new Mesh { name = "LilyMesh" };
                _mesh.MarkDynamic();
                mf.sharedMesh = _mesh;
                _renderer = self.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = _mat;
                _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                _renderer.receiveShadows = false;
                CopySorting(hero, _renderer, gameObject.transform);

                CollectHeroRenderers(hero);
                // 原版斩击特效：EL 弧光（PS 粒子版）接管时隐藏，否则保留
                // 攻击视觉仅属于黑骑士，不再由旧配置放行玩家骨钉刀光。
                HideNailSlashEffects(hero);

                // 黑骑士：莉莉平A的执行者（skin/knight/ 下的 s2002_Knight）
                string kDir = Path.Combine(Path.GetDirectoryName(elDir) ?? ".", "umbral");
                if (Directory.Exists(kDir) && Directory.GetFiles(kDir, "*.skel").Length > 0)
                {
                    _knight = KnightActor.Create(transform, kDir, new Vector3(KnightBehindX, 0.05f, 0f));
                    if (_knight != null) _knight.Disappeared += OnKnightDisappeared;
                }
                else
                    ModLog.Info("未找到黑骑士资源: " + kDir);

                // EL 攻击特效 v2（skin/fx/ 下的 Unity 粒子系统，六发射器复刻 EL ps_s5000_*）
                string fxDir = Path.Combine(Path.GetDirectoryName(elDir) ?? ".", "fx");
                if (Directory.Exists(fxDir) && Directory.GetFiles(fxDir, "*.png").Length > 0)
                    _fx = FxActor.Create(hero.transform, fxDir, _knight);
                else
                    ModLog.Info("未找到 EL 特效资源: " + fxDir);

                InitializeHostActionEffects();
                ModLog.Info($"莉莉骨架已挂载: {_data.Bones.Count}骨 {_data.Animations.Count}动画 scale={_scale:0.###}");
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("莉莉骨架初始化失败: " + e);
                return false;
            }
        }

        /// <summary>
        /// 完全沿用小骑士原本的渲染层级（图层 + 顺序 + 世界 z）。
        /// 之前给 sortingOrder 加了 1，结果莉莉盖在了场景前景之上——必须逐项对齐，不能偏移。
        /// </summary>
        static void CopySorting(GameObject hero, MeshRenderer r, Transform lily)
        {
            try
            {
                var src = hero.GetComponent<MeshRenderer>();
                if (src == null) { ModLog.Warn("找不到源渲染器，无法对齐层级"); return; }
                r.sortingLayerName = src.sortingLayerName;
                r.sortingLayerID = src.sortingLayerID;
                r.sortingOrder = src.sortingOrder + LilyPlugin.SortOffset;
                // z 也对齐：正交相机下 z 会参与排序
                var lp = lily.localPosition;
                lp.z = 0f;
                lily.localPosition = lp;
                ModLog.Info($"层级对齐: layer={src.sortingLayerName}({src.sortingLayerID}) order={src.sortingOrder}");
            }
            catch (Exception e) { ModLog.Warn("对齐层级失败: " + e.Message); }
        }

        /// <summary>
        /// 收集小骑士本体（根节点）上的所有渲染器。攻击特效、光效等都在子物体上，不受影响。
        /// </summary>
        void CollectHeroRenderers(GameObject hero)
        {
            _hidden.Clear();
            try
            {
                foreach (var r in hero.GetComponents<Renderer>())
                {
                    if (r == null || r == _renderer) continue;
                    if (r.gameObject != hero) continue;
                    string texInfo = "-";
                    try
                    {
                        var t = r.sharedMaterial != null ? r.sharedMaterial.mainTexture : null;
                        if (t != null) texInfo = t.name + " " + t.width + "x" + t.height;
                    }
                    catch { }
                    _hidden.Add(r);
                    ModLog.Info($"待隐藏: {r.GetType().Name} mat={(r.sharedMaterial != null ? r.sharedMaterial.name : "?")} tex={texInfo}");
                }
            }
            catch (Exception e) { ModLog.Warn("收集渲染器失败: " + e.Message); }

            // 兜底：根节点若没有渲染器，说明本体渲染在子物体上。
            // 找"当前激活 + 用原版角色图集(atlas0 4096²)"的渲染器；
            // 攻击特效/冲刺特效平时是关闭的，不会被误伤。
            if (_hidden.Count == 0)
            {
                foreach (var r in hero.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r == _renderer || r.gameObject == hero || IsNativePogoVisual(r.transform)) continue;
                    if (!r.gameObject.activeInHierarchy) continue;
                    Texture t = null;
                    try { t = r.sharedMaterial != null ? r.sharedMaterial.mainTexture : null; } catch { }
                    if (t == null || t.width != 4096 || t.height != 4096) continue;
                    _hidden.Add(r);
                    ModLog.Info("兜底隐藏: " + r.gameObject.name + " / " + r.GetType().Name);
                }
            }
            ModLog.Info($"小骑士本体渲染器 x{_hidden.Count}");
        }

        /// <summary>每帧强制关闭，防止被游戏逻辑重新启用。</summary>
        void KeepHeroHidden()
        {
            for (int i = 0; i < _hidden.Count; i++)
            {
                var r = _hidden[i];
                if (r == null) continue;
                if (r.enabled) r.enabled = false;
            }
        }

        /// <summary>
        /// 接管小骑士的骨钉斩击特效。它们不是本体渲染，而是挂在 Attacks 子物体下的
        /// 独立 sprite（Slash/AltSlash/UpSlash/Cyclone/GreatSlash/DashSlash），
        /// 攻击时游戏会临时激活——所以必须每帧压住，不能只关一次。
        /// DownSlash 保留原版渲染，由原生动画和激活状态控制。
        /// </summary>
        public void SuppressNailVisuals(GameObject slash)
        {
            foreach (var r in slash.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r == _renderer || IsNativePogoVisual(r.transform)) continue;
                if (!_hidden.Contains(r))
                {
                    _hidden.Add(r);
                    ModLog.Info("隐藏玩家骨钉视觉: " + r.gameObject.name);
                }
                r.enabled = false;
                r.forceRenderingOff = true; // 动画重新设置 enabled 也不能恢复显示
            }
        }

        bool IsNativePogoVisual(Transform part)
        {
            for (var t = part; t != null && t != _hero; t = t.parent)
                if (t.name == "DownSlash" && t.parent != null && t.parent.name == "Attacks" &&
                    t.parent.parent == _hero) return true;
            return false;
        }

        void HideNailSlashEffects(GameObject hero)
        {
            int n = 0;
            try
            {
                foreach (var t in hero.GetComponentsInChildren<Transform>(true))
                {
                    if (t == null || IsNativePogoVisual(t)) continue;
                    bool inAttacks = false;
                    for (var p = t.parent; p != null; p = p.parent)
                        if (p.gameObject.name == "Attacks") { inAttacks = true; break; }
                    if (!inAttacks && t.gameObject.name != "Attacks") continue;

                    foreach (var r in t.gameObject.GetComponents<Renderer>())
                    {
                        if (r == null || r == _renderer) continue;
                        if (!_hidden.Contains(r)) { _hidden.Add(r); n++; }
                        r.enabled = false;
                        r.forceRenderingOff = true;
                    }
                }
            }
            catch (Exception e) { ModLog.Warn("接管斩击特效失败: " + e.Message); }
            if (n > 0) ModLog.Info("已接管骨钉斩击特效 x" + n);
        }

        /// <summary>定期重新扫描：小骑士的渲染组件可能在挂载之后才被创建。</summary>
        void RescanHeroRenderers()
        {
            if (_hero == null) return;
            HideNailSlashEffects(_hero.gameObject);
            try
            {
                foreach (var r in _hero.GetComponents<Renderer>())
                {
                    if (r == null || r == _renderer) continue;
                    if (r.gameObject != _hero.gameObject) continue;
                    if (_hidden.Contains(r)) continue;
                    _hidden.Add(r);
                    ModLog.Info("补抓渲染器: " + r.GetType().Name);
                }
            }
            catch { }
        }

        public void SetScale(float s)
        {
            _scale = s;
        }

        // ---------------- 反射缓存 ----------------

        /// <summary>取字段（含私有）。HK 的 attack_time / attack_cooldown 等都是私有字段，
        /// 用 GetField 的默认重载（只找 public）会返回 null，写入也就永远无效。</summary>
        static FieldInfo Field(Type t, string name)
        {
            return t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)
                ?? t.GetField(name, BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
        }

        void CacheHeroReflection(GameObject hero)
        {
            Type t = hero.GetComponent("HeroController") != null
                ? hero.GetComponent("HeroController").GetType() : hero.GetType();
            _fiHeroState = Field(t, "hero_state");
            _fiCState = Field(t, "cState");
            _fiMoveInput = Field(t, "move_input");
            _fiVertInput = Field(t, "vertical_input");
            _fiVelocity = Field(t, "current_velocity");
            _fiAttackTime = Field(t, "attack_time");
            _fiHardLand = Field(t, "hardLandingTimer");
            _fiDashTimer = Field(t, "dash_timer");
            _fiAttackCooldown = Field(t, "attack_cooldown");

            try
            {
                _animator = hero.GetComponent("tk2dSpriteAnimator");
                if (_animator != null)
                {
                    var at = _animator.GetType();
                    _piCurrentClip = at.GetProperty("CurrentClip");
                    if (_piCurrentClip != null)
                    {
                        var ct = _piCurrentClip.PropertyType;
                        _fiClipName = ct.GetField("name");
                        if (_fiClipName == null && ct.Equals(typeof(string))) _fiClipName = null;
                    }
                }
            }
            catch { }
            _fiAttackDuration = Field(t, "attackDuration");
            _fiAltAttackTime = Field(t, "altAttackTime");
            ModLog.Info($"攻击字段: attack_time={_fiAttackTime != null} " +
                        $"cooldown={_fiAttackCooldown != null} " +
                        $"duration={_fiAttackDuration != null} " +
                        $"alt={_fiAltAttackTime != null}");

            if (_fiCState != null)
            {
                _cStateBools = new Dictionary<string, FieldInfo>();
                foreach (var f in _fiCState.FieldType.GetFields(BindingFlags.Public | BindingFlags.Instance))
                    if (f.FieldType == typeof(bool)) _cStateBools[f.Name] = f;
            }
            ModLog.Info("HeroController 状态字段就绪: cState bools=" +
                        (_cStateBools != null ? _cStateBools.Count.ToString() : "0") +
                        " hero_state=" + (_fiHeroState != null));
            if (_cStateBools != null)
            {
                var sb = new System.Text.StringBuilder();
                foreach (var kv in _cStateBools)
                    if (kv.Key.ToLower().Contains("fac") || kv.Key.ToLower().Contains("face"))
                        sb.Append(kv.Key + " ");
                ModLog.Info("朝向相关字段: " + (sb.Length > 0 ? sb.ToString() : "(无 facingRight)"));
                var all = new System.Text.StringBuilder();
                foreach (var kv in _cStateBools) all.Append(kv.Key + " ");
                ModLog.Info("cState 全部 bool: " + all);
            }
        }

        bool CS(string name)
        {
            if (_cStateBools == null || _fiCState == null) return false;
            FieldInfo f;
            if (!_cStateBools.TryGetValue(name, out f)) return false;
            var v = _fiCState.GetValue(Obj());
            return v != null && (bool)f.GetValue(v);
        }

        Component _heroComp;
        Component Obj()
        {
            if (_heroComp == null) _heroComp = _hero.GetComponent("HeroController");
            return _heroComp;
        }

        /// <summary>角色当前是否面朝右。</summary>
        /// <summary>方向输入：出招窗口内用被锁之前读到的原始值，所以仍能转身。</summary>
        float RawMove()
        {
            if (AttackWindowActive) return AttackPatch.RawMoveInput;
            return MoveInput();
        }

        bool FacingRight()
        {
            if (LedgeClimbing) return _ledgeFace;
            // 移动输入优先：这是玩家真正按下的方向，比 cState.facingRight 可靠。
            // 停下时没有输入，就沿用上一次的方向（记忆），不会突然翻面。
            float mv0 = RawMove();
            if (Mathf.Abs(mv0) > 0.05f)
            {
                _lastFacing = mv0 > 0f;
                _facingKnown = true;
                return _lastFacing;
            }
            if (_facingKnown) return _lastFacing;

            if (_fiCState != null && _cStateBools != null)
            {
                object cv = null;
                try { cv = _fiCState.GetValue(Obj()); } catch { }
                if (cv != null)
                {
                    foreach (var nm in new[] { "facingRight", "facing_right", "FacingRight" })
                    {
                        FieldInfo f;
                        if (_cStateBools.TryGetValue(nm, out f))
                        {
                            try { return (bool)f.GetValue(cv); } catch { }
                        }
                    }
                }
            }
            // 兜底 1：用移动输入方向（比 transform 缩放可靠，很多版本不改 transform）
            float mv = MoveInput();
            if (Mathf.Abs(mv) > 0.01f) { _lastFacing = mv > 0f; _facingKnown = true; }
            if (_facingKnown) return _lastFacing;
            // 兜底 2：看父级世界缩放
            return _hero != null && _hero.lossyScale.x >= 0f;
        }

        /// <summary>
        /// 朝向分两层处理：
        ///   skeleton.ScaleX  -> 只把 EL 动画统一成"朝右"（各动画原生朝向不一致）
        ///   transform.localScale -> 再按角色实际前进方向翻转
        /// 这样无论游戏是用 cState.facingRight 还是 transform 缩放表示朝向，都不会搞反。
        /// </summary>
        void ApplyFacing()
        {
            // 角色实际朝向（+1 右 / -1 左）
            float face = (PoundActive || _poundResumeLilyPose) ? _poundFace : (FacingRight() ? 1f : -1f);
            // 动画本身的原生朝向：朝左的动画要再翻一次，才能统一成"朝右"
            // 逐动画判定在 EL 这套资源上不可靠：待机的头部偏移只有 +1.5，
            // 实测噪声就能把符号带反。原作资源整体是朝左画的，统一按朝左处理最稳。
            float native = -1f;
            _faceSign = face * native;

            // 诊断：朝向变化时打一行，便于确认 cState.facingRight 是否可信
            if (face != _dbgFace || native != _dbgNative || _curAnim != _dbgAnim)
            {
                _dbgFace = face; _dbgNative = native; _dbgAnim = _curAnim;
                var vv = Velocity();
                ModLog.Info($"朝向: anim={_curAnim} 面向={face:0} 结果={_faceSign:0} " +
                            $"mv={MoveInput():0.##} vx={vv.x:0.##} heroScale={(_hero != null ? _hero.lossyScale.x : 0f):0.##}");
            }
            // 顶点镜像是在"本地空间"做的，所以必须先把父级的翻转抵消掉，
            // 否则 parent(-1) × 本地(+1) 会再镜像一次，表现就是"不管怎么走都朝左"。
            float parentSign = (_hero != null && _hero.lossyScale.x < 0f) ? -1f : 1f;
            if (Mathf.Abs(transform.localScale.x - parentSign) > 0.001f)
                transform.localScale = new Vector3(parentSign, 1f, 1f);
            // The summoned knight owns the direction captured by BeginAttack.
        }

        /// <summary>是否处于"坐在椅子上"的状态。</summary>
        public bool AtRest => IsSitting();
        public float SpiritFacing => FacingRight()?1f:-1f;
        // Match a source spirit's proportions to the actual configured Lily size.
        internal float SpiritSkeletonUnit => UnitsPerSkeleton * _scale;
        internal Vector3 SpiritSkeletonOrigin => transform.position + new Vector3(0f,-_footDelta*SpiritSkeletonUnit,0f);
        public bool SpiritAir => !CS("onGround") && !CS("swimming");
        public bool SpiritUnavailable => HealingActive || LedgeClimbing || CS("dead") || CS("recoiling") || CS("dashing") || CS("shadowDashing") || CS("backDashing");
        // Crow survives ordinary hurt/heal/climb/dash; transitions pause/rebind it.
        public bool SpiritSummonDead => CS("dead");
        public bool SpiritSummonSwimming => CS("swimming");
        public bool SpiritSummonShouldEnd => CS("dead") || CS("swimming");
        public bool SpiritSummonSuspended => CS("transitioning") || CS("hazardDeath") || CS("hazardRespawning");
        public float SpiritSpeedSquared => Velocity().sqrMagnitude;
        // A released projectile owns its lifetime. Cancelling its caster's
        // animation (dash/recoil/heal/ledge) must not erase an in-flight spell.
        public bool ProjectileOwnerUnavailable => !isActiveAndEnabled || CS("dead");

        bool IsSitting()
        {
            return !string.IsNullOrEmpty(_curClip) && _curClip.Contains("Sit");
        }

        /// <summary>读取游戏当前正在播放的 2D 动画名（坐椅子/起身等状态都靠它判断）。</summary>
        void UpdateCurrentClip()
        {
            try
            {
                if (_animator == null || _piCurrentClip == null) return;
                object clip = _piCurrentClip.GetValue(_animator, null);
                if (clip == null) { _curClip = ""; return; }
                if (_fiClipName != null)
                {
                    object n = _fiClipName.GetValue(clip);
                    _curClip = n != null ? n.ToString() : "";
                }
                else _curClip = clip.ToString();
            }
            catch { _curClip = ""; }
        }

        string HeroState()
        {
            try { return Convert.ToString(_fiHeroState.GetValue(Obj())) ?? ""; }
            catch { return ""; }
        }

        float Num(FieldInfo f)
        {
            if (f == null) return 0f;
            try { var v = f.GetValue(Obj()); return v is float ? (float)v : Convert.ToSingle(v); }
            catch { return 0f; }
        }

        Vector2 Velocity()
        {
            try
            {
                var v = _fiVelocity != null ? _fiVelocity.GetValue(Obj()) : null;
                if (v is Vector2) return (Vector2)v;
            }
            catch { }
            return Vector2.zero;
        }

        float MoveInput()
        {
            try { return Convert.ToSingle(_fiMoveInput.GetValue(Obj())); }
            catch { return 0f; }
        }

        // ---------------- 朝向 ----------------

        /// <summary>
        /// 测量"脚底相对 root 骨的高度"。root 骨并不在脚底（它在角色下方约 400 单位），
        /// 直接拿 root 当锚点会把莉莉顶到小骑士头上。这里用 setup pose 的包围盒底边，
        /// 作为固定基准，动画过程中不再变化，避免走动时上下抖。
        /// </summary>
        void MeasureFootOffset()
        {
            _probe.SetToSetupPose();
            _probe.UpdateWorldTransform();

            float minY = float.MaxValue;
            float[] tmp = new float[2048];
            var slots = _probe.Slots.Items;
            for (int i = 0; i < _probe.Slots.Count; i++)
            {
                var slot = slots[i];
                var att = slot.Attachment;
                if (att == null) continue;
                var region = att as Spine.RegionAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, tmp, 0);
                    for (int k = 0; k < 4; k++) if (tmp[k * 2 + 1] < minY) minY = tmp[k * 2 + 1];
                }
                else
                {
                    var mesh = att as Spine.MeshAttachment;
                    if (mesh == null) continue;
                    int n = mesh.WorldVerticesLength / 2;
                    if (tmp.Length < n * 2) tmp = new float[n * 2];
                    mesh.ComputeWorldVertices(slot, tmp);
                    for (int k = 0; k < n; k++) if (tmp[k * 2 + 1] < minY) minY = tmp[k * 2 + 1];
                }
            }
            // 取不到顶点说明皮肤没挂上，绝不能用 MaxValue 参与运算（会把角色推到无穷远）
            if (minY > 1e30f)
            {
                ModLog.Warn("脚底基准测量失败（无附件），回退为 0");
                _footDelta = 0f;
                return;
            }
            float rootY = _probe.Bones.Items[0].WorldY;
            _footDelta = minY - rootY;
            ModLog.Info($"脚底基准: minY={minY:0.#}  rootY={rootY:0.#}  delta={_footDelta:0.#}");
        }

        /// <summary>该 EL 动画是否原生朝左（idle/walk 朝右，run/landing 朝左）。</summary>
        bool NativeFacingLeft(string animName)
        {
            bool flip;
            if (_flipCache.TryGetValue(animName, out flip)) return flip;

            flip = false;
            try
            {
                var a = _data.FindAnimation(animName);
                if (a != null)
                {
                    // 待机(idle)的平均头部偏移只有 +1.5，取"最大偏离"会被噪声带成负数，
                    // 所以改成取平均值再判符号。
                    float best = 0f;
                    var head = System.Array.Find(_probe.Bones.Items, b => b.Data.Name.ToLower().Contains("head"));
                    int cnt = 0;
                    for (int si = 0; si < 8; si++)
                    {
                        float t = a.Duration * si / 8f;
                        _probe.SetToSetupPose();
                        a.Apply(_probe, 0, t, false, null, 1f, Spine.MixBlend.Setup, Spine.MixDirection.In);
                        _probe.UpdateWorldTransform();
                        var root = _probe.Bones.Items[0];
                        best += head != null ? head.WorldX - root.WorldX : 0f;
                        cnt++;
                    }
                    if (cnt > 0) best /= cnt;
                    if (head == null || Mathf.Abs(best) < 1.0f)
                        best = BoundsCenterX(_probe) - _probe.Bones.Items[0].WorldX;
                    flip = best < 0f;
                }
            }
            catch { }
            _flipCache[animName] = flip;
            return flip;
        }

        /// <summary>整具骨架包围盒中心的 X（骨架空间）。</summary>
        public static float BoundsCenterX(Spine.Skeleton sk)
        {
            float min = float.MaxValue, max = float.MinValue;
            float[] tmp = new float[2048];
            var items = sk.Slots.Items;
            for (int i = 0; i < sk.Slots.Count; i++)
            {
                var slot = items[i];
                if (slot.Attachment == null) continue;
                var region = slot.Attachment as Spine.RegionAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, tmp, 0);
                    for (int k = 0; k < 4; k++)
                    {
                        if (tmp[k * 2] < min) min = tmp[k * 2];
                        if (tmp[k * 2] > max) max = tmp[k * 2];
                    }
                }
                else
                {
                    var mesh = slot.Attachment as Spine.MeshAttachment;
                    if (mesh == null) continue;
                    int n = mesh.WorldVerticesLength / 2;
                    if (tmp.Length < n * 2) tmp = new float[n * 2];
                    mesh.ComputeWorldVertices(slot, tmp);
                    for (int k = 0; k < n; k++)
                    {
                        if (tmp[k * 2] < min) min = tmp[k * 2];
                        if (tmp[k * 2] > max) max = tmp[k * 2];
                    }
                }
            }
            if (min > max) return 0f;
            return (min + max) * 0.5f;
        }

        // ---------------- 行为状态机 ----------------

        int _tick;
        bool _facingKnown;
        bool _lastFacing = true;
        KnightActor _knight;
        FxActor _fx;              // EL 攻击特效 v2（Unity 粒子系统，六发射器复刻 ps_s5000_*）
        Vector3 _slashPos;         // 本次斩击特效的落点（出招时算定，命中特效复用同一点）
        string _slashDir = "normal";  // 本次斩击方向：normal / upward / downward

        void LateUpdate()
        {
            KeepHeroHidden();
            if ((_tick++ % 30) == 0) RescanHeroRenderers();
            if (_skeleton == null || _state == null || Obj() == null) return;
            if(LilyDeathPresentation.Tick(this))return;

            UpdateCurrentClip();
            TickKnightCombat();
            InstallMovement();
            UpdateLedge();
            UpdateWallClimb();
            UpdateMovement();
            UpdateHealing();
            if (!TrySelectPoundPose()) UpdateTargetAnimation();else InterruptPresentation();
            TickHostActions();
            ApplyFacing();
            _state.Update(Time.deltaTime);
            SyncPresentationPose();
            if (LedgeClimbing)
            {
                var ledgeTrack = _state.GetCurrent(0);
                if (ledgeTrack != null)
                    ledgeTrack.TrackTime = LedgeMotion.ClimbAnimationTime(_ledgeProfile,
                        _ledgeAge, ledgeTrack.Animation.Duration);
            }
            SyncHealAnimation();
            SyncPoundPose();
            if(SpiritMenu.Instance!=null) { SpiritMenu.Instance.SyncSilvaPose(this); SpiritMenu.Instance.SyncGerrodPose(this); }
            SampleKnightPose();
            RestoreLedgeIKTarget();
            RestoreHostActionBasePose();
            RestoreDoorExitBasePose();
            _state.Apply(_skeleton);
            ApplyDoorExitPose();
            ApplyHostActionPose();
            _skeleton.UpdateWorldTransform();
            ApplyLedgeHandIK();
            RebuildMesh();
            DrawPoundSpirit();
            DrawPoundEffects();
            UpdateLilyAura();
            DrawHostActionEffects();
        }

        // 平A 的时间参数（HK 攻击窗口约 0.35~0.45 秒）
        const float AttackWindow = 0.70f;      // 备用默认值
        const float NativeAttackDuration = 0.35f;  // 空洞骑士原生出刀时长（ATTACK_DURATION）
        const float ComboResetTime = 1.2f;
        float _airHoverUntil;
        string _spiritSummonAnim;
        float _spiritSummonUntil, _spiritSummonSpeed;

        // 独立召唤轨道，不进入黑骑士出刀/延迟伤害流程。
        public void BeginSpiritSummon(int stage, bool air, float duration)
        {
            _spiritSummonAnim = (air ? "ATTACKS/summon_air_DEFAULT_" : "ATTACKS/summon_DEFAULT_") + (char)('A' + stage % 3);
            _spiritSummonUntil = Time.time + duration;
            _spiritSummonSpeed = SpeedOf(_spiritSummonAnim, duration);
            _curAnim = null; // 同段重新施放也只在起手重启一次。
        }
        public void CancelSpiritSummon() { _spiritSummonUntil = 0f; }

        void OnKnightDisappeared() { BreakKnightComboFrom(true,false); }

        /// <summary>黑骑士完全消失 / 斩首者成功施放时，连段立即归零。
        /// 只重置连段索引：不写 attack_cooldown、不加后摇、不动移动锁、
        /// 不取消当前这一刀的伤害窗口与待补发strike。</summary>
        public void BreakKnightComboFrom(bool knightDisappeared,bool executionerCast)
        {
            if(!KnightComboWindow.ShouldBreak(knightDisappeared,executionerCast))return;
            _comboIdx = KnightComboWindow.Broken;
            _airComboIdx = KnightComboWindow.Broken;
            _wasAirCombo = false;
            _knightCombat.BreakChain();
        }
        void OnDisable()
        {
            if(deathPose)LilyDeathPresentation.End();
            hurtTintAt=-100;
            InterruptPresentation();presentationWasRecoiling=false;_damageTimer=0;_wasAirborne=false;
            ResetHostActions();
            ResetPound();
            RestoreHealing();
            SpiritSorting.Restore();
            ReleaseLilyAura();
            StopLedge("禁用或切场景");
            StopWallGrab("禁用或切场景");
            ResetWallVisual();
            RestoreMovementVisuals();
            CancelKnightStrike();
            _knightCombat.ResetAll();
            _knightControlled = false;
            if (_knight != null)
            {
                _knight.StrikeFrame -= OnKnightStrikeFrame;
                _knight.StrikeExpired -= CancelKnightStrike;
                _knight.Disappeared -= OnKnightDisappeared;
                _knight.Hide();
            }
            AttackPatch.ReleaseHover();
        }
        void OnDestroy()
        {
            DisposeHostActionEffects();
            // The knight lives outside Lily's hierarchy to keep world-space poses.
            // Its persistence must end with the Lily instance that created it.
            if (_knight != null) Destroy(_knight.gameObject);
            if (_instance == this) _instance = null;
        }

        string _attackAnim;
        float _attackTimer, _knightTimer, _attackSpeed = 1f, _lastAttackAt = -10f;
        int _comboIdx = KnightComboWindow.Broken;
        bool _wasAttacking;
        int _logCount;
        float _attackTotal = 0.85f;
        float _comboLock;          // 第五段打完后的收招冷却（秒）
        float _lungeRemain;        // 出招位移剩余距离（EL 里骑士挥砍会带着莉莉前冲）
        float _attackFacing = 1f;  // One snapshot for body, placement, lunge and slash.
        bool _wasLocked;           // 上一帧是否处于锁定状态（用于补发预输入）
        float _pendingHit;         // 剑落下前的等待（到点才补发游戏出刀）
        bool _pendingKnightSlash; // Pending knight visual for ANY combo segment.
        int _pendingSlashIndex;
        bool _pendingSlashAir;
        bool _knightStrikePending;
        int _lastBodyEmberStrike = -1;
        KnightActor _bodyEmberKnight;
        // Independent of hit confirmation: a swing into empty air still sheds embers.
        void EmitKnightAttackBodyEmbers()
        {
            if (!LilyPlugin.AttackFx || _attackIsPogo || _knight == null || !_knight.Ready) return;
            int strike = _knight.StrikeGeneration;
            if (_bodyEmberKnight == _knight && _lastBodyEmberStrike == strike) return;
            _bodyEmberKnight = _knight; _lastBodyEmberStrike = strike;
            AttackBodyEmbers.Emit(_renderer, false, unchecked(strike * 733 + 19));
            AttackBodyEmbers.Emit(_knight.GetComponent<MeshRenderer>(), true, unchecked(strike * 733 + 347));
        }
        void OnKnightStrikeFrame()
        {
            if (!_knightStrikePending) return;
            // Recheck here: Knight/Lily LateUpdate ordering must not permit a hit
            // after recoil, dash, death or rest became active this frame.
            if (!isActiveAndEnabled || SpiritUnavailable || CS("wallSliding") || IsSitting())
            {
                CancelKnightStrike();
                return;
            }
            _knightStrikePending = false;
            _pendingHit = 0f;
            EmitKnightAttackBodyEmbers();
            bool issued = AttackPatch.FlushKnight(_knight);
            if ((issued || AttackPatch.PatchedCount == 0) && _pendingKnightSlash && _fx != null)
                _fx.SpawnSlash(_pendingSlashIndex, _pendingSlashAir, _slashPos, _pendingSlashFacing, _slashDir, false);
            _pendingKnightSlash = false;
        }
        void CancelKnightStrike()
        {
            if (_bodyEmberKnight != null)
            {
                AttackBodyEmbers.Cancel(_renderer);
                AttackBodyEmbers.Cancel(_bodyEmberKnight.GetComponent<MeshRenderer>());
                _bodyEmberKnight = null;
            }
            _pendingHit = 0f;
            _pendingKnightSlash = false;
            _knightStrikePending = false;
            _lungeRemain = 0f;
            AttackPatch.CancelPending();
            if (_knight != null) _knight.CancelStrike();
        }
        float _pendingSlashFacing;
        float _swingDur;           // 骑士挥砍本身的时长
        int _atkDbgFrames;
        float _lastAttackAtPrev;
        float swingDurLog;
        // ---- EL 空战经济 ----
        int _airAttacksLeft = 5;   // 本次升空剩余的空中攻击次数（首帧落地后按配置回满）
        int _airComboIdx = -1;     // 空中连击段位 0..2（与地面五段相互独立）
        bool _wasAirCombo;         // 上一刀是不是空中攻击（决定连击往哪条链上接）
        bool _attackIsPogo;        // 当前这一刀是不是空中下劈
        int _airBlockLog;          // "次数用完"的日志计数（限流）
        // 朝向统一在顶点层面处理：sign = +1 朝右 / -1 朝左。
        // 之前用 skeleton.ScaleX + transform.localScale 两层翻转，两者会互相抵消，
        // 于是一停下来就"回头"。现在只保留一个开关。
        float _faceSign = 1f;
        float _dbgFace, _dbgNative;
        string _dbgAnim;
        string _curNativeFacing;      // 当前动画的原生朝向（true=朝左）

        void UpdateTargetAnimation()
        {
            doorExitSelected=false;
            poseSampleActive=poseRestart=false;seatWeight=0;
            if (LedgeClimbing)
            {
                InterruptPresentation();
                Play(_ledgeProfile.Animation, false);
                _state.TimeScale = 1f;
                return;
            }
            float velY = Velocity().y;
            float mv = MoveInput();
            bool ground = CS("onGround");
            bool airborne = !ground;
            // EL 水面游泳：swimming 时 onGround=false，所以 airborne 也是 true。
            // 游泳判定必须抢在 airborne 分支之前，否则水里一直播跳跃/下落动画
            // （旧的 swim/dive_idle 分支排在其后，属于永远走不到的死代码）。
            bool swimming = CS("swimming");
            float swimVert = swimming ? VertInput() : 0f;
            bool swimTurn = UpdateSwimTurn(swimming, mv);

            bool dead = CS("dead") || HeroState().ToLower().Contains("dead");
            bool dashing = CS("dashing") || CS("shadowDashing") || CS("backDashing");
            bool wallSlide = CS("wallSliding");
            bool attacking = CS("attacking") || CS("altAttacking");
            bool recoiling = CS("recoiling");

            if (dead || recoiling || dashing || ground || wallSlide) _airHoverUntil = 0f;
            if (dead || recoiling || dashing || wallSlide || IsSitting()) CancelSpiritSummon();

            // 落地窗口
            bool landed=_wasAirborne&&ground&&!swimming;
            if (landed) _landTimer = 0.45f;
            _wasAirborne = airborne&&!swimming;
            if (_landTimer > 0) _landTimer -= Time.deltaTime;
            if (_damageTimer > 0) _damageTimer -= Time.deltaTime;
            UpdateDamageRecovery(recoiling,airborne,dead||dashing||wallSlide||HealingActive||IsSitting()||Mathf.Abs(mv)>.05f||Time.time<_spiritSummonUntil||(_attackTimer>0&&!_attackIsPogo));
            if (_knightControlled && _knightCombat.CurrentAttack != null)
                _attackTimer = Mathf.Max(0f,Mathf.Max(_knightCombat.MoveLockUntil,_knightCombat.AllInputLockUntil)-Time.time);
            else if (_attackTimer > 0) _attackTimer -= Time.deltaTime;
            if (_attackTimer <= 0f) _lungeRemain = 0f;

            // EL 空战经济：落地或爬墙时回满空中攻击次数，同时重置空中连击段位
            // （原版规则：次数在着地/贴墙时恢复，空中连击从头开始）
            if (ground || wallSlide)
            {
                if (_airAttacksLeft != LilyPlugin.AirAttackCount) _airComboIdx = -1;
                _airAttacksLeft = LilyPlugin.AirAttackCount;
            }
            if (dead || recoiling || dashing || wallSlide || IsSitting())
            {
                CancelKnightStrike();
            }
            if (_pendingHit > 0f && !_knightStrikePending)
            {
                _pendingHit -= Time.deltaTime;
                if (_pendingHit <= 0f)
                {
                    bool released = AttackPatch.Flush();   // 剑落下了 —— 现在才出伤害
                    if (_attackIsPogo)
                    {
                        if (released) _hostPogo.NotifyStrike(Time.timeAsDouble);
                        else _hostPogo.Reset();
                    }
                    if (_pendingKnightSlash)
                    {
                        EmitKnightAttackBodyEmbers();
                        _pendingKnightSlash = false; // 先消费，确保同一次伤害窗口只发一次
                        if (_fx != null) _fx.SpawnSlash(_pendingSlashIndex, _pendingSlashAir, _slashPos, _pendingSlashFacing, _slashDir, false);
                    }
                    // 伤害窗口开启不代表命中：不在莉莉附近无条件生成命中火花。
                    // 真正的命中反馈仍由游戏碰撞逻辑处理。
                }
            }
            // 出招位移：沿面向方向把角色往前推（属于攻击位移，不是玩家自己走）
            if (!_knightControlled && _lungeRemain > 0f && _hero != null)
            {
                // 缓出：一开始被挥砍带得最快，随后逐渐停下 —— 像被动作"甩"出去，
                // 而不是匀速平移。这样才有前摇后摇带着走的感觉。
                float k = Mathf.Min(1f, 4f * Time.deltaTime /
                                    Mathf.Max(0.01f, LilyPlugin.AttackLungeTime));
                float step = _lungeRemain * k;
                _hero.position += new Vector3(step * _attackFacing, 0f, 0f);
                _lungeRemain -= step;
            }
            if (_knightTimer > 0) _knightTimer -= Time.deltaTime;

            // ---- 平A 只在"按下的那一帧"触发一次 ----
            // 关键：绝不能每帧调用 Strike / 换动画。之前 Play() 里做了 _attackCycle++，
            // 而这里又用 _attackCycle 选动画，导致每帧轮换 A/B/C，SetAnimation 反复重启，
            // 动画永远停在第 0 帧。表现就是"莉莉和黑骑士在原地发抖，攻击动作播不出来"。
            // 三重条件：上升沿 + 上一次挥击已结束 + 没有处于死亡/冲刺/受击。
            // _attackTimer<=0 是关键保险：即使 attacking 字段抖动，也不会中途重启动画。
            // 完全跟随游戏自己的出刀节奏：只要 cState.attacking 上升沿就出一刀，
            // 不再做任何窗口/排队/锁定，把空洞骑士的平A还给原版。
            // 打断规则（对齐 EL）：走动、受击、冲刺都会中断当前出招并让连击回到第一段。
            // 走动只能打断后摇（最后 25%），前半段是出刀判定，按方向不会取消挥砍。
            bool interrupt = false;
            if (_attackTimer > 0f)
            {
                // 走动不再打断出招：后摇期间移动已被 Harmony 锁死，
                // 所以按住方向连续点攻击能完整打出五段连击。
                if (recoiling || dashing || dead) interrupt = true;
            }
            if (interrupt)
            {
                _attackTimer = 0f;
                _comboIdx = -1;                       // 连击断掉，下次从第一段开始
                if (_knight != null && _knight.Ready) _knight.Hide();
            }

            if (_comboLock > 0f)
            {
                _comboLock -= Time.deltaTime;
                // 关键：抬高游戏自己的 attack_cooldown，让 HeroController 拒绝出刀。
                // 这样 cState.attacking 根本不会置位，骨钉判定不会触发，骑士也就不会现身
                // —— 禁的是"空洞骑士的出刀"，不是去屏蔽黑骑士的动画。
                if (attacking && !_wasAttacking && _logCount < 12)
                    ModLog.Info($"收招中：游戏仍尝试出刀 = 拦截失败（剩 {_comboLock:0.##}s）");
            }
            // 出招由 AttackPatch 在"按下攻击"那一刻触发（OnAttackPressed）。
            // 这里不能用 cState.attacking 的上升沿 —— 补发出刀时会再触发一次。
            // 兜底：Harmony 没装上时，退回跟随游戏本体出刀，保证还能打。
            if (AttackPatch.PatchedCount == 0)
            {
                // 兜底路径拿不到 AttackDirection 参数，但 cState 里有方向标志：
                // downAttacking = 空中下劈（pogo），upAttacking = 上劈。
                string fdir = CS("downAttacking") ? "downward"
                             : CS("upAttacking") ? "upward" : "";
                if (attacking && !_wasAttacking && !dead && !dashing && !recoiling &&
                    CanStartAttack(fdir))
                    BeginAttack(airborne, airborne && fdir == "downward", fdir);
            }
            _wasAttacking = attacking;

            string want="locomotion/idle";
            bool loop=true,restSelected=false;
            float speed = 1f;

            if (dead)
            {
                _attackTimer = 0f;
                want = "REACTION/death"; loop = false;
            }
            else if (recoiling)
            {
                want = airborne ? "REACTION/damage_air_start" : "REACTION/damage_start";
                loop = false;
            }
            else if (SelectDoorExitPose(ref want,ref loop,ref speed))
            {
                // Door emergence is sampled from the native animation clock.
            }
            else if (_damageTimer > 0)
            {
                want = damageRecoveryClip;
                loop = false;
            }
            else if (dashing)
            {
                _attackTimer = 0f;
                if (swimming)
                {
                    // EL CA_DiveDodge 的五方向水中冲刺，不用陆地冲刺的刀光/星芒动作
                    var sc = LilySwimSelector.Select(new LilySwimSelector.Input {
                        Swimming = true, Dashing = true, Move = mv, Vert = swimVert
                    });
                    want = sc.Animation; loop = sc.Loop;
                    // Keep HK dash duration; only retime the EL visual clip.
                    speed = dodgeDuration > 0.05f ? SpeedOf(want, dodgeDuration) : 1f;
                }
                else
                {
                    want = dodgeAnimation ?? "locomotion/dodge_air"; loop = false;
                    // Keep HK movement duration; only retime the EL visual clip.
                    speed = _data.FindAnimation(want).Duration / dodgeDuration;
                }
            }
            else if (wallSlide || WallGrabbing)
            {
                // EL：抓墙起手 wall_grab_start(0.5s) 之后接 wall_grab_loop 循环悬挂
                bool starting = WallGrabbing && _wallGrabAge < WallGrabStartTime;
                want = starting ? "ACTION/wall_grab_start" : "ACTION/wall_grab_loop";
                loop = !starting;
            }
            else if (RestPoseRequested)
            {
                restSelected=SelectRestPose(ref want,ref loop,ref speed);
            }
            else if (HealingActive)
            {
                want = healAnimation; loop = false; speed = 1f;
            }
            else if (SpiritMenu.Instance!=null && (SpiritMenu.Instance.SilvaPoseActive(this) || SpiritMenu.Instance.GerrodPoseActive(this)))
            {
                // The active source clip is sampled after State.Update, before rebuilding the mesh.
                InterruptPresentation();
                return;
            }
            else if (Time.time < _spiritSummonUntil)
            {
                want = _spiritSummonAnim; loop = false; speed = _spiritSummonSpeed;
            }
            else if (_attackTimer > 0 && !_attackIsPogo)
            {
                // 攻击窗口内锁定同一段动画，不重播、不换动作
                want = _attackAnim; loop = false; speed = _attackSpeed;
            }
            else if (swimming)
            {
                // EL 原版水面游泳全套动作：漂浮待机 / 前游 / 上游 / 下游 / 转身 / 水中祈祷。
                // 动画名与方向映射见 LilySwimSelector，不改游戏自身的游泳物理。
                var sc = LilySwimSelector.Select(new LilySwimSelector.Input {
                    Swimming = true, Dashing = false, Focusing = CS("focusing"),
                    TurnActive = swimTurn, Move = mv, Vert = swimVert
                });
                want = sc.Animation; loop = sc.Loop; speed = 1f;
            }
            else if (airborne)
            {
                if (Time.time < doubleJumpUntil) { want = "locomotion/jump_up_air"; loop = false; }
                else if (velY > 1.5f) { want = "locomotion/jump_up"; loop = false; speed = 1f; }
                else if (velY > -1.5f) { want = "locomotion/jump_apex"; loop = true; }
                else { want = "locomotion/jump_down"; loop = true; }
            }
            else if (CS("focusing"))
            {
                want = "ACTION/crouch_pray_loop"; loop = true;
            }
            else if (mv == 0f && CS("lookingUp"))
            {
                want = "ACTION/lookup_loop"; loop = true;
            }
            else if (mv == 0f && CS("lookingDown"))
            {
                want = "ACTION/look_down_loop"; loop = true;
            }
            else if (mv != 0f)
            {
                // 小骑士的"走路"速度实际是快步，用 EL 的 run 贴合节奏
                want = "locomotion/run"; loop = true;
            }
            else
            {
                want = "locomotion/idle"; loop = true;
            }

            // 攻击窗口内骑士始终贴着莉莉前方（前冲/位移时不会掉队）
            if (_knight != null && _knight.Ready && _attackTimer > 0f && !_attackIsPogo)
            {
                Vector3 kp = transform.position;
                _knight.PlaceAt(new Vector3(kp.x + KnightFrontX * _attackFacing, kp.y, 0f));
            }

            // 黑骑士只在挥击期间可见
            if (_knight != null && _knight.Ready && !attacking && _knightTimer <= 0f) _knight.Retire();

            bool ordinaryGround=!doorExitSelected&&!restSelected&&ground&&(want=="locomotion/idle"||want=="locomotion/run"||want=="ACTION/lookup_loop"||want=="ACTION/look_down_loop");
            if(ordinaryGround)SelectGroundPose(landed,ref want,ref loop,ref speed);
            else {groundMotion?.Reset();groundRevision=-1;}
            if(!restSelected){restMotion?.Reset();restRevision=-1;restExitRequested=false;}
            if(poseRestart)_curAnim=null;
            Play(want, loop);
            // Source-authored transitions carry their own in-between poses.
            if(poseSampleActive&&poseRestart){var entry=_state.GetCurrent(0);if(entry!=null)entry.MixDuration=poseMix;}
            // The door composition has already settled into idle. Mixing from
            // its underlying walk track would briefly bring that step back.
            if(doorPoseApplied&&!doorExitSelected){var entry=_state.GetCurrent(0);if(entry!=null)entry.MixDuration=0;}
            // 每帧显式设定，避免攻击/起跳的加速残留到待机（否则待机会抽动）
            _state.TimeScale = speed;

            // 普通出招期间锁移动。下劈保留原生横向控制。
            // 只压 move_input，不动游戏自己的计时。
            if (AttackMoveLocked && _fiMoveInput != null)
            {
                try { _fiMoveInput.SetValue(Obj(), 0f); } catch { }
            }
        }

        /// <summary>把某个 float 计时字段抬到至少 value（只升不降，避免和游戏逻辑打架）。</summary>
        void Press(FieldInfo f, float value)
        {
            if (f == null) return;
            try
            {
                float cur = Num(f);
                if (cur < value) f.SetValue(Obj(), value);
            }
            catch { }
        }

        /// <summary>开始一次平A：莉莉播召唤，黑骑士挥大剑。整段动画只在这里启动一次。</summary>
        void BeginAttack(bool air, bool pogo, string attackDir)
        {
            _attackFacing = FacingRight() ? 1f : -1f;
            _attackIsPogo = air && pogo;
            _slashDir = string.IsNullOrEmpty(attackDir) ? "normal" : attackDir;
            // EL 的两条连击链相互独立（原版数据：地上 ca_s5000_lv3_attack_inplace_01~05 五段，
            // 空中 ca_s5000_airattack01/02/03 三段）：
            //   空中链 0..2，且受"每次升空 N 次"的总数限制
            //   地面链 0..4，第五段收招禁刀
            // 连段索引：黑骑士完全消失或斩首者成功施放会把两条链都置为
            // Broken，此时无论窗口是否还在，下一刀都从第一段重新开始。
            bool inWindow = Time.time - _lastAttackAt < ComboResetTime;
            int idx;
            if (air)
            {
                _airComboIdx = KnightComboWindow.Next(_airComboIdx,KnightActor.ComboAir.Length,
                    inWindow && _wasAirCombo);
                idx = _airComboIdx;
                _wasAirCombo = true;
                // 空中攻击扣一次次数；pogo 豁免（空洞骑士的通行手段，下一批统一处理）
                if (!pogo && LilyPlugin.AirAttackCount > 0 && _airAttacksLeft > 0) _airAttacksLeft--;
            }
            else
            {
                idx = KnightComboWindow.Next(_comboIdx,5,inWindow && !_wasAirCombo);
                _comboIdx = idx;
                _wasAirCombo = false;
            }
            _lastAttackAt = Time.time;
            // 斩击特效落点：EL lv3 逐段判定偏移（AbilityTimeline Offset.Translation，UE÷200）
            _slashPos = SlashPos(idx, air, _slashDir);
            // 五段连击的收尾：第五段挥砍结束后禁止出刀 3 秒
            if (idx == 4)
            {
                _comboLock = _attackTimer + LilyPlugin.ComboEndLock;
                HudComboRecoveryStarted = Time.time;
                HudComboRecoveryDuration = _comboLock;
                ModLog.Info($"第五段收招: 进入 {_comboLock:0.##}s 禁刀");
            }
            // 对齐空洞骑士原生出刀时长（ATTACK_DURATION = 0.35s）。
            // 骑士的挥砍和莉莉的召唤都被压缩到这个长度，动作和判定同步。
            // 每一刀的时长都不同（EL 的连击节奏），取表里对应的那一项
            var durs = LilyPlugin.AttackDurations;
            float d = (durs != null && idx < durs.Length) ? durs[idx]
                     : (durs != null && durs.Length > 0 ? durs[durs.Length - 1] : LilyPlugin.AttackDuration);
            _swingDur = d;
            // 每一刀的落剑时刻都不同（实测值），窗口 = 落剑延迟 + 挥砍
            var hds = LilyPlugin.HitDelays;
            float hd = (hds != null && idx < hds.Length) ? hds[idx]
                      : (hds != null && hds.Length > 0 ? hds[hds.Length - 1] : LilyPlugin.HitDelay);
            _attackTimer = Mathf.Clamp(hd + d, 0.1f, 2.5f);
            _attackTotal = _attackTimer;
            if (_attackIsPogo)
            {
                BeginHostPogo(hd, Mathf.Max(.01f, _attackTimer - hd));
                if (AttackPatch.PatchedCount == 0) _hostPogo.NotifyStrike(Time.timeAsDouble);
            }
            else _hostPogo.Reset();
            // 悬停不复用移动锁尾窗：收招后仅留一帧级衔接时间。
            // 下一刀起手自行续期，不改变出伤害、攻击锁或第五刀延迟。
            _airHoverUntil = air && !pogo ? Time.time + _attackTimer +
                (_airAttacksLeft > 0 ? .025f : 0f) : 0f;
            CancelSpiritSummon();
            // The unpatched fallback has already issued the native downward attack.
            // Scheduling an empty Flush would otherwise cancel its confirmed pose.
            _pendingHit = _attackIsPogo && AttackPatch.PatchedCount == 0 ? 0f : hd;
            // 出招者：普通攻击（地面五段 / 空中三段 / 上劈）全部由黑骑士执行；
            // 只有 pogo（空中下劈）保留莉莉本人出手 —— 那是空洞骑士的通行机制。
            bool useKnight = LilyPlugin.UseKnight && _knight != null && _knight.Ready && !_attackIsPogo;
            if (useKnight)
            {
                Vector3 p = transform.position;
                // 站到莉莉前方：攻击判定、刀光、身体在同一条线上
                _knight.PlaceAt(new Vector3(p.x + KnightFrontX * _attackFacing, p.y, 0f));
            }
            else if (_knight != null && _knight.Ready && _attackIsPogo)
            {
                // 下劈由莉莉本人打：让骑士退场
                _knight.Hide();
            }
            // EL 原作有 attack_fowerd_*（前冲）与 attack_inplace_*（原地）两套：
            // 只有"按住方向键"出招才会前冲，不按方向就是原地挥砍。
            // 注意：前冲只属于地面五段链；空中链是 bResetVelocity 的原地悬停，
            // 空中带着人平移会破坏"滞留"手感，也和 EL 原版不符。
            bool holdingDir = Mathf.Abs(RawMove()) > 0.01f;
            _lungeRemain = (!air && holdingDir) ? LilyPlugin.AttackLungeDistance : 0f;
            _knightTimer = _attackTimer + 0.15f;

            if (useKnight)
            {
                // 莉莉的动作全部保留：她照旧播召唤动作（原作就是"莉莉召唤 → 骑士挥剑"）。
                // 召唤动作只有三段，按 0/1/2 循环；骑士那边走五段。
                int li = idx % 3;
                _attackAnim = (air
                    ? new[] { "ATTACKS/summon_air_DEFAULT_A", "ATTACKS/summon_air_DEFAULT_B", "ATTACKS/summon_air_DEFAULT_C" }
                    : new[] { "ATTACKS/summon_DEFAULT_A", "ATTACKS/summon_DEFAULT_B", "ATTACKS/summon_DEFAULT_C" })[li];
                // 骑士动画按**原速**播放（目标时长 = 自身时长，TimeScale = 1）。
                // 要变慢的是空洞骑士的出刀节奏，不是把骑士的动画抻长。
                string kn = (air ? KnightActor.ComboAir : KnightActor.Combo)[idx];
                // 挥砍压到和空洞骑士出刀一样长（0.35s），两者严格对齐
                _knight.StrikeFrame -= OnKnightStrikeFrame;
                _knight.StrikeFrame += OnKnightStrikeFrame;
                _knight.StrikeExpired -= CancelKnightStrike;
                _knight.StrikeExpired += CancelKnightStrike;
                _knight.Strike(kn, d, _attackFacing, !air && !holdingDir);
                _knightStrikePending = FxBladeData.StrikeTime(kn) >= 0f;
            }
            else
            {
                // pogo（下劈由莉莉本人打）/ 未启用骑士：用她自己的挥刀动作
                _attackAnim = new[] { "ATTACKS/attack_DEFAULT_A", "ATTACKS/attack_DEFAULT_B", "ATTACKS/attack_DEFAULT_C" }[idx % 3];
            }
            // 地面第五刀蓄力阶段不显示刀光；复用实际出伤害的 pendingHit 触发点。
            _pendingSlashIndex = idx;
            _pendingSlashAir = air;
            if (!useKnight) _knightStrikePending = false;
            _pendingKnightSlash = useKnight && (_knightStrikePending || hd > 0f);
            _pendingSlashFacing = _attackFacing;
            if (useKnight && !_pendingKnightSlash)
            {
                EmitKnightAttackBodyEmbers();
                if (_fx != null) _fx.SpawnSlash(idx, air, _slashPos, _pendingSlashFacing, _slashDir, _attackIsPogo);
            }
            // 莉莉的召唤动作也压到同样长度，和骑士的挥砍齐平
            _attackSpeed = SpeedOf(_attackAnim, _attackTimer);
            swingDurLog = NativeAttackDuration;

            float gap = Time.time - _lastAttackAtPrev;
            _lastAttackAtPrev = Time.time;
            if (_logCount < 8)
            {
                _logCount++;
                ModLog.Info("\u5e73A #" + _logCount + " " + _attackAnim +
                            " \u9ed1\u9a91\u58eb=" + (useKnight ? "\u6709" : "\u65e0") +
                            " \u901f\u5ea6x" + _attackSpeed.ToString("0.##") +
                            (air
                                ? " \u7a7a\u4e2d\u8fde\u51fb=" + (idx + 1) + "/3 \u5269\u4f59=" + _airAttacksLeft +
                                  (pogo ? " pogo\u514d\u514d" : "")
                                : " \u5730\u9762\u8fde\u51fb=" + (idx + 1) + "/5"));
            }
        }

        /// <summary>
        /// 斩击弧光的生成位置：EL lv3 逐段判定偏移（ca_s5000_lv3_attack_inplace_* 的
        /// AbilityTimeline Offset.Translation，UE 单位 ÷200 换算 HK units）：
        ///   地面 A(100,0,100) B(100,0,140) C(120,0,130) D(100,0,80) E(160,0,160)
        ///   空中 A(120,0,100) B(100,0,150) C(120,0,130)
        /// 上劈/下劈（pogo）时按 fowerd 数据抬高/压低。前移量乘攻击范围倍率。
        /// </summary>
        Vector3 SlashPos(int idx, bool air, string dir)
        {
            float f = _attackFacing;
            Vector3 p = transform.position;
            float fwd, up;
            if (air)
            {
                switch (idx) {
                    case 1: fwd = .50f; up = .75f; break;
                    case 2: fwd = .60f; up = .65f; break;
                    case 3: fwd = .60f; up = .60f; break;
                    case 4: fwd = .80f; up = .80f; break;
                    default: fwd = .60f; up = .50f; break;
                }
            }
            else
            {
                switch (idx)
                {
                    case 1: fwd = 0.50f; up = 0.70f; break;   // attack_stand_B
                    case 2: fwd = 0.60f; up = 0.65f; break;   // attack_stand_C
                    case 3: fwd = 0.50f; up = 0.40f; break;   // attack_stand_D 重击
                    case 4: fwd = 0.80f; up = 0.80f; break;   // attack_stand_E 收招
                    default: fwd = 0.50f; up = 0.50f; break;  // attack_stand_A
                }
            }
            if (string.Equals(dir, "upward", StringComparison.OrdinalIgnoreCase))
            {
                fwd *= 0.55f; up = 0.95f;      // 上劈：弧光在头顶
            }
            else if (string.Equals(dir, "downward", StringComparison.OrdinalIgnoreCase))
            {
                fwd *= 0.55f; up = -0.75f;     // 下劈：弧光在脚下
            }
            p.x += f * fwd * LilyPlugin.AttackRangeMultiplier;
            p.y += up;
            return p;
        }

        /// <summary>把某段动画压缩到目标时长（HK 的攻击窗口比 EL 短）。返回 state 需要的速度倍率。</summary>
        float SpeedOf(string anim, float targetDuration)
        {
            var a = _data.FindAnimation(anim);
            if (a != null && a.Duration > 0.05f)
                return Mathf.Clamp(a.Duration / targetDuration, 0.5f, 3.5f);
            return 1f;
        }

        void Play(string anim, bool loop)
        {
            if (anim == _curAnim && loop == _curLoop) return;

            var cur = _state.GetCurrent(0);
            // 同名非循环动画正在播 -> 不打断
            if (cur != null && !loop && anim == _curAnim) return;

            // 朝向全部交给 ApplyFacing 计算出的 _faceSign，在顶点阶段应用

            var e = _state.SetAnimation(0, anim, loop);
            // EL climb command BlendIn=0: preserve the reaching pose at entry.
            if (e != null && (LedgeClimbing || anim == "locomotion/jump_up_air" || anim == "locomotion/dodge" || anim == "locomotion/dodge_air")) e.MixDuration = 0f;
            if (e != null && !loop) e.End += OnOnceAnimEnd;
            _curAnim = anim; _curLoop = loop;
        }

        void OnOnceAnimEnd(Spine.TrackEntry e)
        {
            // 非循环动画播完保持最后姿态，等状态机切换；受击计时结束回 idle 由 damageTimer 控制
        }

        // ---------------- 网格重建 ----------------

        void RebuildMesh()
        {
            _verts.Clear(); _uvs.Clear(); _cols.Clear(); _tris.Clear();
            Vector3 ledgeVisual = LedgeVisualOffset();
            Color hurtTint=HurtTint;
            // Source CurveLinearColor is linear-light; the host's gamma-space
            // sprite shader needs display-space modulation to avoid a black-red body.
            if(QualitySettings.activeColorSpace==ColorSpace.Gamma)hurtTint=hurtTint.gamma;
            var root = _skeleton.Bones.Items[0];
            // X：减 root 位移，把 EL 带位移的 walk/run 抵消成原地
            // Y：减 root 位移后再用固定脚底基准，既消除双重跳跃，又保证脚踩在原点
            float rx = root.WorldX, ry = root.WorldY + _footDelta;
            if(deathPose){rx=deathRoot.x;ry=deathRoot.y+_footDelta;}
            float s = UnitsPerSkeleton * _scale;

            var drawOrder = _skeleton.DrawOrder.Items;
            int n = _skeleton.DrawOrder.Count;
            for (int i = 0; i < n; i++)
            {
                var slot = drawOrder[i];
                var att = slot.Attachment;
                if (att == null) continue;
                float alpha = slot.A * _skeleton.A;
                if (alpha <= 0.004f) continue;
                float cr = slot.R * _skeleton.R * hurtTint.r, cg = slot.G * _skeleton.G * hurtTint.g,
                      cb = slot.B * _skeleton.B * hurtTint.b;
                byte colR = (byte)(Mathf.Clamp01(cr) * 255f);
                byte colG = (byte)(Mathf.Clamp01(cg) * 255f);
                byte colB = (byte)(Mathf.Clamp01(cb) * 255f);
                byte colA = (byte)(Mathf.Clamp01(alpha) * 255f);
                var col = new Color32(colR, colG, colB, colA);

                var region = att as Spine.RegionAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, _wv, 0);
                    var uvs = region.UVs;
                    int b = _verts.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        _verts.Add(new Vector3((wv(k * 2) - rx) * s * _faceSign, (wv(k * 2 + 1) - ry) * s, 0f) + ledgeVisual);
                        // spine 的 v 从图顶部算，Unity 的 v 从底算 -> 翻转
                        _uvs.Add(new Vector2(uvs[k * 2], 1f - uvs[k * 2 + 1]));
                        _cols.Add(col);
                    }
                    // 镜像时三角形绕序要反过来，否则背面剔除会看不到
                    if (_faceSign >= 0f)
                    {
                        _tris.Add(b); _tris.Add(b + 1); _tris.Add(b + 2);
                        _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 3);
                    }
                    else
                    {
                        _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 1);
                        _tris.Add(b); _tris.Add(b + 3); _tris.Add(b + 2);
                    }
                }
                else
                {
                    var mesh = att as Spine.MeshAttachment;
                    if (mesh == null) continue;
                    int vn = mesh.WorldVerticesLength / 2;
                    if (_wv.Length < vn * 2) _wv = new float[vn * 2];
                    mesh.ComputeWorldVertices(slot, _wv);
                    var uvs = mesh.UVs;
                    int b = _verts.Count;
                    for (int k = 0; k < vn; k++)
                    {
                        _verts.Add(new Vector3((wv(k * 2) - rx) * s * _faceSign, (wv(k * 2 + 1) - ry) * s, 0f) + ledgeVisual);
                        _uvs.Add(new Vector2(uvs[k * 2], 1f - uvs[k * 2 + 1]));
                        _cols.Add(col);
                    }
                    var t = mesh.Triangles;
                    if (_faceSign >= 0f)
                        for (int k = 0; k < t.Length; k++) _tris.Add(b + t[k]);
                    else
                        for (int k = 0; k + 2 < t.Length; k += 3)
                        {
                            _tris.Add(b + t[k]); _tris.Add(b + t[k + 2]); _tris.Add(b + t[k + 1]);
                        }
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_cols);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
        }

        // 便捷访问 _wv（避免每次都写 _wv[...]）
        float wv(int i) { return _wv[i]; }

        /// <summary>反射调用 ImageConversion.LoadImage（绕开 Unity 6 的 ReadOnlySpan 重载）。</summary>
        public static bool LoadPngStatic(Texture2D tex, byte[] bytes)
        {
            try
            {
                Type t = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    t = asm.GetType("UnityEngine.ImageConversion", false);
                    if (t != null) break;
                }
                if (t == null) return false;
                var mi = t.GetMethod("LoadImage", BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Texture2D), typeof(byte[]) }, null);
                if (mi == null) return false;
                var r = mi.Invoke(null, new object[] { tex, bytes });
                return r is bool && (bool)r;
            }
            catch (Exception e) { ModLog.Error("LoadPng: " + e.Message); return false; }
        }

        public class NullTextureLoader : Spine.TextureLoader
        {
            public void Load(Spine.AtlasPage page, string path) { page.rendererObject = null; }
            public void Unload(object texture) { }
        }
    }

    internal static class ModLog
    {
        internal static BepInEx.Logging.ManualLogSource Log;
        public static void Info(string m) { if (Log != null) Log.LogInfo("[Lily] " + m); }
        public static void Warn(string m) { if (Log != null) Log.LogWarning("[Lily] " + m); }
        public static void Error(string m) { if (Log != null) Log.LogError("[Lily] " + m); }
    }
}
