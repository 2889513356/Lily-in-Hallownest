using UnityEngine;

namespace LilyMod
{
    // CACSummonEntry_s5020_LV3_Ground_Fowerd_{Charge_,}01/02. Only Lily's
    // presentation/ground motion differ. The summoned spirit and hitboxes are shared.
    internal static class SilvaForward
    {
        const string Start = "ATTACKS/attack_SP/attack_SP_start";
        const string Hold = "ATTACKS/attack_SP/attack_SP_loop";
        const float StartTime = .3f, SourceVelocity = 300f;
        static readonly RaycastHit2D[] terrainHits = new RaycastHit2D[16];
        static ContactFilter2D Terrain {
            get { var filter=new ContactFilter2D(); filter.SetLayerMask(1<<8); filter.useTriggers=false; return filter; }
        }

        internal static bool Select(bool airborne,bool down,bool left,bool right)
            => !airborne && !down && left != right;

        internal static void SampleLily(LilyActor lily,bool charging,SilvaChainStep step,float localAge)
        {
            if(lily==null) return;
            if(!charging) { lily.SampleSilvaPose(step==SilvaChainStep.A?"ATTACKS/attack_DEFAULT_A":"ATTACKS/attack_DEFAULT_B",false,localAge); return; }
            float t=StartTime+Mathf.Max(0,localAge), duration=lily.SilvaPoseDuration(Start);
            if(t<duration) lily.SampleSilvaPose(Start,false,t);
            else lily.SampleSilvaPose(Hold,true,t-duration);
        }

        // Curve_CA_EaseIn_A: normalized cubic Hermite keys (t=0,v=1) and (t=1,v=0).
        // The actual source tangents matter here: this is NOT a generic smooth-step.
        const float M0=-.005083097f, M1=-3.2597826f;
        static float Curve(float u)=>1f + u*(M0+u*(-3f-2f*M0-M1+u*(2f+M0+M1)));
        static float Integral(float u)=>u*(1f+u*(M0*.5f+u*((-3f-2f*M0-M1)/3f+u*(2f+M0+M1)*.25f)));

        // With no dt, returns instantaneous velocity. Physics calls supply the fixed step:
        // integrate this interval, including a partial final step, to preserve travel at any tick rate.
        internal static float MoveVelocityAt(bool charging,float localAge,float face,float unit,Collider2D hero=null,float fixedDelta=0f)
        {
            float duration=charging?.12f:.10f;
            if(!(localAge>=0f && localAge<duration) || !(unit>0f) || float.IsInfinity(unit) || face==0 || float.IsNaN(face)) return 0f;
            float sign=face>0?1f:-1f, u=localAge/duration;
            if(!(fixedDelta>0f) || float.IsInfinity(fixedDelta))return sign*SourceVelocity*unit*Curve(u);
            float until=Mathf.Min(1f,(localAge+fixedDelta)/duration);
            float distance=SourceVelocity*unit*duration*(Integral(until)-Integral(u));
            if(hero!=null && hero.enabled && distance>0f) distance=ClampTravel(hero,sign,distance);
            return sign*distance/fixedDelta;
        }

        static float ClampTravel(Collider2D hero,float sign,float distance)
        {
            var filter=Terrain; var dir=new Vector2(sign,0f);
            float skin=Mathf.Max(.005f,Physics2D.defaultContactOffset);
            // A shape sweep, rather than a ray from Lily's center, catches low walls as well.
            int n=hero.Cast(dir,filter,terrainHits,distance+skin);
            for(int i=0;i<n;i++){
                var hit=terrainHits[i]; if(hit.collider==null || hit.normal.x*sign>-.65f || hit.normal.y>.55f) continue;
                if(hit.distance<=.0001f && hit.collider.bounds.max.y<=hero.bounds.min.y+skin)continue;
                distance=Mathf.Min(distance,Mathf.Max(0f,hit.distance-skin));
            }
            if(distance<=0f)return 0f;
            // A support ray at the destination forefoot enforces native bCanWalkOffLedges=false.
            // Start inside the leading edge to avoid collider seams. Do not alter vertical velocity.
            var box=hero.bounds;
            float lead=Mathf.Max(0f,box.extents.x-Mathf.Max(skin*3f,box.extents.x*.18f));
            float x=box.center.x+sign*lead,y=box.min.y;
            float tolerance=Mathf.Clamp(box.extents.y*.17f,.08f,.24f);
            if(Supported(x+sign*distance,y,tolerance,filter))return distance;
            if(!Supported(x,y,tolerance,filter))return 0f;
            float lo=0,hi=distance;for(int i=0;i<6;i++){
                float mid=(lo+hi)*.5f;if(Supported(x+sign*mid,y,tolerance,filter))lo=mid;else hi=mid;
            }
            return lo;
        }
        static bool Supported(float x,float y,float tol,ContactFilter2D filter)
        {
            int n=Physics2D.Raycast(new Vector2(x,y+tol),Vector2.down,filter,terrainHits,2f*tol);
            for(int i=0;i<n;i++)if(terrainHits[i].collider!=null && terrainHits[i].normal.y>=.55f)return true;
            return false;
        }
    }
}
