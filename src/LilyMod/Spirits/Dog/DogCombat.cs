using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;
using DogScenes = UnityEngine.SceneManagement.SceneManager;

namespace LilyMod
{
    internal static class DogData
    {
        internal const string Id = "s2082", Name = "城堡里的姑娘";
        // The source selects AttackCount. Its MaxCastCount=50 is a different mode.
        internal const int Uses = 60;
        internal const float Cooldown = .5f;
        internal static string Root => Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "skin", "spirits", Id);
    }

    [DefaultExecutionOrder(80)]
    internal sealed class DogCombat : MonoBehaviour
    {
        SourceSpiritActor actor;
        NewSpiritNotifies effects;
        LilyActor owner;
        MeshRenderer reference;
        JArray entries;
        readonly HashSet<int>[] seen = { new HashSet<int>(), new HashSet<int>(), new HashSet<int>() };
        readonly List<Collider2D> contacts = new List<Collider2D>();
        readonly List<RaycastHit2D> terrain = new List<RaycastHit2D>();
        ContactFilter2D groundFilter, enemyFilter;
        Func<int> remaining;
        Action consume;
        Vector3 foot, previousRoot;
        float unit, age, phaseAge, scanAt, verticalSpeed;
        int face, scene;
        bool active, grounded, suspended, pendingAttack, wallTurn;
        string phase = "idle";
        HealthManager target;
        object attackToken;
        static readonly SilvaImpactData NativeImpact = new SilvaImpactData(
            SilvaVec3.Zero, SilvaVec3.Zero, SilvaVec3.Zero, 0, 0, 0, 0, 0, 0, 0, 0, 0);

        internal bool Busy => active;
        internal bool Grounded => grounded;
        internal bool Attacking => active && phase == "attack_A_Lv3";
        internal Vector3 Foot => foot;
        internal float Age => age;
        internal float PhaseAge => phaseAge;
        internal string Phase => phase;
        internal SourceSpiritActor Actor => actor;
        internal int AttackCount { get; private set; }
        internal int SuccessfulHits { get; private set; }
        internal int Turns { get; private set; }
        internal int Landings { get; private set; }
        internal int WallBlocks { get; private set; }
        internal int LedgeBlocks { get; private set; }
        internal int EffectCues { get; private set; }
        internal int SoundCues { get; private set; }
        internal readonly int[] WindowHits = new int[3];

        internal void Warm()
        {
            if (actor != null) return;
            actor = SourceSpiritActor.Create(gameObject, DogData.Id, "s2082_dog", "s2082_Dog", 1);
            entries = (JArray)JObject.Parse(File.ReadAllText(Path.Combine(DogData.Root, "actions.json")))["attack"]["AbilityTimeline"]["Entries"];
            effects = new NewSpiritNotifies(Path.Combine(DogData.Root, "notifies.json"));
            NewSpiritCascade.MaterialResolver = NewSpiritMaterial.Get;
            NewSpiritCascade.WarmRenderResources(); NewSpiritAudio.Warm();
            SilvaImpact.Warm();
            groundFilter = new ContactFilter2D(); groundFilter.SetLayerMask(1 << 8); groundFilter.useTriggers = false;
            enemyFilter = new ContactFilter2D(); enemyFilter.SetLayerMask(1 << 11); enemyFilter.useTriggers = true;
        }

        internal void BindAttackBudget(Func<int> stock, Action onAttack) { remaining = stock; consume = onAttack; }

        internal bool Toggle(LilyActor lily)
        {
            Warm();
            if (active) { RequestSoftDisappear("manual"); return true; }
            if (lily == null || !actor.Ready || lily.SpiritUnavailable || lily.AtRest || remaining == null || remaining() <= 0) return false;
            owner = lily; reference = lily.GetComponentInChildren<MeshRenderer>();
            unit = lily.SpiritSkeletonUnit / (.2f * 1.196f);
            face = lily.SpiritFacing < 0 ? -1 : 1;
            foot = lily.SpiritSkeletonOrigin; verticalSpeed = 0;
            scene = DogScenes.GetActiveScene().handle;
            active = true; suspended = pendingAttack = wallTurn = false;
            age = scanAt = 0; target = null;
            AttackCount = SuccessfulHits = Turns = Landings = WallBlocks = LedgeBlocks = EffectCues = SoundCues = 0;
            Array.Clear(WindowHits, 0, WindowHits.Length);
            grounded = SnapGround(60 * unit);
            Play(grounded ? "run" : "jump_down");
            ModLog.Info("Dog summon source-level=6 attacksLeft=" + remaining());
            return true;
        }

        void Play(string clip)
        {
            effects.Cancel(false);
            phase = clip; phaseAge = 0; previousRoot = Vector3.zero;
            actor.BeginSegment(clip, 0, actor.ClipDuration(clip), 0, true);
            Draw(0); effects.Begin(actor, face, unit); effects.Select(clip, 0, grounded); TickEffects(0);
        }

        void Draw(float t) => actor.Show(phase, Mathf.Min(t, actor.ClipDuration(phase)), false, foot, face, owner.SpiritSkeletonUnit, reference, false);

        void TickEffects(float t)
        {
            int fx = effects.EffectCues, sound = effects.SoundCues;
            effects.Tick(t); EffectCues += effects.EffectCues - fx; SoundCues += effects.SoundCues - sound;
        }

        void LateUpdate()
        {
            if (!active) return;
            var lily = LilyActor.Instance;
            var manager = GameManager.instance;
            if (manager != null && (manager.IsMenuScene() || manager.IsTitleScreenScene())) { CancelCast(); return; }
            if (lily != null && (lily.SpiritSummonDead || lily.AtRest))
            { CancelCast(); return; }
            if (lily != null && lily.SpiritSummonSwimming) { RequestSoftDisappear("swim"); return; }
            if (lily == null || !lily.isActiveAndEnabled || lily.SpiritSummonSuspended || manager == null || !manager.IsGameplayScene())
            { if (!suspended) { effects.Cancel(true); actor.Hide(); } suspended = true; return; }
            int currentScene = DogScenes.GetActiveScene().handle;
            if (suspended || owner != lily || currentScene != scene)
            {
                owner = lily; reference = lily.GetComponentInChildren<MeshRenderer>(); scene = currentScene;
                suspended = false; target = null; pendingAttack = false;
                foot = lily.SpiritSkeletonOrigin; verticalSpeed = 0; grounded = SnapGround(60 * unit);
                Play(grounded ? "run" : "jump_down");
            }
            if (Time.timeScale <= 0) return;
            float left = Mathf.Max(0, Time.deltaTime);
            // Integrate authored attack motion and collision together; a slow frame
            // must not jump across the first two short hit windows.
            while (left > 0 && active)
            {
                float dt = Mathf.Min(left, 1f / 120f); Step(dt); left -= dt;
            }
        }

        void Step(float dt)
        {
            age += dt;
            if (remaining() <= 0 && !Attacking) { RequestSoftDisappear("exhausted"); return; }
            if (!grounded)
            {
                float before = verticalSpeed; verticalSpeed -= 980 * unit * dt;
                Vector2 delta = new Vector2(face * 500 * unit * dt, (before + verticalSpeed) * .5f * dt);
                bool landed = Fall(delta);
                phaseAge += dt; Draw(phaseAge); TickEffects(phaseAge);
                if (landed) { Landings++; grounded = true; verticalSpeed = 0; Play("landing"); }
                return;
            }
            if (phase == "run")
            {
                if (age >= scanAt) { scanAt = age + .2f; target = SelectTarget(); }
                if (TargetInRange(target) && (foot - owner.SpiritSkeletonOrigin).sqrMagnitude <= Mathf.Pow(800 * unit, 2))
                {
                    int desired = target.transform.position.x >= foot.x ? 1 : -1;
                    if (desired != face) { pendingAttack = true; Turn(desired); }
                    else BeginAttack();
                    return;
                }
                if (wallTurn) { wallTurn = false; Turn(-face); return; }
                float ownerDelta = owner.SpiritSkeletonOrigin.x - foot.x;
                if (Mathf.Abs(ownerDelta) > 100 * unit && Mathf.Sign(ownerDelta) != face) { Turn(ownerDelta > 0 ? 1 : -1); return; }
                phaseAge += dt;
                MoveGround(face * 500 * unit * dt, false);
                float duration = actor.ClipDuration("run");
                if (phaseAge >= duration) { Play("run"); return; }
                Draw(phaseAge); TickEffects(phaseAge);
                return;
            }
            float beforeAge = phaseAge;
            phaseAge = Mathf.Min(phaseAge + dt, actor.ClipDuration(phase));
            Draw(phaseAge);
            Vector3 root = actor.RootDisplacement;
            MoveGround(root.x - previousRoot.x, true); previousRoot = root;
            Draw(phaseAge); TickEffects(phaseAge);
            if (Attacking) HitWindows(beforeAge, phaseAge);
            if (phaseAge >= actor.ClipDuration(phase))
            {
                bool attackNext = phase == "run_turn" && pendingAttack;
                pendingAttack = false;
                if (attackNext && remaining() > 0 && TargetInRange(target)) BeginAttack();
                else if (remaining() <= 0) RequestSoftDisappear("exhausted");
                else Play("run");
            }
        }

        void Turn(int direction) { face = direction; Turns++; wallTurn = false; Play("run_turn"); }
        void BeginAttack()
        {
            if (remaining() <= 0) return;
            SilvaImpact.Forget(attackToken); attackToken = new object();
            foreach (var window in seen) window.Clear();
            AttackCount++; consume(); SpiritSceneContacts.BeginAttack(this); Play("attack_A_Lv3");
            ModLog.Info("Dog attack cycle=" + AttackCount + " remaining=" + remaining());
        }

        HealthManager SelectTarget()
        {
            contacts.Clear(); Physics2D.OverlapCircle(foot, 350 * unit, enemyFilter, contacts);
            return contacts.Select(EleineBolt.ResolveDamageTarget).Where(TargetInRange).Distinct()
                .OrderBy(e => (e.transform.position - foot).sqrMagnitude).FirstOrDefault();
        }
        bool TargetInRange(HealthManager e)
        {
            if (e == null || !e.isActiveAndEnabled || e.isDead || e.IsInvincible || (e.transform.position - foot).sqrMagnitude > Mathf.Pow(350 * unit, 2)) return false;
            return !Blocked((Vector2)foot + Vector2.up * 50 * unit, e.transform.position);
        }
        bool Blocked(Vector2 from, Vector2 to)
        {
            terrain.Clear(); Physics2D.Linecast(from, to, groundFilter, terrain);
            return terrain.Any(h => h.collider != null);
        }

        bool SnapGround(float drop)
        {
            terrain.Clear(); Physics2D.Raycast((Vector2)foot + Vector2.up * 30 * unit, Vector2.down, groundFilter, terrain, drop + 30 * unit);
            var hit = terrain.Where(h => h.collider != null && h.normal.y > .35f).OrderBy(h => h.distance).FirstOrDefault();
            if (hit.collider == null) return false;
            foot.y = hit.point.y + .002f; return true;
        }

        void MoveGround(float dx, bool ledgeGuard)
        {
            if (Mathf.Abs(dx) < .000001f) return;
            float radius = 50 * unit, direction = Mathf.Sign(dx), distance = Mathf.Abs(dx);
            terrain.Clear(); Physics2D.CircleCast((Vector2)foot + Vector2.up * (radius + .003f), radius * .98f, Vector2.right * direction, groundFilter, terrain, distance);
            var hit = terrain.Where(h => h.collider != null && h.normal.x * direction < -.2f).OrderBy(h => h.distance).FirstOrDefault();
            if (hit.collider != null) { distance = Mathf.Max(0, hit.distance - .003f); wallTurn = true; WallBlocks++; }
            Vector3 old = foot; foot.x += direction * distance;
            if (!SnapGround(60 * unit))
            {
                if (ledgeGuard) { foot = old; LedgeBlocks++; wallTurn = true; }
                else { grounded = false; verticalSpeed = 0; Play("jump_down"); }
            }
        }

        bool Fall(Vector2 delta)
        {
            float radius = 50 * unit, distance = delta.magnitude;
            if (distance <= 0) return false;
            terrain.Clear(); Physics2D.CircleCast((Vector2)foot + Vector2.up * (radius + .003f), radius * .98f, delta / distance, groundFilter, terrain, distance);
            var hit = terrain.Where(h => h.collider != null && Vector2.Dot(h.normal, delta) < 0).OrderBy(h => h.distance).FirstOrDefault();
            if (hit.collider == null) { foot += (Vector3)delta; return false; }
            foot += (Vector3)(delta / distance * Mathf.Max(0, hit.distance - .003f));
            if (delta.y < 0 && hit.normal.y > .35f) { foot.y = hit.point.y + .002f; return true; }
            face = -face; WallBlocks++;
            if (delta.y < 0) foot.y += delta.y;
            return SnapGround(5 * unit);
        }

        void HitWindows(float fromTime, float toTime)
        {
            for (int i = 0; i < entries.Count; i++)
            {
                var entry = entries[i]; if (toTime < (float)entry["From"] || fromTime > (float)entry["To"]) continue;
                var spec = entry["AbilityDescription"]; var p = spec["Offset"]["Translation"]; var scale = spec["Offset"]["Scale3D"];
                Vector2 from = foot + Vector3.up * 50 * unit;
                Vector2 center = foot + new Vector3(face * (float)p["X"], (float)p["Z"], 0) * unit;
                Vector2 size = new Vector2((float)scale["X"], (float)scale["Z"]) * 100 * unit;
                SpiritSceneContacts.ContactArea(this, center, size, 0, from);
                contacts.Clear(); Physics2D.OverlapBox(center, size, 0, enemyFilter, contacts);
                foreach (var c in contacts)
                {
                    var enemy = EleineBolt.ResolveDamageTarget(c);
                    if (enemy == null || enemy.isDead || enemy.IsInvincible || seen[i].Contains(enemy.GetInstanceID()) || Blocked(from, c.ClosestPoint(from))) continue;
                    seen[i].Add(enemy.GetInstanceID()); int hp = enemy.hp;
                    string sound = GerrodImpactAudio.TargetKey(enemy);
                    int damage = SpiritDamage.LevelSixHit((float)spec["AbilityParameters"]["DamageRate"]);
                    // The three source abilities may overlap. Only this attack's
                    // previous successful hit can bypass its own host evasion gate.
                    // Interleaved external hits retain the native gate.
                    SilvaImpact.Hit(enemy, new HitInstance { Source = actor.BodyRenderer.gameObject, AttackType = AttackTypes.Spell, DamageDealt = damage, Direction = c.bounds.center.x > foot.x ? 0 : 180, Multiplier = 1, MagnitudeMultiplier = 1 }, attackToken, true, NativeImpact, 0, face);
                    if (enemy == null || enemy.hp < hp) { SuccessfulHits++; WindowHits[i]++; PlayerData.instance.AddMPCharge(5); GerrodImpactAudio.Success(sound, true); }
                }
            }
        }

        internal void RequestSoftDisappear(string reason) { End(true); ModLog.Info("Dog recalled " + reason); }
        internal void CancelCast() => End(false);
        void End(bool natural)
        {
            SilvaImpact.Forget(attackToken); attackToken = null;
            active = suspended = pendingAttack = false; target = null;
            effects?.Cancel(!natural); actor?.Hide(natural);
            if (!natural && actor != null) OriginalSpiritReturnPose.Clear(actor.BodyRenderer);
        }
        void OnDisable() => CancelCast();
        void OnDestroy() => CancelCast();
    }
}
