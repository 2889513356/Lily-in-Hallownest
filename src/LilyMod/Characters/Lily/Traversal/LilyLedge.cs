using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        // Geometry thresholds are conservative HK adaptation values, NOT recovered EL constants.
        readonly LedgeLifecycle _ledgeLifecycle = new LedgeLifecycle();
        readonly TraversalPhysicsLease _ledgePhysics = new TraversalPhysicsLease();
        public bool LedgeClimbing => _ledgeLifecycle.Active;
        public bool TraversalOwnsMovement => WallGrabbing || _ledgeLifecycle.BlocksFocus;
        Rigidbody2D _ledgeBody;
        Collider2D _ledgeCollider, _ledgePlatform;
        float _ledgeReleaseFixedAt;
        Vector2 _ledgeStart, _ledgeEnd, _ledgeLast, _ledgeColliderOffset, _ledgeColliderSize;
        Vector3 _ledgePlatformPosition;
        LedgeData.Profile _ledgeProfile;
        float _ledgeAge, _ledgeRetryAt, _ledgeLogAt;

        void LedgeRejected(string reason)
        {
            if (Time.time < _ledgeLogAt) return;
            _ledgeLogAt = Time.time + 1.5f;
            ModLog.Info("攀沿候选拒绝: " + reason);
        }
        Vector2 _ledgeHandPoint;
        Spine.Bone _ledgeIKTarget;
        float _ledgeIKX, _ledgeIKY;
        bool _ledgeIKOverridden;

        void RestoreLedgeIKTarget()
        {
            if (!_ledgeIKOverridden || _ledgeIKTarget == null) return;
            _ledgeIKTarget.X = _ledgeIKX;
            _ledgeIKTarget.Y = _ledgeIKY;
            _ledgeIKOverridden = false;
        }

        void ApplyLedgeHandIK()
        {
            if (!LedgeClimbing || !_ledgeProfile.UseIK) return;
            var ik = _skeleton.FindIkConstraint("IK_Arm_R");
            if (ik == null || ik.Mix <= 0f || ik.Target.Parent == null) return;
            var target = ik.Target;
            var root = _skeleton.Bones.Items[0];
            float scale = UnitsPerSkeleton * _scale;
            if (scale <= 0.000001f) return;
            // Invert the same root subtraction, mesh scale, facing and visual offset as RebuildMesh.
            Vector3 local = transform.InverseTransformPoint(new Vector3(_ledgeHandPoint.x,
                _ledgeHandPoint.y, transform.position.z)) - LedgeVisualOffset();
            float sx = local.x / (scale * _faceSign) + root.WorldX;
            float sy = local.y / scale + root.WorldY + _footDelta;
            float x, y;
            target.Parent.WorldToLocal(sx, sy, out x, out y);
            if (float.IsNaN(x) || float.IsNaN(y) || float.IsInfinity(x) || float.IsInfinity(y)) return;
            _ledgeIKTarget = target;
            _ledgeIKX = target.X; _ledgeIKY = target.Y;
            _ledgeIKOverridden = true;
            target.X = x; target.Y = y;
            // Keep the original animation's Mix/bend/stretch values, including its release.
            _skeleton.UpdateWorldTransform();
        }

        float _ledgeApproachX;
        int _ledgeMask;
        bool _ledgeFace;

        bool LedgeInterrupted(bool allowWallGrab = false)
        {
            return PoundActive || (!allowWallGrab && WallGrabbing) || CS("dead") || CS("recoiling") || CS("dashing") || CS("shadowDashing") ||
                CS("backDashing") || CS("hazardDeath") || CS("hazardRespawning") ||
                CS("transitioning") || CS("inConveyorZone") || HealingActive || CS("focusing") || IsSitting() || _hero == null;
        }

        bool SolidLedge(Collider2D c)
        {
            return c != null && c.enabled && !c.isTrigger &&
                (c.attachedRigidbody == null || c.attachedRigidbody.bodyType == RigidbodyType2D.Static) &&
                c.transform != _hero && !c.transform.IsChildOf(_hero);
        }

        bool LedgeObstacle(Collider2D c)
        {
            return c != null && c.enabled && !c.isTrigger &&
                c.transform != _hero && !c.transform.IsChildOf(_hero);
        }

        bool LedgeRoom(Vector2 bodyPosition)
        {
            Vector2 center = bodyPosition + _ledgeColliderOffset;
            // Cached offset avoids stale Transform bounds after a Rigidbody2D.position write.
            Vector2 size = _ledgeColliderSize - Vector2.one * 0.025f;
            foreach (var c in Physics2D.OverlapBoxAll(center, size, 0f, _ledgeMask))
                if (LedgeObstacle(c)) return false;
            return true;
        }

        bool LedgeSweep(Vector2 from, Vector2 to)
        {
            Vector2 delta = to - from;
            if (delta.sqrMagnitude < 0.000001f) return LedgeRoom(to);
            Vector2 center = from + _ledgeColliderOffset;
            foreach (var hit in Physics2D.BoxCastAll(center, _ledgeColliderSize - Vector2.one * 0.025f,
                0f, delta.normalized, delta.magnitude, _ledgeMask))
                if (LedgeObstacle(hit.collider)) return false;
            return LedgeRoom(to);
        }

        Vector2 LedgePoint(float time)
        {
            float y = LedgeMotion.BodyLift(_ledgeProfile, time);
            float x = LedgeMotion.BodyTransfer(_ledgeProfile, time);
            // Keep the full native collider: horizontal travel waits until feet clear the lip.
            // EL changes its collision/IK posture; exact equivalence is not established here.
            // Approach the wall while rising, but keep the entire collider outside the lip.
            float approach = LedgeMotion.BodyLift(_ledgeProfile, time);
            float horizontal = time < LedgeDuration()
                ? Mathf.Lerp(_ledgeStart.x, _ledgeApproachX, approach)
                : Mathf.Lerp(_ledgeApproachX, _ledgeEnd.x, x);
            return new Vector2(horizontal, Mathf.Lerp(_ledgeStart.y, _ledgeEnd.y, y));
        }

        float LedgeDuration() => LedgeMotion.ClearanceTime(_ledgeProfile);
        float LedgeTotalDuration() => LedgeMotion.TotalDuration(_ledgeProfile,
            _data.FindAnimation(_ledgeProfile.Animation).Duration);

        Vector3 LedgeVisualOffset()
        {
            if (!LedgeClimbing || _ledgeBody == null) return Vector3.zero;
            Vector2 visual = new Vector2(
                Mathf.Lerp(_ledgeStart.x, _ledgeEnd.x, LedgeMotion.Horizontal(_ledgeProfile, _ledgeAge)),
                Mathf.Lerp(_ledgeStart.y, _ledgeEnd.y, LedgeMotion.Vertical(_ledgeProfile, _ledgeAge)));
            // Local mesh offset avoids moving the collider or inheriting hero facing flips.
            return transform.InverseTransformVector((Vector3)(visual - _ledgeBody.position));
        }

        void StopLedge(string reason, bool settle = false)
        {
            bool owned = LedgeClimbing || _ledgePhysics.Active;
            try { RestoreLedgeIKTarget(); }
            finally {
                _ledgeLifecycle.Release(Time.time, settle && owned);
                _ledgePhysics.Release();
                _ledgeReleaseFixedAt = Time.fixedTime;
                _ledgePlatform = null;
                _ledgeCollider = null;
                _ledgeBody = null;
                _ledgeAge = 0f;
                _ledgeRetryAt = Time.time + 0.25f;
                _wallRetryAt = Mathf.Max(_wallRetryAt, _ledgeRetryAt);
                if (owned) { _curAnim = null; ModLog.Info("攀沿退出: " + reason + "；物理锁已释放"); }
            }
        }

        void UpdateLedge()
        {
            try { UpdateLedgeCore(); }
            catch (System.Exception e) {
                StopLedge("异常中断");
                ModLog.Error("攀沿已安全退出: " + e);
            }
        }

        void UpdateLedgeCore()
        {
            InstallTraversalGate();
            if (Time.deltaTime <= 0f) return;
            if (_ledgeLifecycle.State == LedgeLifecycle.Phase.Settling) {
                if (LedgeInterrupted()) { StopLedge("落地交接被中断"); return; }
                _ledgeLifecycle.Settle(Time.time, Time.fixedTime > _ledgeReleaseFixedAt && CS("onGround"));
                return;
            }
            if (LedgeClimbing)
            {
                if (!LilyPlugin.ExperimentalLedgeClimb || LedgeInterrupted() || _ledgeBody == null || _ledgeCollider == null ||
                    !_ledgeBody.simulated || _ledgeBody.bodyType != RigidbodyType2D.Dynamic || !_ledgeCollider.enabled || !SolidLedge(_ledgePlatform) ||
                    (_ledgePlatform.transform.position - _ledgePlatformPosition).sqrMagnitude > 0.0001f ||
                    (_ledgeBody.position - _ledgeLast).sqrMagnitude > 0.25f)
                { StopLedge("状态或平台改变"); return; }
                if (_ledgeAge >= LedgeTotalDuration())
                { StopLedge("到达平台", true); return; }
                // Sweep the curved route in bounded substeps, not a diagonal across the lip
                // when a slow frame crosses from the vertical into the horizontal phase.
                float endTime = Mathf.Min(_ledgeAge + Time.deltaTime, LedgeTotalDuration());
                while (_ledgeAge < endTime)
                {
                    float nextTime = Mathf.Min(endTime, _ledgeAge + 1f / 120f);
                    if (_ledgeAge < LedgeDuration() && nextTime > LedgeDuration())
                        nextTime = LedgeDuration();
                    var next = LedgePoint(nextTime);
                    if (!LedgeSweep(_ledgeBody.position, next))
                    { StopLedge("路径被阻挡"); return; }
                    _ledgeBody.position = next;
                    _ledgeLast = next;
                    _ledgeLifecycle.AdvanceTo(nextTime);
                    _ledgeAge = _ledgeLifecycle.Age;
                }
                _ledgeBody.velocity = Vector2.zero;
                // Render the final climb pose once before returning to locomotion next frame.
                return;
            }
            TryStartLedge();
        }

        // A wall catch can hand off directly, before the wolf is shown. Keep the same
        // landing and swept-path validation as the ordinary automatic ledge climb.
        void TryStartLedge(float wallFace = 0f)
        {
            bool fromWall = Mathf.Abs(wallFace) > 0.5f;
            if (_ledgeLifecycle.BlocksFocus || HealingActive || CS("focusing") || !traversalGatePatched ||
                !LilyPlugin.ExperimentalLedgeClimb || Time.time < _ledgeRetryAt ||
                LedgeInterrupted(fromWall) || CS("onGround") ||
                AttackWindowActive || CS("attacking") || CS("altAttacking") ||
                CS("casting") || CS("spellQuake") || _spiritSummonUntil > Time.time ||
                (!fromWall && Mathf.Abs(MoveInput()) < 0.1f)) return;
            if (fromWall && (SpiritInput.Read("down", false) || MoveInput() * wallFace < -0.2f)) return;
            _ledgeBody = _hero.GetComponent<Rigidbody2D>();
            _ledgeCollider = _hero.GetComponent<BoxCollider2D>();
            if (_ledgeBody == null || _ledgeCollider == null || !_ledgeCollider.enabled ||
                !_ledgeBody.simulated || _ledgeBody.bodyType != RigidbodyType2D.Dynamic) return;
            // Never steal the ascending jump or its apex. Only catch a real descent.
            if (!fromWall && !LedgeMotion.CanCatch(_ledgeBody.velocity.y)) return;
            int terrain = LayerMask.NameToLayer("Terrain");
            if (terrain < 0) return; // Fail closed; do not guess a collision layer.
            _ledgeMask = 1 << terrain;
            Bounds bounds = _ledgeCollider.bounds;
            _ledgeColliderOffset = (Vector2)bounds.center - _ledgeBody.position;
            _ledgeColliderSize = bounds.size;
            float face = fromWall ? Mathf.Sign(wallFace) : (MoveInput() > 0f ? 1f : -1f);
            // Include the wolf's raised arm above Lily's head. This is a host-side
            // reach margin, not a recovered EL constant; collision checks stay intact.
            float upperReach = Mathf.Max(0.90f, bounds.size.y * 0.65f);
            if (fromWall)
            {
                EnsureWolf();
                if (_wolf != null && _wolf.Ready)
                {
                    float wolfTop = transform.position.y - _wallDropY + LilyPlugin.WallWolfLift +
                        _wolf.RaisedHeight(UnitsPerSkeleton * _scale * LilyPlugin.WolfScale);
                    upperReach = Mathf.Max(upperReach, wolfTop - bounds.max.y + 0.20f);
                }
            }
            // Scan the actual wall below, then search for its top within the wider reach.
            RaycastHit2D top = default(RaycastHit2D);
            Vector2 probe = Vector2.zero;
            float rise = 0f;
            bool found = false;
            string rejection = "未命中侧墙";
            for (int level = 0; level < 7 && !found; level++)
            {
                Vector2 origin = new Vector2(bounds.center.x, bounds.min.y + 0.06f + bounds.size.y * level / 6f);
                var wall = Physics2D.Raycast(origin, Vector2.right * face, bounds.extents.x + 0.42f, _ledgeMask);
                if (!SolidLedge(wall.collider) || wall.normal.x * face > -0.65f) continue;
                rejection = "墙顶不在抬臂范围内或顶面不平";
                // Nearest full-body landing first; farther candidates handle uneven edges.
                for (int landing = 0; landing < 3 && !found; landing++)
                {
                    float inset = bounds.extents.x + 0.04f + landing * 0.12f;
                    Vector2 candidate = new Vector2(wall.point.x + face * inset, bounds.max.y + upperReach + 0.10f);
                    var hit = Physics2D.Raycast(candidate, Vector2.down, bounds.size.y + upperReach + 0.15f, _ledgeMask);
                    if (!SolidLedge(hit.collider) || hit.normal.y < 0.90f) continue;
                    float height = hit.point.y - bounds.min.y;
                    if (height < 0.06f || height > bounds.size.y + upperReach) continue;
                    Vector2 destination = _ledgeBody.position + new Vector2(candidate.x - bounds.center.x, height + 0.03f);
                    if (!LedgeRoom(destination)) { rejection = "墙顶落点空间不足"; continue; }
                    float safeCenter = wall.point.x - face * (bounds.extents.x + 0.015f);
                    float approachDistance = Mathf.Max(0f, (safeCenter - bounds.center.x) * face);
                    _ledgeApproachX = _ledgeBody.position.x + face * approachDistance;
                    _ledgeHandPoint = new Vector2(wall.point.x, hit.point.y);
                    top = hit; probe = candidate; rise = height; found = true;
                }
            }
            if (!found)
            {
                if (fromWall) LedgeRejected(rejection + " upperReach=" + upperReach.ToString("0.###") +
                    " bodyTop=" + bounds.max.y.ToString("0.###"));
                return;
            }
            _ledgeProfile = rise < bounds.size.y * 0.25f ? LedgeData.Low : LedgeData.High;
            if (_data.FindAnimation(_ledgeProfile.Animation) == null) return;
            _ledgeStart = _ledgeBody.position;
            _ledgeEnd = _ledgeStart + new Vector2(probe.x - bounds.center.x, rise + 0.03f);
            if (!LedgeRoom(_ledgeEnd)) return;
            // Prefer a deeper landing, but retain the edge landing on narrow platforms.
            Vector2 edgeEnd = _ledgeEnd;
            for (int extraStep = 3; extraStep >= 1; extraStep--)
            {
                float extra = 0.20f * extraStep;
                Vector2 deeper = edgeEnd + Vector2.right * face * extra;
                Vector2 supportOrigin = new Vector2(probe.x + face * extra, top.point.y + 0.12f);
                var support = Physics2D.Raycast(supportOrigin, Vector2.down, 0.22f, _ledgeMask);
                if (!SolidLedge(support.collider) || support.normal.y < 0.90f ||
                    Mathf.Abs(support.point.y - top.point.y) > 0.04f) continue;
                if (!LedgeSweep(edgeEnd, deeper)) continue;
                _ledgeEnd = deeper;
                break;
            }
            // Validate the entire conservative route before taking control.
            Vector2 previous = _ledgeStart;
            for (int phase = 0; phase < 2; phase++)
                for (int i = 1; i <= 32; i++)
                {
                    float time = phase == 0 ? LedgeDuration() * i / 32f : LedgeDuration() + (LedgeTotalDuration() - LedgeDuration()) * i / 32f;
                    Vector2 next = LedgePoint(time);
                    if (!LedgeSweep(previous, next))
                    { LedgeRejected("路径阻挡 phase=" + phase + " rise=" + rise.ToString("0.###")); return; }
                    previous = next;
                }
            // Release the wall's gravity/Y lock before caching the ledge constraints.
            // No wolf frame is rendered when the handoff succeeds on the initial catch.
            if (WallGrabbing) StopWallGrab("墙顶直接翻越", true);
            ResetWallVisual();
            CancelKnightStrike();
            AttackPatch.ReleaseHover();
            _airHoverUntil = 0f;
            // Capture only AFTER the previous owner has released its temporary Y freeze.
            // Never take over a body already position-locked by another system.
            if ((_ledgeBody.constraints & RigidbodyConstraints2D.FreezePosition) != 0) return;
            if (!_ledgeLifecycle.Begin(LedgeTotalDuration())) return;
            try {
                _ledgePhysics.Acquire(_ledgeBody, RigidbodyConstraints2D.FreezeAll, false);
                _ledgePlatform = top.collider;
                _ledgePlatformPosition = top.collider.transform.position;
                _ledgeFace = face > 0f;
                _ledgeAge = 0f;
                _ledgeLast = _ledgeStart;
                _ledgeBody.velocity = Vector2.zero;
                _curAnim = null;
                ModLog.Info("攀沿开始: " + _ledgeProfile.Animation + " rise=" + rise.ToString("0.###"));
            } catch { StopLedge("进入失败"); throw; }
        }
    }
}
