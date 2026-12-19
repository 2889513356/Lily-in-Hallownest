// 用 Harmony 改写 HeroController 的出刀，还原《终焉之莉莉》的攻击时序。
//
// EL 的真实时序：
//   按下攻击 → 莉莉起手召唤 → 骑士举剑 → 剑劈下（此时才判定伤害）→ 收招
// 空洞骑士原版：按下攻击 → 立刻出判定
//
// 所以这里把游戏本体的 Attack() 拦下来：
//   1. 先不出伤害（return false），同时通知 LilyActor 播骑士的挥砍
//   2. 等 HitDelay 秒（剑落下的那一刻）再调用游戏真正的 Attack()
// 这样"剑劈下去"和"伤害出现"就在同一时刻。
using System;
using System.Reflection;
using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    public static class AttackPatch
    {
        static bool _installed;
        static Type _heroType;
        static FieldInfo _fAttackTime, _fAttackCooldown, _fAttackDuration, _fMoveInput,
                        _fJumpSteps, _fJumpedSteps, _fDoubleJumpSteps, _fVelocity;

        static object _rbComp;          // Rigidbody2D 组件（用反射拿，避免引用 Physics2D 程序集）
        static PropertyInfo _piVelocity;
        static Rigidbody2D _hoverBody;
        static bool _addedFreezeY;

        public static void ReleaseHover()
        {
            if (_hoverBody != null && _addedFreezeY)
                _hoverBody.constraints &= ~RigidbodyConstraints2D.FreezePositionY;
            _hoverBody = null;
            _addedFreezeY = false;
        }

        static void SetHover(object hero, bool active)
        {
            var component = hero as Component;
            var body = component != null ? component.GetComponent<Rigidbody2D>() : null;
            if (!active || body == null) { ReleaseHover(); return; }
            if (_hoverBody != body)
            {
                ReleaseHover();
                _hoverBody = body;
                _addedFreezeY = (body.constraints & RigidbodyConstraints2D.FreezePositionY) == 0;
            }
            // 清零速度之后物理引擎还会积分重力；锁Y轴才不会逐物理帧下沉。
            // 仅添加Y锁，退出时不覆盖游戏的其他约束或重力设置。
            body.constraints |= RigidbodyConstraints2D.FreezePositionY;
            body.velocity = new Vector2(body.velocity.x, 0f);
        }

        /// <summary>被锁住之前读到的原始方向输入，供朝向判定使用（攻击时仍可转身）。</summary>
        public static float RawMoveInput;

        // 被拦下来的这一次出刀，等剑落下再补发
        static MethodBase _pendingMethod;
        static object _pendingInstance;
        static object[] _pendingArgs;

        /// <summary>为 true 时放行（这是我们自己补发的那一次）。</summary>
        public static bool ForceAllow;
        static KnightActor _issuingKnight;
        static MethodInfo _knightAttackMethod;
        static object _knightNormalDirection;
        static readonly Dictionary<Component, KnightActor> _knightSlashes = new Dictionary<Component, KnightActor>();
        static FieldInfo _slashPoly, _slashClash, _slashSlashing, _slashAngle, _slashFsm;
        static readonly List<Component> _closedSlashes = new List<Component>();
        static bool _slashWindowPatched;

        internal static KnightActor ResolveKnightSource(GameObject source)
        {
            if (source == null) return null;
            foreach (var pair in _knightSlashes)
                if (pair.Key != null && pair.Value != null && pair.Value.DamageWindowActive &&
                    (source == pair.Key.gameObject || source.transform.IsChildOf(pair.Key.transform))) return pair.Value;
            return null;
        }

        internal static bool CanPrepareKnight(object hero) => hero != null && _knightAttackMethod != null;
        // Native slashes remain parented to the hero. Reproject their world-space
        // sword hull immediately after a turn instead of inheriting its mirror
        // until the next physics step. Unregistered slashes keep the native path.
        public static void RefreshKnightHitboxes()
        {
            foreach (var pair in _knightSlashes)
                if (pair.Key != null && pair.Value != null && pair.Value.DamageWindowActive)
                    KnightHitbox.Tick(pair.Key, pair.Value);
        }

        internal static void PrepareKnight(object hero)
        {
            _pendingMethod = _knightAttackMethod; _pendingInstance = hero;
            _pendingArgs = new[] { _knightNormalDirection };
        }

        public static bool FlushKnight(KnightActor knight)
        {
            _issuingKnight = knight;
            try { return Flush(); }
            finally { _issuingKnight = null; }
        }

        // Keep native nail upgrades/charm calculations and hit multiplier intact.
        // MainWeaponBalance handles finishers once. Keep a fallback if it failed to install.
        public static void KnightDamagePrefix(ref HitInstance hitInstance)
        {
            if(hitInstance.Source==null || PlayerData.instance==null)return;
            foreach(var pair in _knightSlashes)
            {
                if(pair.Key==null || pair.Value==null || !pair.Value.DamageWindowActive)continue;
                if(hitInstance.Source!=pair.Key.gameObject && !hitInstance.Source.transform.IsChildOf(pair.Key.transform))continue;
                if (!MainWeaponBalance.Installed) hitInstance.DamageDealt *= pair.Value.NailDamageMultiplier;
                // Delayed native Attack reads Lily's current facing. Horizontal
                // recoil belongs to this blade; vertical attacks keep their angle.
                if (hitInstance.Direction == 0f || hitInstance.Direction == 180f)
                    hitInstance.Direction = pair.Value.Facing < 0f ? 180f : 0f;
                return;
            }
        }

        static void SetSlashWindow(Component slash, bool active)
        {
            var poly = _slashPoly.GetValue(slash) as Behaviour;
            var clash = _slashClash.GetValue(slash) as Behaviour;
            if (poly != null) poly.enabled = active;
            if (clash != null) clash.enabled = active;
        }

        // Only registered knight attacks bypass HK's fixed stepCounter window.
        // Pogo and every other slash keep the original implementation.
        public static bool KnightSlashFixedPrefix(object __instance)
        {
            var slash = __instance as Component;
            if (slash == null || !_knightSlashes.TryGetValue(slash, out var knight)) return true;
            var lily = LilyActor.Instance;
            bool active = knight != null && knight.DamageWindowActive && lily != null &&
                lily.isActiveAndEnabled && !lily.SpiritUnavailable;
            SetSlashWindow(slash, active);
            if (!active)
            {
                // Cancellation is terminal for this slash, even if Lily recovers
                // before her next LateUpdate. Never reopen a cancelled window.
                KnightHitbox.End(slash);
                _slashSlashing.SetValue(slash, false);
                _knightSlashes.Remove(slash);
            }
            else KnightHitbox.Tick(slash, knight);
            return false;
        }

        public static void KnightSlashCancelled(object __instance)
        {
            var slash = __instance as Component;
            if (slash != null) { KnightHitbox.End(slash); _knightSlashes.Remove(slash); }
        }

        public static void CloseKnightWindows(KnightActor knight)
        {
            if (_knightSlashes.Count == 0) return;
            var remove = _closedSlashes;
            remove.Clear();
            foreach (var pair in _knightSlashes)
            {
                if (pair.Key == null || ReferenceEquals(pair.Value, knight))
                {
                    if (pair.Key != null)
                    {
                        KnightHitbox.End(pair.Key);
                        SetSlashWindow(pair.Key, false);
                        // Stop the native counter too, so it cannot reopen this old slash.
                        _slashSlashing.SetValue(pair.Key, false);
                    }
                    remove.Add(pair.Key);
                }
            }
            foreach (var key in remove) _knightSlashes.Remove(key);
        }

        /// <summary>成功拦截的方法数。为 0 表示没装上，必须走兜底逻辑。</summary>
        public static int PatchedCount;

        public static void Install(object heroController)
        {
            if (_installed) return;
            _installed = true;
            try
            {
                _heroType = heroController.GetType();
                _fAttackTime = F("attack_time");
                _fAttackCooldown = F("attack_cooldown");
                _fAttackDuration = F("attackDuration");
                _fMoveInput = F("move_input");
                _fJumpSteps = F("jump_steps");
                _fJumpedSteps = F("jumped_steps");
                _fDoubleJumpSteps = F("doubleJump_steps");
                _fVelocity = F("current_velocity");
                var comp = heroController as Component;
                if (comp != null)
                {
                    Component rb = null;
                    foreach (var c in comp.GetComponents<Component>())
                    {
                        if (c != null && c.GetType().Name == "Rigidbody2D") { rb = c; break; }
                    }
                    if (rb != null)
                    {
                        _rbComp = rb;
                        _piVelocity = rb.GetType().GetProperty("velocity");
                        ModLog.Info("已取得刚体引用，禁跳可用");
                    }
                    else ModLog.Warn("未找到 Rigidbody2D，禁跳只能压内部速度");
                }


                var harmony = new Harmony("com.lilymod.actor");
                int n = 0;
                foreach (var mi in _heroType.GetMethods(
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance))
                {
                    if (mi.Name != "Attack" || mi.IsGenericMethod) continue;
                    var parameters = mi.GetParameters();
                    if (parameters.Length == 1 && parameters[0].ParameterType.IsEnum)
                    {
                        _knightAttackMethod = mi;
                        _knightNormalDirection = Enum.Parse(parameters[0].ParameterType, "normal", true);
                    }
                    harmony.Patch(mi,
                        new HarmonyMethod(typeof(AttackPatch).GetMethod(
                            nameof(Prefix), BindingFlags.Public | BindingFlags.Static)),
                        new HarmonyMethod(typeof(AttackPatch).GetMethod(
                            nameof(Postfix), BindingFlags.Public | BindingFlags.Static)));
                    n++;
                    ModLog.Info("Harmony 已拦截: " + mi);
                }
                PatchedCount = n;
                // 真正的移动锁：必须在"游戏把方向输入写进 move_input 之后"再清零。
                // 只在 LateUpdate 里清零没用 —— 下一帧 Update 会重新读输入覆盖掉。
                foreach (var mn in new[] { "LookForInput", "HandleInput", "Update", "FixedUpdate" })
                {
                    var mi = _heroType.GetMethod(mn,
                        BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                    if (mi == null) continue;
                    harmony.Patch(mi, null, new HarmonyMethod(typeof(AttackPatch).GetMethod(
                        nameof(LockMovePostfix), BindingFlags.Public | BindingFlags.Static)));
                    ModLog.Info("Harmony 已挂移动锁: " + mn);
                }
                if (_fMoveInput == null) ModLog.Warn("未找到 move_input 字段，移动锁不可用");
                ModLog.Info("Harmony 攻击改写安装完成，共拦截 " + n + " 个方法");

                // 攻击范围：原版判定是 NailSlash 的 PolygonCollider2D 扇形，
                // StartSlash() 按护符缩放 localScale（无护符 1.0 / 长钉 1.15 /
                // 螳螂 1.25 / 两者 1.4）。黑骑士出刀改为用真实大剑几何重写该
                // 多边形；剑几何不可用或 pogo 时仍退回配置倍率的原生扇形。
                PatchNailSlashRange(harmony);
                harmony.Patch(typeof(HealthManager).GetMethod("Hit", new[]{typeof(HitInstance)}),
                    new HarmonyMethod(typeof(AttackPatch).GetMethod(nameof(KnightDamagePrefix))));
                KnightImpact.Warm(ResolveKnightSource);
                foreach (string name in new[] { "FaceLeft", "FaceRight", "Flip" })
                {
                    var turn = AccessTools.Method(_heroType, name, Type.EmptyTypes);
                    if (turn != null) harmony.Patch(turn, postfix: new HarmonyMethod(typeof(AttackPatch), nameof(RefreshKnightHitboxes)));
                }
                harmony.Patch(AccessTools.Method(_heroType, "DoAttack", Type.EmptyTypes),
                    prefix: new HarmonyMethod(typeof(AttackPatch), nameof(KnightNativeInputPrefix)));
                foreach (string name in new[] { "CanJump", "CanDoubleJump", "CanWallJump", "CanDash" })
                {
                    var gate = AccessTools.Method(_heroType, name);
                    if (gate != null) harmony.Patch(gate, prefix: new HarmonyMethod(typeof(AttackPatch), nameof(KnightActionGatePrefix)));
                }
                // Jump/DoubleJump integrate an existing ascent every fixed step.
                // Only accepted action entry points may cancel a knight command.
                foreach (string name in new[] { "HeroJump", "HeroJumpNoEffect", "DoDoubleJump", "DoWallJump", "HeroDash" })
                {
                    var action = AccessTools.Method(_heroType, name);
                    if (action != null) harmony.Patch(action, postfix: new HarmonyMethod(typeof(AttackPatch), nameof(KnightActionPostfix)));
                }

                // Lily spirits own held attack input. Disable both native gates
                // without changing the player's learned Nail Arts or the input.
                foreach (var name in new[] { "CanNailCharge", "CanNailArt" })
                {
                    var method = AccessTools.Method(_heroType, name);
                    if (method == null) throw new MissingMethodException(_heroType.FullName, name);
                    harmony.Patch(method, new HarmonyMethod(typeof(AttackPatch).GetMethod(
                        nameof(NativeNailArtPrefix), BindingFlags.Public | BindingFlags.Static)));
                }
                ModLog.Info("已禁用原版骨钉长按蓄力与剑技，莉莉技能蓄力仍保留");
            }
            catch (Exception e)
            {
                ModLog.Error("Harmony 安装失败: " + e);
            }
        }

        public static bool NativeNailArtPrefix(ref bool __result, ref float ___nailChargeTimer)
        {
            var lily = LilyActor.Instance;
            if (lily == null || !lily.isActiveAndEnabled) return true;
            // The native Update cancellation branches still clear charging,
            // effects and loop audio. Zeroing the timer also rejects stale release.
            ___nailChargeTimer = 0f;
            __result = false;
            return false;
        }

        public static bool KnightNativeInputPrefix()
        {
            var menu = SpiritMenu.Instance; var lily = LilyActor.Instance;
            if (lily == null || !lily.isActiveAndEnabled || menu == null || (!menu.KnightEquipped(menu.RequestedSlot) && !menu.GerrodEquipped(menu.RequestedSlot))) return true;
            // Pogo keeps the native directional attack and terrain contract.
            return lily.SpiritAir && SpiritInput.Read("down", false);
        }
        public static bool KnightActionGatePrefix(ref bool __result)
        {
            var lily = LilyActor.Instance;
            if (lily == null || (!lily.KnightAllInputLocked && !(SpiritMenu.Instance!=null && SpiritMenu.Instance.GerrodAllInputLocked)) || lily.SpiritUnavailable) return true;
            __result = false; return false;
        }
        public static void KnightActionPostfix(object __instance, MethodBase __originalMethod, bool __runOriginal)
        {
            var lily = LilyActor.Instance; var hero = __instance as HeroController;
            if (!__runOriginal || lily == null || !lily.isActiveAndEnabled || hero == null ||
                hero != HeroController.instance || __originalMethod == null) return;
            // Match the state established by this entry, not a different action's
            // old flag. Harmony also runs postfixes when another prefix suppresses
            // the original; those are not successful movement admissions.
            bool accepted;
            switch (__originalMethod.Name)
            {
                case "HeroJump":
                case "HeroJumpNoEffect":
                case "DoWallJump": accepted = hero.cState.jumping; break;
                case "DoDoubleJump": accepted = hero.cState.doubleJumping; break;
                case "HeroDash": accepted = hero.cState.dashing; break;
                default: return;
            }
            if (accepted) lily.KnightMovementAccepted();
        }

        /// <summary>挂 StartSlash 后处理：优先用黑骑士剑弧判定，失败则放大原生扇形。</summary>
        static void PatchNailSlashRange(Harmony harmony)
        {
            try
            {
                Type ns = FindType("NailSlash");
                if (ns == null) { ModLog.Warn("未找到 NailSlash 类型，攻击范围倍率无效"); return; }
                var mi = ns.GetMethod("StartSlash",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (mi == null) { ModLog.Warn("NailSlash 上没有 StartSlash 方法"); return; }
                harmony.Patch(mi, null, new HarmonyMethod(typeof(AttackPatch).GetMethod(
                    nameof(NailSlashRangePostfix), BindingFlags.Public | BindingFlags.Static)));
                var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
                _slashPoly = ns.GetField("poly", flags);
                _slashClash = ns.GetField("clashTinkPoly", flags);
                var fixedUpdate = ns.GetMethod("FixedUpdate", flags);
                _slashSlashing = ns.GetField("slashing", flags);
                _slashAngle = ns.GetField("slashAngle", flags);
                _slashFsm = ns.GetField("slashFsm", flags);
                if (_slashPoly != null && _slashClash != null && _slashSlashing != null && fixedUpdate != null)
                {
                    harmony.Patch(fixedUpdate, new HarmonyMethod(typeof(AttackPatch).GetMethod(nameof(KnightSlashFixedPrefix))));
                    var cancel = ns.GetMethod("CancelAttack", flags);
                    if (cancel != null)
                        harmony.Patch(cancel, null, new HarmonyMethod(typeof(AttackPatch).GetMethod(nameof(KnightSlashCancelled))));
                    _slashWindowPatched = cancel != null;
                }
                else ModLog.Warn("黑骑士判定窗口接管不可用，保留原生时序");
                ModLog.Info("攻击范围倍率已挂载: NailSlash.StartSlash x" +
                            LilyPlugin.AttackRangeMultiplier.ToString("0.##"));
            }
            catch (Exception e) { ModLog.Warn("攻击范围补丁安装失败: " + e.Message); }
        }

        /// <summary>跨程序集按名字找类型（Assembly-CSharp 不能被直接引用）。</summary>
        static Type FindType(string name)
        {
            foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
            {
                try
                {
                    foreach (var t in a.GetTypes())
                        if (t.Name == name) return t;
                }
                catch { }   // 有程序集会抛 ReflectionTypeLoadException，跳过即可
            }
            return null;
        }

        /// <summary>
        /// StartSlash 之后：黑骑士出刀把骨钉扇形换成大剑扫掠凸包；
        /// 其余情况（下劈/法术/剑几何不可用）保持原版并乘配置倍率。
        /// 两种路径都不改伤害数值、窗口时序或 pogo 反弹。
        /// </summary>
        public static void NailSlashRangePostfix(object __instance)
        {
            try
            {
                var c = __instance as Component;
                if (c == null) return;
                _knightSlashes.Remove(c); // Reuse by pogo must restore the native path.
                KnightHitbox.End(c);
                bool bladeOwned = false;
                if (_issuingKnight != null && _slashWindowPatched)
                {
                    _knightSlashes[c] = _issuingKnight;
                    // Native self-recoil and clash reactions use these values,
                    // separately from the enemy HitInstance. StartSlash resets
                    // them on every native reuse, including vertical/pogo attacks.
                    if (_slashAngle?.GetValue(c) is float angle && (angle == 0f || angle == 180f))
                    {
                        float facingAngle = _issuingKnight.Facing < 0f ? 180f : 0f;
                        _slashAngle.SetValue(c, facingAngle);
                        var fsm = _slashFsm?.GetValue(c) as PlayMakerFSM;
                        var direction = fsm != null ? fsm.FsmVariables.GetFsmFloat("direction") : null;
                        if (direction != null) direction.Value = facingAngle;
                    }
                    var poly = _slashPoly != null ? _slashPoly.GetValue(c) as PolygonCollider2D : null;
                    bladeOwned = KnightHitbox.Begin(c, poly, _issuingKnight);
                    SetSlashWindow(c, _issuingKnight.DamageWindowActive);
                }
                // 视觉隐藏只操作渲染器；碰撞器路径由黑骑士剑弧或原生倍率负责。
                var hero = _pendingInstance as Component;
                if (LilyActor.Instance != null && hero != null &&
                    (c.transform == hero.transform || c.transform.IsChildOf(hero.transform)))
                    LilyActor.Instance.SuppressNailVisuals(c.gameObject);
                if (bladeOwned) return;
                float m = LilyPlugin.AttackRangeMultiplier;
                if (m <= 0.01f || Mathf.Approximately(m, 1f)) return;
                var t = c.transform;
                var s = t.localScale;
                t.localScale = new Vector3(s.x * m, s.y * m, s.z);
            }
            catch { }
        }

        static FieldInfo F(string name)
        {
            return _heroType.GetField(name,
                BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
        }

        static float _detachedLogAt=-100f;

        /// <summary>
        /// 出刀前调用。收招期间直接拒绝；否则先扣住伤害，等剑落下再放。
        /// 任何吞掉攻击的路径都必须置 __state=true，否则 Postfix 会把黑骑士的
        /// 挥砍时长写进 HeroController 的 attack_cooldown，凭空制造一段后摇。
        /// </summary>
        public static bool Prefix(object __instance, object[] __args, MethodBase __originalMethod, out bool __state)
        {
            __state = false; // True only for an off-hand spirit input (no melee recovery).
            try
            {
                if (ForceAllow)
                {
                    ForceAllow = false;      // 这是我们自己补发的，放行
                    return true;
                }

                var lily = LilyActor.Instance;
                if (lily == null) return true;         // 没装好就别拦
                // Off-hand (Insertable) casts are fully detached from Lily's melee
                // recovery. SpiritMenu restores RequestedSlot in a finally block,
                // so slot identity is NOT reliable here; use the frame-scoped gate.
                // Check before ComboLocked: the executioner must be summonable
                // even during the fifth-sword recovery. __state=true makes
                // Postfix skip attack_time / attackDuration / attack_cooldown.
                string dir0 = AttackDirOf(__args);
                bool downward0 = dir0=="downward";
                var spirits0 = SpiritMenu.Instance;
                if (!downward0 && spirits0 != null && spirits0.KnightEquipped(spirits0.RequestedSlot))
                { __state = true; return false; }
                // Two complementary signals: the frame gate covers the shared
                // attack key, and slot identity covers native DoAttack paths.
                if(!downward0 && spirits0!=null &&
                   (IndependentAttackGate.ShouldConsume(downward0,Time.frameCount) ||
                    spirits0.IsInsertable(spirits0.RequestedSlot) || spirits0.SilvaEquipped(spirits0.RequestedSlot) || spirits0.GerrodEquipped(spirits0.RequestedSlot)))
                { __state=true; return false; }
                if (lily.LedgeClimbing || lily.PoundActive) { __state=true; return false; }
                if (lily.ComboLocked) { __state=true; return false; }    // Only exclusive melee recovery is blocked.

                // 攻击方向：HeroController.Attack(AttackDirection) 的参数。
                // "downward" = 空中下劈（pogo）—— 地图通行手段，豁免次数限制。
                string dir = dir0;

                // EL 空战经济：每次升空只有 N 次空中攻击，用完既不出动画也不出伤害。
                // pogo（downward）永远放行，不受此限制。
                var spirits=spirits0;
                if(dir=="downward")
                {
                    lily.CancelKnightCombat();
                    ReleaseHover();
                    if(spirits!=null) spirits.CancelSpiritCast(false); // Pogo must not cancel independent Shadow.
                }
                if(spirits!=null && dir!="downward")
                {
                    if(spirits.Open || spirits.SpiritBusy) { __state=true; return false; }
                    if(spirits.Loadout.Get(spirits.Loadout.ActiveSet,spirits.RequestedSlot)=="s5040")
                    { spirits.TryEleine(); __state=true; return false; }
                    // Insertable dispatch is owned by SpiritMenu, not this melee hook.
                }
                if (!lily.CanStartAttack(dir)) { __state=true; return false; }
                // An off-hand spirit running in parallel makes CanDispatch refuse
                // the melee entry. No Knight swing was started, so Postfix must
                // not install the Knight's recovery cooldown on Lily either.
                if (spirits != null && !spirits.AcceptAttack(dir)) { __state=true; return false; }

                // Runtime proof that an off-hand summon no longer gates melee.
                if (spirits!=null && spirits.IndependentBusy && Time.unscaledTime-_detachedLogAt>2f)
                {
                    _detachedLogAt=Time.unscaledTime;
                    ModLog.Info("Knight melee admitted while off-hand spirit is active");
                }

                // 先把这一刀记下来，等剑落下再补发
                _pendingMethod = __originalMethod;
                _pendingInstance = __instance;
                _pendingArgs = __args;

                // 骑士开始挥剑（此时还没有伤害）
                lily.OnAttackPressed(dir);
                return false;
            }
            catch
            {
                return true;
            }
        }

        /// <summary>
        /// 从被拦截方法的参数里取出攻击方向（HeroController.Attack(AttackDirection)）。
        /// 返回 "normal" / "upward" / "downward"；取不到就返回空串（按 normal 处理）。
        /// 统一转小写：不依赖枚举成员的声明大小写（已从游戏二进制实锤是小写，
        /// 但这里万一哪天换包/改版，pogo 识别不能静默失效）。
        /// </summary>
        static string AttackDirOf(object[] args)
        {
            if (args == null || args.Length == 0 || args[0] == null) return "";
            try { return args[0].ToString().ToLowerInvariant(); }
            catch { return ""; }
        }

        /// <summary>剑已经落下 —— 把刚才扣住的那一次出刀补发给游戏。</summary>
        public static void CancelPending()
        {
            _pendingMethod = null;
            _pendingInstance = null;
            _pendingArgs = null;
        }

        public static bool Flush()
        {
            if (_pendingMethod == null) return false;
            var m = _pendingMethod;
            var inst = _pendingInstance;
            var args = _pendingArgs;
            _pendingMethod = null;
            _pendingArgs = null;
            try
            {
                ForceAllow = true;
                m.Invoke(inst, args);
                return true; // Invocation succeeded; collision/hit confirmation remains the game's responsibility.
            }
            catch (Exception e)
            {
                ModLog.Error("补发出刀失败: " + e.Message);
                return false;
            }
            finally
            {
                ForceAllow = false;
                if (_pendingMethod == null) _pendingInstance = null;
            }
        }

        /// <summary>
        /// 在游戏读完输入之后执行：出招窗口内把方向输入压成 0。
        /// 这样整个挥砍和后摇期间玩家都动不了，连击不会被"走开"打断。
        /// </summary>
        public static void LockMovePostfix(object __instance)
        {
            try
            {
                var lily = LilyActor.Instance;
                if (lily == null) { ReleaseHover(); return; }
                var spirits=SpiritMenu.Instance;
                bool spiritLock=spirits!=null && spirits.SpiritMoveLock && !lily.SpiritUnavailable;
                if(spirits!=null && !lily.SpiritUnavailable && (spirits.SilvaPhysics(__instance) || spirits.GerrodPhysics(__instance)))
                {
                    RawMoveInput=ReadFloat(_fMoveInput,__instance); Set(_fMoveInput,__instance,0f);
                    Set(_fJumpSteps,__instance,0);Set(_fJumpedSteps,__instance,0);Set(_fDoubleJumpSteps,__instance,0);
                    return;
                }
                bool hover = !lily.SpiritUnavailable && lily.SpiritAir && !lily.PogoAttackActive &&
                    (lily.AirHoverActive || (spirits != null && spirits.SpiritHover));
                SetHover(__instance, hover);
                if (lily.ApplyKnightPhysics(__instance))
                { RawMoveInput = ReadFloat(_fMoveInput, __instance); Set(_fMoveInput, __instance, 0f); return; }
                if (lily.SpiritUnavailable || (!lily.AttackWindowActive && !spiritLock && !hover))
                { RawMoveInput = ReadFloat(_fMoveInput, __instance); return; }
                if(spiritLock && _rbComp!=null && _piVelocity!=null)
                {
                    var velocity=(Vector2)_piVelocity.GetValue(_rbComp,null);
                    _piVelocity.SetValue(_rbComp,new Vector2(0f,velocity.y),null);
                }

                // 先把真实方向记下来（转身要用），再把移动压掉
                RawMoveInput = ReadFloat(_fMoveInput, __instance);
                Set(_fMoveInput, __instance, 0f);

                // Pogo must preserve jump progress as well as velocity. Resetting these
                // counters while cState.jumping stays true restarts Jump() every frame,
                // creating unlimited ascent even when the downward slash hits nothing.
                // Keep the existing exclusive-attack lock only for non-pogo attacks.
                if (!lily.PogoAttackActive)
                {
                    Set(_fJumpSteps, __instance, 0);
                    Set(_fJumpedSteps, __instance, 0);
                    Set(_fDoubleJumpSteps, __instance, 0);
                }
                // 纵向速度分三路处理（EL 空战经济 + HK pogo 契约）：
                //   1. pogo（空中下劈）：完全不碰速度 —— 否则会把反弹高度压死，
                //      空洞骑士的地图设计以 pogo 为硬性通行条件。
                //   2. 空中攻击悬停（EL 的 bResetVelocity）：把 y 归零，角色滞留在空中。
                //   3. 其余（地面挥砍 / 上劈）：维持原禁跳逻辑，只压上升。
                if (lily.PogoAttackActive)
                {
                    // pogo 期间放手，让游戏自己的下劈反弹全权工作
                }
                else if (hover)
                {
                    HoldHeight(__instance);   // EL 空中攻击：原地悬停
                }
                else
                {
                    ClampUpwardVelocity(__instance);
                }
            }
            catch { }
        }

        /// <summary>出刀后：把时长与冷却设成 EL 的值。</summary>
        public static void Postfix(object __instance, bool __state)
        {
            // Harmony postfix also runs when the original Attack was suppressed.
            // Off-hand spirit casts (__state=true) must not install the knight's
            // attack timer/cooldown on Lily; that recovery belongs only to a
            // real Knight melee swing.
            if (__state) return;
            try
            {
                var lily = LilyActor.Instance;
                if (_issuingKnight != null)
                {
                    // Native slash state is only the damage carrier. Its cooldown
                    // must never restart the source command's input/lock clock.
                    Set(_fAttackTime, __instance, 0f);
                    Set(_fAttackDuration, __instance, Mathf.Max(.025f, _issuingKnight.RemainingDamageSeconds));
                    Set(_fAttackCooldown, __instance, 0f);
                    return;
                }
                float d = lily != null ? lily.SwingDuration : LilyPlugin.AttackDuration;
                Set(_fAttackTime, __instance, d);
                Set(_fAttackDuration, __instance, d);
                Set(_fAttackCooldown, __instance, d);
            }
            catch { }
        }

        static void Set(FieldInfo f, object o, float v)
        {
            if (f == null || o == null) return;
            try
            {
                object val = (f.FieldType == typeof(int)) ? (object)(int)v : (object)v;
                f.SetValue(o, val);
            }
            catch { }
        }

        /// <summary>
        /// 把纵向速度压到不超过 0：既压游戏内部的 current_velocity，也压刚体速度。
        /// 禁止上升，但不影响下落。
        /// </summary>
        static void ClampUpwardVelocity(object o)
        {
            if (_fVelocity != null && o != null)
            {
                try
                {
                    object v = _fVelocity.GetValue(o);
                    if (v is Vector2)
                    {
                        var v2 = (Vector2)v;
                        if (v2.y > 0f) _fVelocity.SetValue(o, new Vector2(v2.x, 0f));
                    }
                    else if (v is Vector3)
                    {
                        var v3 = (Vector3)v;
                        if (v3.y > 0f) _fVelocity.SetValue(o, new Vector3(v3.x, 0f, v3.z));
                    }
                }
                catch { }
            }
            if (_rbComp != null && _piVelocity != null)
            {
                try
                {
                    object v = _piVelocity.GetValue(_rbComp);
                    if (v is Vector2)
                    {
                        var v2 = (Vector2)v;
                        if (v2.y > 0f) _piVelocity.SetValue(_rbComp, new Vector2(v2.x, 0f));
                    }
                }
                catch { }
            }
        }

        /// <summary>
        /// EL 空中攻击的悬停（原版 ca_s5000_airattack* 的 bResetVelocity=True）：
        /// 出招期间把纵向速度整体归零 —— 不只是禁上升，也不继续下落，
        /// 角色就"滞留"在空中把一套三段连击打完，然后恢复重力。
        /// </summary>
        static void HoldHeight(object o)
        {
            if (_fVelocity != null && o != null)
            {
                try
                {
                    object v = _fVelocity.GetValue(o);
                    if (v is Vector2)
                    {
                        var v2 = (Vector2)v;
                        _fVelocity.SetValue(o, new Vector2(v2.x, 0f));
                    }
                    else if (v is Vector3)
                    {
                        var v3 = (Vector3)v;
                        _fVelocity.SetValue(o, new Vector3(v3.x, 0f, v3.z));
                    }
                }
                catch { }
            }
            if (_rbComp != null && _piVelocity != null)
            {
                try
                {
                    object v = _piVelocity.GetValue(_rbComp);
                    if (v is Vector2)
                    {
                        var v2 = (Vector2)v;
                        _piVelocity.SetValue(_rbComp, new Vector2(v2.x, 0f));
                    }
                }
                catch { }
            }
        }

        static int ReadInt(FieldInfo f, object o)
        {
            if (f == null || o == null) return 0;
            try
            {
                object v = f.GetValue(o);
                return v is int ? (int)v : Convert.ToInt32(v);
            }
            catch { return 0; }
        }

        static float ReadFloat(FieldInfo f, object o)
        {
            if (f == null || o == null) return 0f;
            try
            {
                object v = f.GetValue(o);
                return v is float ? (float)v : Convert.ToSingle(v);
            }
            catch { return 0f; }
        }
    }
}
