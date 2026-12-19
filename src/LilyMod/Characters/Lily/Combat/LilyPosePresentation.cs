using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        LilyGroundMotion groundMotion;LilyRestMotion restMotion;
        bool poseSampleActive,poseRestart,restExitRequested;float poseTime,seatWeight,poseMix;
        int groundRevision=-1,restRevision=-1;
        bool presentationWasRecoiling;string damageRecoveryClip;
        bool CanFinishRestPose=>restMotion!=null&&restMotion.Active&&!restMotion.Complete&&PlayerData.instance!=null&&!PlayerData.instance.atBench&&CS("onGround")&&Mathf.Abs(MoveInput())<.05f;
        bool RestPoseRequested=>IsSitting()||_curClip=="Get Off"||restExitRequested||CanFinishRestPose;
        float SourceDuration(string name){var animation=_data.FindAnimation(name);return animation!=null?animation.Duration:0;}
        void ApplyMotionChoice(LilyMotionPose pose,bool rest,ref string want,ref bool loop,ref float speed)
        {
            int previous=rest?restRevision:groundRevision;
            poseRestart=previous!=pose.Revision;poseSampleActive=true;poseTime=pose.Time;
            var old=_state.GetCurrent(0);string from=old!=null?old.Animation.Name:"";
            bool authored=rest||!pose.Loop||from=="locomotion/run_stop"||from=="locomotion/run_turn"||from=="locomotion/idle_turn"||from=="locomotion/landing"||from.StartsWith("ACTION/lookup_")||from.StartsWith("ACTION/look_down_");
            poseMix=authored?0f:.10f;
            if(rest){restRevision=pose.Revision;seatWeight=pose.SeatWeight;}else groundRevision=pose.Revision;
            want=pose.Animation;loop=pose.Loop;speed=1;
        }
        bool SelectRestPose(ref string want,ref bool loop,ref float speed)
        {
            if(restMotion==null)restMotion=new LilyRestMotion(SourceDuration);
            string host=_curClip??"";
            bool seated=IsSitting();
            if(!seated&&host!="Get Off"&&!restExitRequested&&!CanFinishRestPose)
            {restMotion.Reset();restRevision=-1;seatWeight=0;return false;}
            LilyRestIntent intent=LilyRestMotion.FromHostClip(host,restExitRequested||!seated);
            ApplyMotionChoice(restMotion.Tick(intent,Time.deltaTime),true,ref want,ref loop,ref speed);
            return true;
        }
        internal void BeginRestDeparture(){restExitRequested=true;}
        internal bool RestDepartureReady=>restMotion!=null&&restMotion.Complete;
        internal bool RestArrivalReady=>seatWeight>=.999f&&(_curAnim=="rest/rest_loop"||_curAnim=="rest/rest_sleep_loop"||_curAnim=="rest/rest_lookup_loop"||_curAnim=="rest/rest_loop_relax1");
        internal void FinishRestDeparture(){restExitRequested=false;}
        void SelectGroundPose(bool landed,ref string want,ref bool loop,ref float speed)
        {
            if(groundMotion==null)groundMotion=new LilyGroundMotion(SourceDuration);
            ApplyMotionChoice(groundMotion.Tick(want,Time.deltaTime,FacingRight()?1:-1,landed),false,ref want,ref loop,ref speed);
        }
        void SyncPresentationPose()
        {
            if(poseSampleActive){var track=_state.GetCurrent(0);if(track!=null)track.TrackTime=poseTime;}
            float restOffset=SitLift+LilyPlugin.SitYOffset-(244.9f-_footDelta)*UnitsPerSkeleton*_scale;
            var position=transform.localPosition;
            position.y=HeroFootOffsetY+LilyPlugin.YOffset+restOffset*seatWeight+WallGrabDropOffset();
            transform.localPosition=position;
        }
        void InterruptPresentation()
        {
            doorExitSelected=false;
            groundMotion?.Reset();restMotion?.Reset();groundRevision=restRevision=-1;
            poseSampleActive=poseRestart=false;seatWeight=0;restExitRequested=false;
        }
        void UpdateDamageRecovery(bool recoiling,bool airborne,bool interrupt)
        {
            if(recoiling)_damageTimer=0;
            else if(presentationWasRecoiling)
            {
                damageRecoveryClip=airborne?"REACTION/damage_air_end":"REACTION/damage_end";
                _damageTimer=SourceDuration(damageRecoveryClip);
            }
            presentationWasRecoiling=recoiling;
            if(interrupt)_damageTimer=0;
        }
    }
}
