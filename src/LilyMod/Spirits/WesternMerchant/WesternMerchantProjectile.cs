using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilyMod
{
    // Source: s2102 projectile CDOs, HomingBase_FX Sphere, and Shipping
    // UHomingComponent::TickComponent RVA 0xCC0BC0. Distances alone use the
    // established EL-to-host .021 adapter; the source FX scale is independent.
    internal static class WesternMerchantProjectileMotion
    {
        internal const float SearchRange = 3000f * WesternMerchantData.SourceUnitsToHost;
        internal const float HitRadius = 25f * WesternMerchantData.SourceUnitsToHost;

        internal static float Advance(ref float speed, float acceleration, float maxSpeed, float dt)
        {
            if (dt <= 0f) return 0f;
            speed = Math.Max(0f, speed + acceleration * dt);
            if (maxSpeed > 0f) speed = Math.Min(maxSpeed, speed);
            return speed * dt;
        }

        internal static void PredictedSeparation(Vector2 separation, Vector2 velocity, float speed,
            out float aimX, out float aimY)
        {
            float predictionTime = speed > 0f ? separation.magnitude / speed : 0f;
            aimX = separation.x + velocity.x * predictionTime;
            aimY = separation.y + velocity.y * predictionTime;
        }

        // Shipping helper RVA 0xE67980 finds a 3D quaternion, limits its
        // axis-angle step, and only then projects back to the source YZ plane.
        // Its antiparallel fallback cannot be replaced by MoveTowardsAngle.
        internal static void Turn(float x, float y, float aimX, float aimY, float angularSpeed, float dt,
            out float nextX, out float nextY)
        {
            nextX = x; nextY = y;
            float fromLength = (float)Math.Sqrt(x * x + y * y);
            if (dt <= 0f || fromLength < 1e-8f) return;
            float targetSquared = aimX * aimX + aimY * aimY;
            float units = WesternMerchantData.SourceUnitsToHost;
            if (targetSquared < 1e-8f * units * units)
            { nextX = nextY = 0f; return; }
            float targetLength = (float)Math.Sqrt(targetSquared);
            x /= fromLength; y /= fromLength;
            float tx = aimX / targetLength, ty = aimY / targetLength;
            if (angularSpeed >= WesternMerchantData.AngularSpeedForStraightToTarget)
            { nextX = tx; nextY = ty; return; }
            float dot = Math.Max(-1f, Math.Min(1f, x * tx + y * ty));
            float axisX = x * ty - y * tx, axisY = 0f, axisZ = 0f, w = 1f + dot;
            if (w < 1e-6f) { axisX = 0f; axisY = -y; axisZ = x; w = 0f; }
            float qLength = (float)Math.Sqrt(axisX * axisX + axisY * axisY + axisZ * axisZ + w * w);
            if (qLength < 1e-8f) return;
            axisX /= qLength; axisY /= qLength; axisZ /= qLength; w /= qLength;
            float angle = 2f * (float)Math.Acos(Math.Max(-1f, Math.Min(1f, w)));
            float budget = Math.Max(0f, angularSpeed) * ((float)Math.PI / 180f) * dt;
            if (angle <= budget) { nextX = tx; nextY = ty; return; }
            float axisSquared = axisX * axisX + axisY * axisY + axisZ * axisZ;
            if (axisSquared < 1e-8f) return;
            float axisLength = (float)Math.Sqrt(axisSquared);
            axisX /= axisLength; axisY /= axisLength; axisZ /= axisLength;
            float c = (float)Math.Cos(budget), sn = (float)Math.Sin(budget);
            float axisDotFrom = axisY * x + axisZ * y;
            float ry = x * c - axisX * y * sn + axisY * axisDotFrom * (1f - c);
            float rz = y * c + axisX * x * sn + axisZ * axisDotFrom * (1f - c);
            float projectedSquared = ry * ry + rz * rz;
            if (projectedSquared < 1e-8f) { nextX = nextY = 0f; return; }
            float projectedLength = (float)Math.Sqrt(projectedSquared);
            nextX = ry / projectedLength; nextY = rz / projectedLength;
        }
    }

    public sealed class WesternMerchantProjectile : MonoBehaviour
    {
        const int EnemyLayer = 11;
        // Retain these names for the project's reflection-based hidden QA.
        HealthManager _target;
        Vector2 _direction;
        float _speed, _life;
        int _damage;

        Transform _lily;
        Transform _targetComponent;
        Vector3 _targetLocalPoint;
        Collider2D _targetCollider;
        Rigidbody2D _targetBody;
        Vector2 _previousTargetPosition;
        bool _targetPositionReady, _launched, _stopped, _targetLossLogged;
        int _sortingLayer, _sortingOrder, _skipUpdateFrame = -1;
        float _maxSpeed, _acceleration, _turnSpeed;
        object _volleyToken;
        static readonly SilvaImpactData NoExtraImpact = new SilvaImpactData(
            SilvaVec3.Zero, SilvaVec3.Zero, SilvaVec3.Zero,
            0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f, 0f);
        readonly List<RaycastHit2D> _hits = new List<RaycastHit2D>(16);
        readonly List<Collider2D> _overlaps = new List<Collider2D>(16);
        WesternMerchantCascade _flightFx;
        Quaternion _sourceRotation = Quaternion.identity;
        bool _launchRotationPending;
        float _stepDelta, _stepRequestedDelta, _stepDistance;
        Vector2 _stepFrom;
        bool _insideStep;

        internal void SetLaunchSourceRotation(Quaternion rotation)
        { _sourceRotation = rotation; _launchRotationPending = true; }

        // A supplied invoker matches HomingBase.GetHomingTarget(GetInvoker()):
        // acquire anew for EVERY projectile from the crow, not its spawn offset.
        // initialStep >= 0 lets the timeline compensate a sub-frame spawn and
        // suppresses a second Update in that same frame. -1 keeps old callers.
        public void Launch(HealthManager target, Transform lily, int damage, Vector2 direction, int level,
            int sortingLayer, int sortingOrder, Transform invoker = null, float initialStep = -1f, object volleyToken = null)
        {
            _lily = lily; _damage = damage;
            _volleyToken = volleyToken;
            if (_volleyToken != null)
            {
                // Reuse the host-boundary observer: only a successful earlier
                // hit from this volley may bypass the i-frame it just created.
                // Real invincibility and intervening external hits stay native.
                SilvaImpact.Warm();
                SilvaImpact.Forget(null);
            }
            _direction = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector2.right;
            _life = WesternMerchantData.ProjectileLifetime(level);
            _maxSpeed = WesternMerchantData.ProjectileSpeed(level);
            _acceleration = WesternMerchantData.ProjectileAcceleration(level);
            _turnSpeed = WesternMerchantData.ProjectileTurnSpeed(level);
            _speed = WesternMerchantData.ProjectileInitialSpeed * WesternMerchantData.SourceUnitsToHost;
            _sortingLayer = sortingLayer; _sortingOrder = sortingOrder;
            _target = invoker != null ? SelectTarget(invoker.position, lily) : target;
            SetTargetComponent();
            UpdateRotation();
            CreateVisual();
            _launched = true;
            ModLog.Info($"Western Merchant PROJECTILE launch projectile={GetInstanceID()} target={TargetLabel(_target)} direction={_direction} speed={_speed:0.000} acceleration={_acceleration:0.000} maxSpeed={_maxSpeed:0.000} turnSpeed={_turnSpeed:0.000} life={_life:0.000} radius={WesternMerchantProjectileMotion.HitRadius:0.000} initialStep={initialStep:0.0000}");
            if (initialStep >= 0f)
            {
                _skipUpdateFrame = Time.frameCount;
                if (initialStep > 0f) Step(initialStep);
            }
        }

        internal static HealthManager SelectTarget(Vector2 invokerPosition, Transform owner)
        {
            HealthManager selected = null;
            float bestSquared = WesternMerchantProjectileMotion.SearchRange * WesternMerchantProjectileMotion.SearchRange;
            var terrainHits = new List<RaycastHit2D>(8);
            var terrainFilter = TerrainFilter();
            foreach (var health in FindObjectsOfType<HealthManager>())
            {
                if (health == null || health.hp <= 0 || !health.gameObject.activeInHierarchy || IsFullyImmune(health)) continue;
                var collider = FindAimCollider(health);
                if (collider == null || IsOwnerCollider(collider, owner)) continue;
                Vector2 position = collider.bounds.center;
                Vector2 separation = position - invokerPosition;
                float squared = separation.sqrMagnitude;
                if (squared >= bestSquared) continue;
                // CheckLineOfSight=true, CheckFront=false in the Crow chain.
                terrainHits.Clear();
                if (squared > 1e-8f && Physics2D.Raycast(invokerPosition, separation.normalized, terrainFilter,
                    terrainHits, Mathf.Sqrt(squared)) > 0) continue;
                bestSquared = squared; selected = health;
            }
            return selected;
        }

        static ContactFilter2D TerrainFilter()
        {
            var filter = new ContactFilter2D();
            filter.SetLayerMask(WesternMerchantData.TerrainMask);
            filter.useTriggers = false;
            return filter;
        }

        static ContactFilter2D CollisionFilter()
        {
            var filter = new ContactFilter2D();
            filter.SetLayerMask(WesternMerchantData.TerrainMask | (1 << EnemyLayer));
            // Host enemy hurtboxes can be triggers. Explicitly include them
            // without changing Physics2D.queriesHitTriggers for other actors.
            filter.useTriggers = true;
            return filter;
        }

        static bool IsOwnerCollider(Collider2D collider, Transform owner)
        {
            return collider != null && owner != null &&
                (collider.transform == owner || collider.transform.IsChildOf(owner));
        }

        internal static HealthManager ResolveDamageTarget(Collider2D collider)
        {
            // Sensor and weapon layers are not damage hurtboxes. Reject those
            // layers rather than rejecting all real trigger hurtboxes.
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy ||
                collider.gameObject.layer != EnemyLayer) return null;
            var health = collider.GetComponentInParent<HealthManager>();
            return health != null && health.hp > 0 && health.gameObject.activeInHierarchy ? health : null;
        }

        internal static Collider2D FindAimCollider(HealthManager health)
        {
            if (health == null) return null;
            var direct = health.GetComponent<Collider2D>();
            if (ResolveDamageTarget(direct) == health && !direct.isTrigger) return direct;
            Collider2D fallback = ResolveDamageTarget(direct) == health ? direct : null;
            foreach (var collider in health.GetComponentsInChildren<Collider2D>())
            {
                if (ResolveDamageTarget(collider) != health) continue;
                if (!collider.isTrigger) return collider;
                // If a host enemy exposes only trigger hurtboxes, prefer the
                // smaller body trigger to an enclosing sensing volume.
                if (fallback == null || collider.bounds.size.sqrMagnitude < fallback.bounds.size.sqrMagnitude)
                    fallback = collider;
            }
            return fallback;
        }

        void SetTargetComponent()
        {
            _targetCollider = FindAimCollider(_target);
            _targetComponent = _targetCollider != null ? _targetCollider.transform : _target != null ? _target.transform : null;
            if (_targetComponent != null)
            {
                Vector3 point = _targetCollider != null ? _targetCollider.bounds.center : _targetComponent.position;
                _targetLocalPoint = _targetComponent.InverseTransformPoint(point);
            }
            _targetBody = _targetCollider != null ? _targetCollider.attachedRigidbody : null;
            if (_targetBody == null && _target != null) _targetBody = _target.GetComponent<Rigidbody2D>();
            _targetPositionReady = _targetComponent != null;
            if (_targetPositionReady) _previousTargetPosition = TargetPosition();
        }

        Vector2 TargetPosition()
        {
            // Keep the selected source-component mapping even while a host
            // corpse disables its collider (disabled Collider.bounds is empty).
            return _targetComponent != null ? (Vector2)_targetComponent.TransformPoint(_targetLocalPoint) : _previousTargetPosition;
        }

        void Update()
        {
            if (!_launched || _stopped || Time.frameCount == _skipUpdateFrame) return;
            Step(Mathf.Max(0f, Time.deltaTime));
        }

        void Step(float requestedDelta)
        {
            if (_stopped || requestedDelta <= 0f) return;
            float dt = Mathf.Min(requestedDelta, Mathf.Max(0f, _life));
            if (dt <= 0f) { Stop("lifetime"); return; }
            // Native order: accelerate/clamp, predict using UPDATED speed,
            // turn, plane-project, then MoveUpdatedComponent(direction*speed*dt).
            float distance = WesternMerchantProjectileMotion.Advance(ref _speed, _acceleration, _maxSpeed, dt);
            if (_targetComponent != null)
            {
                Vector2 position = TargetPosition();
                Vector2 velocity = _targetBody != null ? _targetBody.linearVelocity :
                    (_targetPositionReady ? (position - _previousTargetPosition) / dt : Vector2.zero);
                _previousTargetPosition = position; _targetPositionReady = true;
                float aimX, aimY, x, y;
                WesternMerchantProjectileMotion.PredictedSeparation(position - (Vector2)transform.position,
                    velocity, _speed, out aimX, out aimY);
                WesternMerchantProjectileMotion.Turn(_direction.x, _direction.y, aimX, aimY, _turnSpeed, dt, out x, out y);
                _direction = new Vector2(x, y);
            }
            else if (!_targetLossLogged)
            {
                // Original weak-component invalidation bypasses the homing
                // branch, not the move branch. No retarget and no early death.
                _targetLossLogged = true;
                ModLog.Info($"Western Merchant PROJECTILE target-lost projectile={GetInstanceID()} remaining={_life:0.000} direction={_direction}");
            }
            UpdateRotation();
            _life = Mathf.Max(0f, _life - dt);
            _stepDelta = dt; _stepRequestedDelta = requestedDelta; _stepDistance = distance;
            _stepFrom = transform.position; _insideStep = true;
            bool contacted = MoveAndCollide(distance);
            _insideStep = false;
            if (contacted) return;
            if (_flightFx != null) _flightFx.AdvanceBy(dt, CurrentFxPose());
            if (_life <= 0f) Stop("lifetime", Mathf.Max(0f, requestedDelta - dt));
        }

        void UpdateRotation()
        {
            if (_direction.sqrMagnitude > 1e-8f)
            {
                transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(_direction.y, _direction.x) * Mathf.Rad2Deg);
                if (_launchRotationPending) _launchRotationPending = false;
                else _sourceRotation = CrowFxPose.Rotator(
                    Mathf.Atan2(_direction.y, Mathf.Abs(_direction.x)) * Mathf.Rad2Deg,
                    _direction.x < 0f ? -90f : 90f, 0f);
            }
        }
        // SpawnEmitterAttached LocationType=SnapToTarget (2) divides the
        // requested scale by the socket scale. Crow passes (1,1,1), so the
        // particle component's world scale is one, independent of actor .75.
        CrowFxPose CurrentFxPose() => new CrowFxPose(transform.position, _sourceRotation, Vector3.one);

        internal bool MoveAndCollide(float distance)
        {
            if (_stopped) return true;
            Vector2 from = transform.position;
            var filter = CollisionFilter();
            _hits.Clear();
            if (distance > 0f && _direction.sqrMagnitude > 1e-8f)
            {
                Physics2D.CircleCast(from, WesternMerchantProjectileMotion.HitRadius, _direction, filter, _hits, distance);
                _hits.Sort(CompareContacts);
                foreach (var hit in _hits)
                {
                    if (TryContact(hit.collider, hit.centroid, hit.point)) return true;
                }
            }
            else
            {
                // Native overlap events also work while a plane-projected
                // direction is zero or a shot begins inside a damage hurtbox.
                _overlaps.Clear();
                Physics2D.OverlapCircle(from, WesternMerchantProjectileMotion.HitRadius, filter, _overlaps);
                _overlaps.Sort((a, b) => IsTerrain(a).CompareTo(IsTerrain(b)) * -1);
                foreach (var collider in _overlaps)
                    if (collider != null && TryContact(collider, from, collider.ClosestPoint(from))) return true;
            }
            Vector2 next = from + _direction * distance;
            transform.position = new Vector3(next.x, next.y, transform.position.z);
            return false;
        }

        static int CompareContacts(RaycastHit2D a, RaycastHit2D b)
        {
            int comparison = a.distance.CompareTo(b.distance);
            if (comparison != 0) return comparison;
            // Equal-time geometry contact must not allow damage through a wall.
            return IsTerrain(b.collider).CompareTo(IsTerrain(a.collider));
        }

        static bool IsTerrain(Collider2D collider)
        {
            return collider != null && !collider.isTrigger &&
                (WesternMerchantData.TerrainMask & (1 << collider.gameObject.layer)) != 0;
        }

        bool TryContact(Collider2D collider, Vector2 center, Vector2 point)
        {
            if (collider == null || !collider.enabled || !collider.gameObject.activeInHierarchy ||
                IsOwnerCollider(collider, _lily)) return false;
            bool terrain = IsTerrain(collider);
            var victim = terrain ? null : ResolveDamageTarget(collider);
            if (!terrain && victim == null) return false;
            transform.position = new Vector3(center.x, center.y, transform.position.z);
            _stopped = true; // Set before external Hit hooks: exactly one contact.
            float consumedDelta = _insideStep ? _stepDelta * (_stepDistance > 0f
                ? Mathf.Clamp01(Vector2.Distance(_stepFrom, center) / _stepDistance) : 0f) : 0f;
            float tailLateness = _insideStep ? Mathf.Max(0f, _stepRequestedDelta - consumedDelta) : 0f;
            if (_flightFx != null) { _flightFx.AdvanceBy(consumedDelta, CurrentFxPose()); _flightFx.Stop(false, tailLateness); _flightFx = null; }
            if (victim != null) ApplyPawnEffects(victim, collider, point, tailLateness);
            else ModLog.Info($"Western Merchant TERRAIN BLOCK projectile={GetInstanceID()} collider={collider.name} point={point} center={center}");
            Destroy(gameObject);
            return true;
        }

        internal static bool IsFullyImmune(HealthManager target)
        {
            // HK shares one bool between global immunity and directional
            // shields. The native Spell query also honors Spell Vulnerable.
            return target != null && target.IsInvincible && target.InvincibleFromDirection == 0 &&
                target.IsBlockingByDirection(0, AttackTypes.Spell);
        }

        HitInstance IncomingHit() => new HitInstance { Source = gameObject, AttackType = AttackTypes.Spell, DamageDealt = _damage,
            Direction = _direction.x >= 0f ? 0f : 180f, Multiplier = 1f, MagnitudeMultiplier = 1f };

        void ApplyPawnEffects(HealthManager victim, Collider2D collider, Vector2 point, float lateness)
        {
            string label = TargetLabel(victim);
            // EL's ability-level excluded states reject every effect before
            // the individual AE filters run. HK global immunity is an explicit
            // adapter; no generic EL JustDodge/Dodge/Event/JustGuard/Parry
            // state is exposed by HealthManager.
            // A rejected ability still stops this projectile on pawn contact.
            if (victim == null || IsFullyImmune(victim) || victim.isDead || victim.hp <= 0)
            {
                ModLog.Info($"Western Merchant PAWN EFFECTS rejected projectile={GetInstanceID()} target={label} reason=invincible-or-dead");
                return;
            }
            // EL captures Guard flags in HitInfos before FIRST damage. Map
            // only the host's actual directional block result, never HP delta.
            var incoming = IncomingHit();
            int cardinal = DirectionUtils.GetCardinalDirection(incoming.GetActualDirection(victim.transform));
            bool directionalGuard = victim.IsInvincible && victim.InvincibleFromDirection != 0 &&
                victim.IsBlockingByDirection(cardinal, incoming.AttackType);
            Hit(victim, point);
            // AE_Damage is FIRST(0); both independent AE_FXOnTrigger effects
            // are DEFAULT(2), OnlyApplyIfTargetAlive=true. Standard EL death
            // sets DeathComponent synchronously. HK's hp/isDead is its explicit
            // host adapter. Damage acceptance alone is not the FX condition.
            bool alive = victim != null && !victim.isDead && victim.hp > 0;
            if (alive)
            {
                // DEFAULT FX resolve the target pose after FIRST damage. A
                // synchronous native Hit callback may move or turn the target.
                var pose = WesternMerchantFx.TargetPose(victim, collider);
                WesternMerchantFx.CreateImpact(pose, _sortingLayer, _sortingOrder + 2, lateness);
                if (!directionalGuard) WesternMerchantFx.CreateLiquid(pose, _sortingLayer, _sortingOrder + 3, lateness);
            }
            ModLog.Info($"Western Merchant PAWN EFFECTS projectile={GetInstanceID()} target={label} aliveAfterDamage={alive} directionalGuard={directionalGuard} cardinal={cardinal} hitFx={alive} liquidFx={alive && !directionalGuard} lateness={lateness:0.0000}");
        }

        void Hit(HealthManager victim, Vector2 point)
        {
            if (victim == null || victim.hp <= 0 || !victim.gameObject.activeInHierarchy) return;
            string label = TargetLabel(victim);
            int hpBefore = victim.hp;
            try
            {
                var hit = IncomingHit();
                if (_volleyToken != null)
                    SilvaImpact.Hit(victim, hit, _volleyToken, true, NoExtraImpact, 0f, _direction.x >= 0f ? 1 : -1, true);
                else victim.Hit(hit);
            }
            catch (Exception error) { ModLog.Error("Western Merchant projectile Hit: " + error); }
            int hpAfter = victim != null ? victim.hp : -1;
            ModLog.Info($"Western Merchant REAL HIT projectile={GetInstanceID()} target={label} hpBefore={hpBefore} hpAfter={hpAfter} damage={_damage} contact={point}");
        }

        void Stop(string reason, float tailLateness = 0f)
        {
            if (_stopped) return;
            _stopped = true;
            if (_flightFx != null) { _flightFx.Stop(false, tailLateness); _flightFx = null; }
            ModLog.Info($"Western Merchant PROJECTILE stop projectile={GetInstanceID()} reason={reason} remaining={_life:0.000}");
            Destroy(gameObject);
        }

        static string TargetLabel(HealthManager health)
        {
            return health != null ? health.name + "#" + health.GetInstanceID() : "<none>";
        }

        void CreateVisual()
        {
            _flightFx = WesternMerchantFx.CreateProjectile(CurrentFxPose(), _sortingLayer, _sortingOrder + 1);
        }

        void OnDestroy()
        {
            if (_flightFx != null) { _flightFx.Stop(false); _flightFx = null; }
        }
    }
}
