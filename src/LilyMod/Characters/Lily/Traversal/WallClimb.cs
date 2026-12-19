// EL 原版爬墙（WallGrab）：不是空洞骑士的"贴墙下滑 + 蹬墙跳"，而是
//   1) 贴墙后由召唤物（s5070 狼骑士）抓住墙面，莉莉被夹在它身侧悬停，不下滑
//   2) 抓墙期间可以按住上方向上攀爬
//   3) 松开方向不会立刻掉（保留一小段抓握缓冲），按离墙方向才松手
//   4) 到墙顶交给已有的 EL 翻越（ACTION/wall_climb_high/low，见 LilyLedge）
// 数据来源：CAS_WallGrab（SpiritClass=BP_s5070_Killer、StateWallGrab/StateIgnoreGravity/StateLockMove）、
//           CA_s5070_WallGrab（MOVE_Flying、忽略重力）、BP_WallGrabComponent（自动检测）。
using System;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        public bool WallGrabbing { get; private set; }
        public bool WallClimbActive { get { return WallGrabbing; } }

        WolfActor _wolf;
        Rigidbody2D _wallBody;
        float _wallGrabAge, _wallRetryAt;
        float _wallFace;
        readonly TraversalPhysicsLease _wallPhysics = new TraversalPhysicsLease();
        bool _wallFrozen;
        float _wallLockY;
        float _wallSurfaceX;        // 墙面命中点的世界 x（狼爪与莉莉离墙距离的基准）
        bool _wallVisualLogged;
        float _wallDropY;           // 抓墙时莉莉整体下沉量（平滑过渡）
        bool _wallDashFacingRight;
        float _wallDashOverrideUntil = float.NegativeInfinity;
        const float WallDashOverrideSeconds = 0.65f;
        static readonly MethodInfo WallSlideCancel = AccessTools.Method(typeof(HeroController), "CancelWallsliding", Type.EmptyTypes);
        static bool _wallDashCancelFailed;

        const float WallGrabStartTime = 0.5f;   // ACTION/wall_grab_start = 0.5s

        bool UpHeld()
        {
            // 读 HK 自己的 up 动作（自动继承键位/手柄），按住状态
            return SpiritInput.Read("up", false);
        }

        void EnsureWolf()
        {
            if (_wolf != null) return;
            var go = new GameObject("WolfActor");
            // 挂在场景根而不是主角下面：主角的 localScale.x 是 ±1 的朝向翻转，
            // 父级再翻一次会和顶点里的 _face 相互抵消，狼就会突然背对墙。
            var root = transform.root;
            if (root != null && root != transform) go.transform.SetParent(root, false);
            _wolf = go.AddComponent<WolfActor>();
        }

        // 墙面朝向：+1 表示墙在右边。法线比输入方向可靠——玩家可能背对墙下落。
        // surfaceX 输出墙面（命中点）的世界 x，狼的爪子与莉莉离墙距离都以它为基准。
        bool FindWall(float face, out float distance, out Vector2 normal, out float surfaceX)
        {
            distance = 0f;
            normal = Vector2.zero;
            surfaceX = 0f;
            var col = _hero != null ? _hero.GetComponent<Collider2D>() : null;
            if (col == null) return false;
            int mask = 1 << 8; // Terrain
            Bounds b = col.bounds;
            for (int i = 0; i < 4; i++)
            {
                Vector2 o = new Vector2(b.center.x, b.min.y + b.size.y * (0.2f + 0.2f * i));
                var hit = Physics2D.Raycast(o, Vector2.right * face, b.extents.x + 0.90f, mask);
                if (hit.collider == null) continue;
                if (hit.normal.x * face > -0.5f) continue;
                distance = hit.distance - b.extents.x;
                normal = hit.normal;
                surfaceX = hit.point.x;
                return true;
            }
            return false;
        }

        bool FindWall(float face, out float distance, out Vector2 normal)
        {
            float surfaceX;
            return FindWall(face, out distance, out normal, out surfaceX);
        }

        // 墙在哪一侧：优先用"墙面命中点相对角色中心"的位置判断（不受碰撞体法线朝内/朝外的约定影响），
        // 命中点几乎与角色中心重合时才退回法线。左右墙的镜像/偏移全部由它驱动，
        // 之前用 -sign(normal.x) 在右侧墙上会判反，导致狼朝向和落爪位置整体镜像错。
        float WallSideFromHit(float surfaceX, Vector2 normal)
        {
            float cx = _hero != null ? _hero.position.x : transform.position.x;
            float d = surfaceX - cx;
            if (Mathf.Abs(d) > 0.02f) return Mathf.Sign(d);
            return -Mathf.Sign(normal.x);
        }

        void StartWallGrab(bool fromSlide)
        {
            _wallBody = _hero.GetComponent<Rigidbody2D>();
            if (_wallBody == null) return;
            float mv = MoveInput();
            float prefer = Mathf.Abs(mv) > 0.1f ? Mathf.Sign(mv) : (FacingRight() ? 1f : -1f);
            float distance;
            Vector2 normal;
            float surfaceX;
            if (FindWall(prefer, out distance, out normal, out surfaceX))
            {
                _wallFace = WallSideFromHit(surfaceX, normal);
                _wallSurfaceX = surfaceX;
            }
            else if (FindWall(-prefer, out distance, out normal, out surfaceX))
            {
                _wallFace = WallSideFromHit(surfaceX, normal);
                _wallSurfaceX = surfaceX;
            }
            else return;

            // Near the lip, climb immediately instead of briefly summoning a wolf
            // whose raised arm would extend above the available wall.
            TryStartLedge(_wallFace);
            if (LedgeClimbing) return;

            CancelKnightStrike();
            AttackPatch.ReleaseHover();
            _airHoverUntil = 0f;
            if ((_wallBody.constraints & RigidbodyConstraints2D.FreezePosition) != 0) return;
            try {
                _wallPhysics.Acquire(_wallBody, RigidbodyConstraints2D.FreezePositionY, true);
                WallGrabbing = true;
                _wallDashOverrideUntil = float.NegativeInfinity;
                _wallGrabAge = 0f;
                _wallVisualLogged = false;
                _curAnim = null;
                _wallFrozen = true;
                _wallBody.velocity = Vector2.zero;
                _wallLockY = _wallBody.position.y;
                EnsureWolf();
            } catch { StopWallGrab("进入失败"); throw; }
            ModLog.Info("EL 抓墙开始 face=" + _wallFace.ToString("0") + (fromSlide ? "（贴墙）" : "（自动吸附）") +
                        " dist=" + distance.ToString("0.###") + " normal=" + normal.x.ToString("0.##") +
                        " surfaceX=" + _wallSurfaceX.ToString("0.##") + " lilyX=" + transform.position.x.ToString("0.##"));
        }

        // EL 的 WallGrabComponent 每帧对静态地形做检测；这里用同一判据：
        // 空中、下落、侧向贴墙、且没有按离墙方向。
        bool AutoCatchWall()
        {
            if (!LilyPlugin.WallClimbAutoCatch) return false;
            if (CS("onGround") || CS("swimming")) return false;
            if (Velocity().y > 0.6f) return false;
            float mv = MoveInput();
            float face = Mathf.Abs(mv) > 0.1f ? Mathf.Sign(mv) : (FacingRight() ? 1f : -1f);
            float distance; Vector2 normal;
            if (!FindWall(face, out distance, out normal)) return false;
            return distance < 0.16f;
        }

        // 自动吸附沿用空洞骑士的螳螂爪解锁（EL 里则是击败 s5070 获得的 WallGrab 能力），
        // 没拿爪之前不凭空多出爬墙能力。
        bool HasWallClaw()
        {
            var pd = PlayerData.instance;
            if (pd == null) return true;
            return pd.GetBool("hasWalljump");
        }

        void StopWallGrab(string reason, bool natural = false, bool preserveDashAway = false)
        {
            bool owned = WallGrabbing || _wallPhysics.Active;
            WallGrabbing = false;
            _wallPhysics.Release();
            _wallFrozen = false;
            // Teardown must also invalidate a recent exit when no lease remains.
            if (!preserveDashAway) ConsumeWallDashOverride();
            if (!owned) {
                // A teardown may arrive while the detached pose is still fading.
                if (!natural && _wolf != null) _wolf.Hide();
                return;
            }
            _wallRetryAt = Time.time + 0.15f;
            if (preserveDashAway)
            {
                var hero = Obj() as HeroController;
                if (WallDashContextAllowed(hero))
                {
                    WallDashDirection.TryChoose(true, _wallFace < 0f,
                        SpiritInput.Read("left", false), SpiritInput.Read("right", false), out _wallDashFacingRight);
                    _wallDashOverrideUntil = Time.time + WallDashOverrideSeconds;
                    // Keep the departure facing after the short correction window expires.
                    SetWallDashFacing(hero, _wallDashFacingRight);
                }
                else ConsumeWallDashOverride();
            }
            if (_wolf != null) _wolf.Hide(natural);
            _curAnim = null;
            ModLog.Info("EL 抓墙结束: " + reason);
        }

        // HeroDash flips the host sprite whenever its wallSliding flag is stale.
        // Clear that flag before the host dash runs, then synchronize the host and
        // Lily's cached facing from the current horizontal input or wall exit side.
        bool WallDashContextAllowed(HeroController hero)
        {
            return hero != null && isActiveAndEnabled && LilyPlugin.WallClimb &&
                !hero.cState.onGround && !hero.cState.swimming && !hero.cState.dead &&
                !hero.cState.recoiling && !hero.cState.hazardDeath && !hero.cState.hazardRespawning &&
                !hero.cState.transitioning && !hero.cState.focusing && !hero.cState.casting &&
                !LedgeClimbing && !PoundActive && !HealingActive && !IsSitting();
        }

        void RefreshWallDashContext(HeroController hero)
        {
            if (!WallGrabbing && float.IsNegativeInfinity(_wallDashOverrideUntil)) return;
            if (!WallDashContextAllowed(hero) || (!WallGrabbing && Time.time > _wallDashOverrideUntil))
            { ConsumeWallDashOverride(); return; }
            if (WallGrabbing) return;

            // A deliberate turn after leaving the wall becomes the neutral-input
            // fallback. Do not extend the original deadline on movement input.
            bool left = SpiritInput.Read("left", false);
            bool right = SpiritInput.Read("right", false);
            if (left || right)
                WallDashDirection.TryChoose(true, _wallDashFacingRight, left, right, out _wallDashFacingRight);
        }

        internal void PrepareWallDashFacing(HeroController hero)
        {
            RefreshWallDashContext(hero);
            bool wallContext = (WallGrabbing || Time.time <= _wallDashOverrideUntil) &&
                WallDashContextAllowed(hero);
            if (!wallContext) return;

            bool remembered = WallGrabbing ? _wallFace < 0f : _wallDashFacingRight;
            bool faceRight;
            if (!WallDashDirection.TryChoose(true, remembered,
                SpiritInput.Read("left", false), SpiritInput.Read("right", false), out faceRight)) return;

            if (hero.cState.wallSliding && !ClearStaleWallSlide(hero))
            { ConsumeWallDashOverride(); return; }
            SetWallDashFacing(hero, faceRight);
        }

        bool ClearStaleWallSlide(HeroController hero)
        {
            if (_wallDashCancelFailed) return false;
            try
            {
                if (WallSlideCancel == null) throw new MissingMethodException("HeroController.CancelWallsliding");
                WallSlideCancel.Invoke(hero, null);
                if (hero.cState.wallSliding) throw new InvalidOperationException("Native wall-slide cancellation left its flag set");
                return true;
            }
            catch (Exception e)
            {
                _wallDashCancelFailed = true;
                ModLog.Warn("Wall dash correction disabled: native wall-slide cleanup failed: " + e.GetBaseException().Message);
                return false;
            }
        }

        void SetWallDashFacing(HeroController hero, bool faceRight)
        {
            if (faceRight) hero.FaceRight(); else hero.FaceLeft();
            _lastFacing = hero.cState.facingRight;
            _facingKnown = true;
        }

        internal void CompleteWallDashFacing(HeroController hero)
        {
            // Release owned physics only after the native dash actually starts.
            if (WallGrabbing) StopWallGrab("冲刺", true);
            _lastFacing = hero.cState.facingRight;
            _facingKnown = true;
            ConsumeWallDashOverride();
        }

        internal void ConsumeWallDashOverride()
        {
            _wallDashOverrideUntil = float.NegativeInfinity;
        }

        void UpdateWallClimb()
        {
            try { UpdateWallClimbCore(); }
            catch (System.Exception e) { StopWallGrab("异常中断"); ModLog.Error("抓墙已安全退出: " + e); }
        }

        void UpdateWallClimbCore()
        {
            if (_hero == null) { StopWallGrab("无角色"); return; }
            RefreshWallDashContext(Obj() as HeroController);
            if (!WallGrabbing) DecayWallVisual();
            if (!LilyPlugin.WallClimb)
            {
                if (WallGrabbing) StopWallGrab("功能关闭");
                return;
            }

            bool sliding = CS("wallSliding");
            if (!WallGrabbing)
            {
                if (PoundActive || TraversalOwnsMovement || CS("onGround") || CS("focusing") ||
                    CS("casting") || CS("hazardDeath") || CS("hazardRespawning") || CS("transitioning") ||
                    SpiritUnavailable || IsSitting() ||
                    Time.time < _wallRetryAt || AttackWindowActive || Time.time < _spiritSummonUntil) return;
                // EL 的 WallGrabComponent 是自动检测贴墙（不是"按住方向"），
                // 这里在保留 HK 螳螂爪解锁前提下补上自动吸附。
                bool canGrab = sliding || AutoCatchWall();
                if (!canGrab) return;
                if (!sliding && !HasWallClaw()) return;
                StartWallGrab(sliding);
                return;
            }

            if (_wallBody == null) { StopWallGrab("无刚体"); return; }
            // 真正离开墙、死亡、受击、冲刺、落地、翻越都结束抓墙
            if (CS("dead") || HeroState().ToLower().Contains("dead") ||
                CS("recoiling") || CS("dashing") || CS("shadowDashing") || CS("backDashing") ||
                HealingActive || CS("focusing") || CS("casting") || CS("hazardDeath") ||
                CS("hazardRespawning") || CS("transitioning") || IsSitting() || !_wallBody.simulated)
            { StopWallGrab("状态改变"); return; }

            if (LedgeClimbing || CS("onGround")) { StopWallGrab("落地或翻越", true); return; }
            if (!sliding)
            {
                // EL 的抓握不依赖"按住朝墙方向"：松开方向仍然挂着（wall_grab_loop 是循环悬挂）。
                // 只要还贴着墙就继续保持，按跳/按反方向/按下方才松手。
                float wallDistance; Vector2 wallNormal;
                if (!FindWall(_wallFace, out wallDistance, out wallNormal)) { StopWallGrab("离开墙面", true, true); return; }
            }

            // EL 的墙跳以向上为主（CA_JumpFromWall 的 DirectionInputProfile 含 Up，继承 CA_Jump）。
            // 抓墙状态由我们接管，所以墙跳速度也在 LateUpdate 里统一给，避免和 HK 的斜向墙跳叠加。
            if (SpiritInput.Read("jump", true))
            {
                StopWallGrab("墙跳", true, true);
                if (_wallBody != null)
                    _wallBody.velocity = new Vector2(-_wallFace * 1.2f, 14.5f);
                return;
            }

            // 按离墙方向 / 按下方 -> 主动松手
            float mv = MoveInput();
            if (Mathf.Abs(mv) > 0.2f && mv * _wallFace < 0f) { StopWallGrab("反向离开", true, true); return; }
            if (SpiritInput.Read("down", false)) { StopWallGrab("按下松手", true, true); return; }

            TryStartLedge(_wallFace);
            if (LedgeClimbing) return;

            _wallGrabAge += Time.deltaTime;

            // 悬停：EL 的 StateIgnoreGravity + bResetVelocity 让抓墙时完全不下滑。
            // 抓墙起点就已把 gravityScale 归零并冻结 Y；这里再兜一层，防止别的系统改回速度。
            // WallClimbSpeed>0 时才额外提供匀速上爬（非原版，默认关）。
            float climb = LilyPlugin.WallClimbSpeed > 0.01f && UpHeld() ? LilyPlugin.WallClimbSpeed : 0f;
            if (climb > 0.01f)
            {
                if (_wallFrozen) { _wallPhysics.SetVerticalFreeze(false); _wallFrozen = false; }
                _wallBody.velocity = new Vector2(0f, climb);
                _wallLockY = _wallBody.position.y;
            }
            else
            {
                if (!_wallFrozen)
                {
                    _wallPhysics.SetVerticalFreeze(true);
                    _wallFrozen = true;
                }
                if (_wallBody.velocity.sqrMagnitude > 0.0001f) _wallBody.velocity = Vector2.zero;
                // 兜底：HeroController 若绕过物理直接改位置，这里把高度拉回抓墙点。
                Vector2 wp = _wallBody.position;
                if (Mathf.Abs(wp.y - _wallLockY) > 0.0005f)
                {
                    wp.y = _wallLockY;
                    _wallBody.position = wp;
                    _wallBody.velocity = Vector2.zero;
                }
            }

            // 刷新墙面位置（狼爪与莉莉离墙距离的基准）。
            TrackWallSurface();
            // 离墙距离：EL 是"被狼抱在怀里"，角色和墙面之间有空隙（WallGrabComponent 的
            // LocalSpaceWallGrabLocationOffset），不像 HK 那样把碰撞体贴死在墙上。
            // 注意：只移动【视觉层】。直接推 Rigidbody2D 会被 HK 的物理步/HeroController 覆盖，
            // 实测推不动（贴墙照旧），所以这里改成分离"碰撞体贴墙 / 图像离墙"。
            ApplyWallGrabVisual();

            // A validated ledge handoff above replaces the old blind upward impulse.
            // With no safe landing (for example a low ceiling), keep the normal wall state.

            UpdateWolfOnWall();
        }

        bool WallAbove(float face)
        {
            var col = _hero.GetComponent<Collider2D>();
            if (col == null) return true;
            Bounds b = col.bounds;
            int mask = 1 << 8;
            Vector2 o = new Vector2(b.center.x, b.max.y - 0.05f);
            var hit = Physics2D.Raycast(o, Vector2.right * face, b.extents.x + 0.40f, mask);
            return hit.collider != null && hit.normal.x * face < -0.6f;
        }

        // 每帧刷新墙面 x（只读射线，不动位置）。
        void TrackWallSurface()
        {
            if (!WallGrabbing) return;
            float distance; Vector2 normal; float surfaceX;
            if (FindWall(_wallFace, out distance, out normal, out surfaceX))
                _wallSurfaceX = Mathf.Lerp(_wallSurfaceX, surfaceX, 0.6f);
        }

        // 莉莉的"视觉层"离墙距离：碰撞体继续贴在墙上（HK 靠这个维持 wallSliding），
        // 只把 LilyActor 这个子节点沿"远离墙"方向平移，于是画面里她整个人悬在狼的怀里、
        // 和白墙之间有明确空隙。偏移量按当前姿势的网格包围盒算，所以她举手/蜷腿时不会插进墙里。
        void ApplyWallGrabVisual()
        {
            if (!WallGrabbing) { DecayWallVisual(); return; }
            var parent = transform.parent;
            if (parent == null) return;
            float away = -_wallFace;
            float gap = Mathf.Max(0.02f, LilyPlugin.WallGrabGap);
            // 用渲染器的世界包围盒取"朝向墙那一侧"的真实边缘：这样无论朝向怎么镜像、
            // 手掌举到多高，都保证她的可见轮廓和墙面之间留出 gap 的空隙。
            float edge;
            if (_renderer != null && _renderer.bounds.size.x > 0.05f)
                edge = away > 0f ? _renderer.bounds.min.x : _renderer.bounds.max.x;
            else
                edge = transform.position.x;
            float wantEdge = _wallSurfaceX + away * gap;
            float dx = (wantEdge - edge) * 0.35f;
            if (Mathf.Abs(dx) < 0.0004f) return;
            // 父级（英雄）在 x 上可能是 ±1 的镜像，localPosition 需要乘回符号
            float ps = Mathf.Sign(parent.lossyScale.x);
            if (ps == 0f) ps = 1f;
            var lp = transform.localPosition;
            lp.x += dx * ps;
            transform.localPosition = lp;
            if (!_wallVisualLogged)
            {
                _wallVisualLogged = true;
                ModLog.Info("EL 抓墙构图: 离墙=" + Mathf.Abs(wantEdge - transform.position.x).ToString("0.##") +
                            " gap=" + gap.ToString("0.##") + " face=" + _wallFace.ToString("0"));
            }
        }

        void DecayWallVisual()
        {
            var lp = transform.localPosition;
            if (Mathf.Abs(lp.x) < 0.001f) { if (lp.x != 0f) { lp.x = 0f; transform.localPosition = lp; } return; }
            lp.x = Mathf.Lerp(lp.x, 0f, 0.35f);
            if (Mathf.Abs(lp.x) < 0.002f) lp.x = 0f;
            transform.localPosition = lp;
        }

        // 切场景/禁用时直接归零，避免下次出现时她带着上一次的偏移。
        void ResetWallVisual()
        {
            ConsumeWallDashOverride();
            var lp = transform.localPosition;
            if (lp.x != 0f) { lp.x = 0f; transform.localPosition = lp; }
            _wallVisualLogged = false;
            _wallDropY = 0f;
        }

        // 抓墙时莉莉整体往下沉一点点（EL 里她是被狼托在怀里、重心偏下）。
        // 只作用于她自己的视觉高度，狼的位置另行补偿，所以看起来是"她在狼怀里往下坐了一点"。
        float WallGrabDropOffset()
        {
            float target = WallGrabbing ? -Mathf.Max(0f, LilyPlugin.WallGrabDrop) : 0f;
            _wallDropY = Mathf.Lerp(_wallDropY, target, 0.25f);
            if (Mathf.Abs(_wallDropY - target) < 0.002f) _wallDropY = target;
            return _wallDropY;
        }

        void UpdateWolfOnWall()
        {
            if (_wolf == null) return;
            var body = _renderer;
            // 构图以【墙面】为基准（用户明确：狼的爪子扣住墙壁、莉莉被抱在怀里离墙一段距离）：
            //   · 狼的骨架原点距墙面 0.337×WolfScale —— 该距离正是渲染轮廓最左点（举起的手/爪）
            //     相对骨架原点的偏移，所以爪子尖端正好落在墙面上。
            //   · 竖直方向沿用截图定标：比莉莉原点低 0.08。
            float s = UnitsPerSkeleton * _scale;
            float away = -_wallFace;
            Vector3 p = transform.position;
            float px = _wallSurfaceX + away * 0.20f;   // X 由 WolfActor 用自身网格对齐墙面，这里只作参考
            // 莉莉抓墙时会整体下沉 WallGrabDrop；这里把它减掉（狼不跟着沉），再按配置整体上抬。
            float py = p.y - _wallDropY + LilyPlugin.WallWolfLift;
            _wolf.Show(new Vector3(px, py, p.z + SpiritSorting.BehindZ), _wallFace, s * LilyPlugin.WolfScale, body, _wallSurfaceX);
        }

    }
}
