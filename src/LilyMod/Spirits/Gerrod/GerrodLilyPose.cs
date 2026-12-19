using System;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod
{
    public partial class LilyActor
    {
        readonly Dictionary<string,Spine.Animation> gerrodLilyClips=new Dictionary<string,Spine.Animation>();
        Spine.Skeleton gerrodMotionPose;
        Spine.Animation ResolveGerrodPose(string bare)
        {
            if(_data==null)return null;
            if(!gerrodLilyClips.TryGetValue(bare,out var clip)){
                clip=_data.FindAnimation("ATTACKS/s5050/"+bare);gerrodLilyClips.Add(bare,clip);
                if(clip==null)ModLog.Warn("Missing Gerrod Lily pose: "+bare);
            }
            return clip;
        }
        internal float GerrodPoseDuration(string bare)=>ResolveGerrodPose(bare)?.Duration??0;
        internal void BeginGerrodPose(GerrodAttack attack,int facing)
        {
            var clip=ResolveGerrodPose(attack.LilyClip);if(clip==null||_state==null)return;
            // Keep the outgoing entry so its local bone transforms mix into this
            // segment. Shipping TrackEntry reports .1 even when entry BlendIn=0.
            var track=_state.SetAnimation(0,clip,false);
            track.AnimationStart=attack.LilyStart;track.AnimationEnd=clip.Duration;
            track.MixDuration=GerrodData.LilyBlendSeconds;track.MixTime=0;track.TrackTime=0;
            _curAnim=clip.Name;_curLoop=false;_faceSign=-facing;
        }
        internal void SampleGerrodPose(GerrodAttack attack,float age,int facing)
        {
            var clip=ResolveGerrodPose(attack.LilyClip);if(clip==null||_state==null)return;
            var track=_state.GetCurrent(0);
            if(track==null||track.Animation!=clip){BeginGerrodPose(attack,facing);track=_state.GetCurrent(0);}
            _curAnim=clip.Name;_curLoop=false;_faceSign=-facing;
            _skeleton.SetToSetupPose();track.TrackTime=Mathf.Min(clip.Duration-attack.LilyStart,Mathf.Max(0,age));
            track.MixTime=Mathf.Min(GerrodData.LilyBlendSeconds,Mathf.Max(0,age));
        }
        internal Vector2 GerrodRootAt(GerrodAttack attack,float age,int facing)
        {
            var clip=ResolveGerrodPose(attack.LilyClip);if(clip==null)return Vector2.zero;
            if(gerrodMotionPose==null)gerrodMotionPose=new Spine.Skeleton(_data);
            gerrodMotionPose.SetToSetupPose();
            clip.Apply(gerrodMotionPose,0,Mathf.Min(clip.Duration,attack.LilyStart+Mathf.Max(0,age)),false,null,1,Spine.MixBlend.Setup,Spine.MixDirection.In);
            var root=gerrodMotionPose.FindBone("root");
            // Ch_ctl is a body pose, not the horizontal extracted root.
            // Native extraction uses raw animation translation at renderer .2;
            // skeleton DefaultScale=1.196 affects the body pose, not locomotion.
            return root==null?Vector2.zero:new Vector2(-facing*root.X,root.Y)*(SpiritSkeletonUnit*GerrodData.SkeletonRatio);
        }
    }
}
