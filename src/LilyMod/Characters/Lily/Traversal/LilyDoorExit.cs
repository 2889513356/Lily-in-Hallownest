using System;
using System.Reflection;
using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        bool doorExitSelected,doorPoseApplied,doorClockResolved;
        float doorExitProgress;
        PropertyInfo doorClipTime;
        FieldInfo doorClipFrames,doorClipFps;

        // HK's door emergence has no dedicated EL clip. Compose a short source
        // walk with source idle; only the native animator owns its time/finish.
        bool SelectDoorExitPose(ref string want,ref bool loop,ref float speed)
        {
            if(_curClip!="Exit Door To Idle"||!CS("transitioning")||CS("hazardDeath")||CS("hazardRespawning")||
                CS("dashing")||CS("shadowDashing")||CS("backDashing")||WallGrabbing||HealingActive||
                _animator==null||_piCurrentClip==null)return false;
            if(!doorClockResolved)
            {
                doorClockResolved=true;
                doorClipTime=_animator.GetType().GetProperty("ClipTimeSeconds");
                var type=_piCurrentClip.PropertyType;
                doorClipFrames=type.GetField("frames");doorClipFps=type.GetField("fps");
            }
            if(doorClipTime==null||doorClipFrames==null||doorClipFps==null)return false;
            try
            {
                var clip=_piCurrentClip.GetValue(_animator,null);
                var frames=doorClipFrames.GetValue(clip) as Array;
                float fps=Convert.ToSingle(doorClipFps.GetValue(clip));
                float time=Convert.ToSingle(doorClipTime.GetValue(_animator,null));
                if(frames==null||frames.Length<2||fps<=0||float.IsNaN(time)||float.IsInfinity(time))return false;
                // The last displayed frame is already the settled pose, before
                // the native coroutine returns control at frames.Length / fps.
                doorExitProgress=Mathf.Clamp01(time/((frames.Length-1)/fps));
            }
            catch{return false;}
            doorExitSelected=true;_wasAirborne=false;_landTimer=0;
            want="locomotion/walk";loop=false;speed=1;
            poseSampleActive=true;poseTime=SourceDuration(want)*.5f*Mathf.Clamp01(doorExitProgress/.65f);
            poseRestart=!doorPoseApplied;poseMix=0;
            return true;
        }

        void RestoreDoorExitBasePose()
        {
            if(doorPoseApplied)_skeleton.SetToSetupPose();
            doorPoseApplied=false;
        }
        void ApplyDoorExitPose()
        {
            if(!doorExitSelected)return;
            var idle=_data.FindAnimation("locomotion/idle");
            float blend=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.55f,.9f,doorExitProgress));
            if(idle!=null&&blend>0)idle.Apply(_skeleton,0,0,true,null,blend,Spine.MixBlend.Replace,Spine.MixDirection.In);
            doorPoseApplied=true;
        }
    }
}
