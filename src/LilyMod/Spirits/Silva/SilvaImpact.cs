using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    // Compatibility at the HealthManager boundary. All damage still goes through the game's
    // real Hit path, including boss/invincibility/death checks and native damage reactions.
    internal static class SilvaImpact
    {
        const BindingFlags Fields=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        static readonly FieldInfo Evasion=typeof(HealthManager).GetField("evasionByHitRemaining",Fields);
        static readonly FieldInfo RecoilSpeed=typeof(Recoil).GetField("recoilSpeed",Fields);
        static readonly FieldInfo RecoilSweep=typeof(Recoil).GetField("recoilSweep",Fields);
        static readonly FieldInfo PreventUp=typeof(Recoil).GetField("preventRecoilUp",Fields);
        sealed class Contact {internal HealthManager Target;internal object TrackingToken,LastSuccessfulToken;}
        struct Observation {internal int Hp;internal object Token;}
        static readonly Dictionary<int,Contact> targets=new Dictionary<int,Contact>();
        static readonly List<int> erase=new List<int>();
        static readonly RaycastHit2D[] supports=new RaycastHit2D[8];
        static HealthManager executingTarget;static GameObject executingSource;static object executingToken;
        static bool installed;

        internal static void Warm()
        {
            if(installed)return;
            var hit=typeof(HealthManager).GetMethod("Hit",new[]{typeof(HitInstance)});
            new Harmony("lily.silva.hit-observer").Patch(hit,
                prefix:new HarmonyMethod(typeof(SilvaImpact),nameof(BeforeHit)),
                postfix:new HarmonyMethod(typeof(SilvaImpact),nameof(AfterHit)));
            installed=true;
        }
        // Observation never changes an external hit. A different successful source revokes the
        // permission to bypass the i-frame created by the preceding tick of this Silva release.
        static void BeforeHit(HealthManager __instance,HitInstance __0,out Observation __state)
        {
            __state=new Observation{Hp=__instance.hp,Token=ReferenceEquals(__instance,executingTarget)&&
                __0.Source==executingSource?executingToken:null};
            // An interleaved hit attempt owns the native gate until it expires, even if another
            // mod's Hit patch postpones its hp update until a later event. Fail conservatively.
            if(__state.Token==null && targets.TryGetValue(__instance.GetInstanceID(),out var tracked))tracked.LastSuccessfulToken=null;
        }
        static void AfterHit(HealthManager __instance,Observation __state)
        {
            if(__instance!=null && __instance.hp<__state.Hp && targets.TryGetValue(__instance.GetInstanceID(),out var contact))
                contact.LastSuccessfulToken=__state.Token;
        }
        internal static bool Hit(HealthManager target,HitInstance hit,object token,bool repeats,SilvaImpactData impact,float unit,int face,bool useNativeInvincibility=false)
        {
            // Crow distinguishes full immunity from directional protection and
            // delegates the latter to native Hit, including Spell Vulnerable.
            if(target==null || token==null || (!useNativeInvincibility && target.IsInvincible) || target.isDead)return false;
            int id=target.GetInstanceID(),before=target.hp;
            if(!targets.TryGetValue(id,out var contact) || contact.Target!=target)
                targets[id]=contact=new Contact{Target=target,TrackingToken=token};
            else if(!ReferenceEquals(contact.TrackingToken,token))
                {contact.TrackingToken=token;contact.LastSuccessfulToken=null;}
            float saved=Evasion!=null?(float)Evasion.GetValue(target):0f;
            bool ownRepeat=repeats && ReferenceEquals(contact.LastSuccessfulToken,token) && Evasion!=null;
            var priorTarget=executingTarget;var priorSource=executingSource;var priorToken=executingToken;
            executingTarget=target;executingSource=hit.Source;executingToken=token;
            try
            {
                // A scoped override applies only inside this repeat's synchronous Hit. The first
                // contact and any protection established by another source use the native gate.
                if(ownRepeat)Evasion.SetValue(target,0f);
                target.Hit(hit);
            }
            finally
            {
                executingTarget=priorTarget;executingSource=priorSource;executingToken=priorToken;
                if(ownRepeat && target!=null)Evasion.SetValue(target,Mathf.Max(saved,(float)Evasion.GetValue(target)));
            }
            bool dealt=target==null || target.hp<before;
            if(!dealt)return false;
            if(target!=null){contact.LastSuccessfulToken=token;Launch(target,impact,unit,face);}
            if(impact.HitStopSeconds>0f)
            {
                var gm=GameManager.UnsafeInstance;
                if(gm!=null&&!gm.isPaused){gm.StartCoroutine(gm.FreezeMoment(0f,impact.HitStopSeconds,0f,0f));ModLog.Info($"Silva hitstop seconds={impact.HitStopSeconds:F3}");}
            }
            return true;
        }
        static void Launch(HealthManager target,SilvaImpactData impact,float unit,int face)
        {
            var recoil=target.GetComponent<Recoil>();
            if(recoil==null || !recoil.isActiveAndEnabled || recoil.freezeInPlace || !recoil.IsRecoiling || RecoilSpeed==null || RecoilSweep==null)return;
            var collider=target.GetComponent<Collider2D>();
            if(collider==null)return;
            var box=collider.bounds;float probe=Mathf.Max(.02f,Physics2D.defaultContactOffset*3f);
            var terrain=new ContactFilter2D();terrain.SetLayerMask(1<<8);terrain.useTriggers=false;
            int supportCount=Physics2D.Raycast(new Vector2(box.center.x,box.min.y+probe),Vector2.down,terrain,supports,probe*2f);
            bool grounded=false;for(int i=0;i<supportCount;i++)if(supports[i].collider!=null&&supports[i].normal.y>.5f){grounded=true;break;}
            var source=grounded?impact.LaunchGround:impact.LaunchAir;
            var velocity=new Vector2(face*source.X,source.Z)*unit;
            // Targets which opt out of upward recoil keep that authored restriction. Native
            // frozen/immovable targets also retain their existing policy above.
            if(velocity.y>0 && PreventUp!=null && (bool)PreventUp.GetValue(recoil))velocity.y=0;
            float speed=velocity.magnitude;if(speed<=0)return;
            var sweep=(Sweep)RecoilSweep.GetValue(recoil);
            sweep.Direction=velocity/speed;
            // Keep the native recoil duration, collision sweep, cancellation and actor callbacks.
            // Only this active recoil's direction/speed change; base configuration is untouched.
            RecoilSweep.SetValue(recoil,sweep);RecoilSpeed.SetValue(recoil,speed);
            ModLog.Info($"Silva launch {target.name} grounded={grounded} velocity={velocity}");
        }
        internal static void Forget(object token)
        {
            erase.Clear();foreach(var pair in targets)if(pair.Value.Target==null || ReferenceEquals(pair.Value.TrackingToken,token))erase.Add(pair.Key);
            foreach(int key in erase)targets.Remove(key);
        }
    }
}
