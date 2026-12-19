using UnityEngine;

namespace LilyMod
{
    internal static class KnightGroundMotion
    {
        static readonly RaycastHit2D[] hits = new RaycastHit2D[32];
        static ContactFilter2D Terrain
        {
            get { var f = new ContactFilter2D(); f.SetLayerMask(1 << 8); f.useTriggers = false; return f; }
        }
        const float M0 = -.005083097f, M1 = -3.2597826f;
        static float Integral(float u) => u * (1f + u * (M0 * .5f +
            u * ((-3f - 2f * M0 - M1) / 3f + u * (2f + M0 + M1) * .25f)));

        internal static float Velocity(int step, float age, float face, float unit, Collider2D hero, float dt)
        {
            float start = KnightCombatData.GetMoveStart(false, true, step);
            float duration = KnightCombatData.GetMoveDuration(false, true, step);
            if (dt <= 0f || duration <= 0f || age + dt <= start || age >= start + duration) return 0f;
            float lo = Mathf.Clamp01((age - start) / duration);
            float hi = Mathf.Clamp01((age + dt - start) / duration);
            float distance = KnightCombatData.GetMoveSpeed(false, true, step) * unit * duration * (Integral(hi) - Integral(lo));
            return ClampTravel(hero, face, distance) * face / dt;
        }

        // Sweep the whole hero, rather than teleporting its center. The destination
        // forefoot must retain support: authored attack movement cannot walk off ledges.
        internal static float ClampTravel(Collider2D hero, float face, float distance)
        {
            if (hero == null || !hero.enabled || distance <= 0f) return Mathf.Max(0f, distance);
            var filter = Terrain; float skin = Mathf.Max(.005f, Physics2D.defaultContactOffset);
            int n = hero.Cast(new Vector2(face, 0f), filter, hits, distance + skin);
            for (int i = 0; i < n; i++)
            {
                var hit = hits[i];
                if (hit.collider == null || hit.normal.x * face > -.65f || hit.normal.y > .55f) continue;
                if (hit.distance <= .0001f && hit.collider.bounds.max.y <= hero.bounds.min.y + skin) continue;
                distance = Mathf.Min(distance, Mathf.Max(0f, hit.distance - skin));
            }
            if (distance <= 0f) return 0f;
            var box = hero.bounds;
            float lead = Mathf.Max(0f, box.extents.x - Mathf.Max(skin * 3f, box.extents.x * .18f));
            float x = box.center.x + face * lead, y = box.min.y;
            float tolerance = Mathf.Clamp(box.extents.y * .17f, .08f, .24f);
            if (Supported(x + face * distance, y, tolerance, filter)) return distance;
            if (!Supported(x, y, tolerance, filter)) return 0f;
            float lo = 0f, hi = distance;
            for (int i = 0; i < 8; i++)
            { float mid = (lo + hi) * .5f; if (Supported(x + face * mid, y, tolerance, filter)) lo = mid; else hi = mid; }
            return lo;
        }
        static bool Supported(float x, float y, float tolerance, ContactFilter2D filter)
        {
            int n = Physics2D.Raycast(new Vector2(x, y + tolerance), Vector2.down, filter, hits, 2f * tolerance);
            for (int i = 0; i < n; i++) if (hits[i].collider != null && hits[i].normal.y >= .55f) return true;
            return false;
        }
    }
}
