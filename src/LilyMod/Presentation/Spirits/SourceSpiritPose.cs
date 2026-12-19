using System;
using System.Collections.Generic;
namespace LilyMod
{
    // Root extraction uses the beginning of the FULL clip, even when the action skips
    // its introduction. Pose has neutral root translations; RootX/Y carry the delta once.
    internal sealed class SourceSpiritPose
    {
        internal readonly Spine.Skeleton Skeleton;
        readonly Spine.Bone horizontal,vertical;
        readonly Dictionary<string,Spine.Animation> clips=new Dictionary<string,Spine.Animation>();
        readonly Dictionary<string,float[]> baseline=new Dictionary<string,float[]>();
        readonly Spine.AnimationState state;
        Spine.TrackEntry entry;float applied;
        internal float RootX {get;private set;}
        internal float RootY {get;private set;}
        internal SourceSpiritPose(Spine.SkeletonData data,string prefix,string[] skins=null)
        {
            Skeleton=new Spine.Skeleton(data);horizontal=Skeleton.FindBone("root");vertical=Skeleton.FindBone("root_y")??horizontal;
            if(horizontal==null)throw new ArgumentException("Source spirit requires a root bone");
            var skin=data.FindSkin(prefix.TrimEnd('/'));if(skin==null)throw new ArgumentException("Gerrod skin missing");
            if(skins!=null){var combined=new Spine.Skin("source-default-skins");foreach(var n in skins){var part=data.FindSkin(n);if(part!=null)combined.AddSkin(part);else ModLog.Warn("Source default skin absent in cooked skeleton: "+n);}skin=combined;}
            Skeleton.SetSkin(skin);
            state=new Spine.AnimationState(new Spine.AnimationStateData(data));
            foreach(var clip in data.Animations)if(clip.Name.StartsWith(prefix,StringComparison.Ordinal)){
                string name=clip.Name.Substring(prefix.Length);clips.Add(name,clip);
                Skeleton.SetToSetupPose();clip.Apply(Skeleton,0,0,false,null,1,Spine.MixBlend.Setup,Spine.MixDirection.In);
                baseline.Add(name,new[]{horizontal.X,vertical.Y});
            }
        }

        internal void Begin(string name,float start,float end,float blend,bool reset)
        {
            if(reset){state.ClearTracks();Skeleton.SetToSetupPose();entry=null;}
            entry=state.SetAnimation(0,clips[name],false);
            entry.AnimationStart=start;entry.AnimationEnd=end;entry.MixDuration=reset?0:blend;
            entry.TrackTime=0;applied=start;
        }
        internal void SampleClip(string name,float time)
        {
            if(float.IsNaN(time)||float.IsInfinity(time))throw new ArgumentOutOfRangeException(nameof(time));
            var clip=clips[name];time=Math.Min(clip.Duration,Math.Max(0,time));
            if(entry==null||entry.Animation!=clip||time<applied-.00001f)Begin(name,0,clip.Duration,0,true);
            state.Update(Math.Max(0,time-applied));state.Apply(Skeleton);applied=time;
            RootX=horizontal.X-baseline[name][0];RootY=vertical.Y-baseline[name][1];
            horizontal.X=0;vertical.Y=0;Skeleton.UpdateWorldTransform();
        }
    }
}
