using System;
using System.Collections.Generic;
namespace LilyMod
{
    // Root extraction uses the beginning of the FULL clip, even when the action skips
    // its introduction. Pose has neutral root translations; RootX/Y carry the delta once.
    internal sealed class GerrodPose
    {
        internal readonly Spine.Skeleton Skeleton;
        readonly Spine.Bone horizontal,vertical;
        readonly Dictionary<string,Spine.Animation> clips=new Dictionary<string,Spine.Animation>();
        readonly Dictionary<string,float[]> baseline=new Dictionary<string,float[]>();
        internal float RootX {get;private set;}
        internal float RootY {get;private set;}
        internal GerrodPose(Spine.SkeletonData data)
        {
            Skeleton=new Spine.Skeleton(data);horizontal=Skeleton.FindBone("root");vertical=Skeleton.FindBone("root_y");
            if(horizontal==null||vertical==null)throw new ArgumentException("Gerrod requires root/root_y");
            var skin=data.FindSkin("s5050_Giant");if(skin==null)throw new ArgumentException("Gerrod skin missing");
            Skeleton.SetSkin(skin);
            foreach(var clip in data.Animations)if(clip.Name.StartsWith("s5050_Giant/",StringComparison.Ordinal)){
                string name=clip.Name.Substring("s5050_Giant/".Length);clips.Add(name,clip);
                Skeleton.SetToSetupPose();clip.Apply(Skeleton,0,0,false,null,1,Spine.MixBlend.Setup,Spine.MixDirection.In);
                baseline.Add(name,new[]{horizontal.X,vertical.Y});
            }
            foreach(var p in GerrodData.Attacks)if(!clips.ContainsKey(p.SpiritClip))throw new ArgumentException("Gerrod clip missing: "+p.SpiritClip);
        }
        internal void Sample(GerrodAttack attack,float age) => SampleClip(attack.SpiritClip,attack.SampleTime(age));
        internal void SampleClip(string name,float time)
        {
            if(float.IsNaN(time)||float.IsInfinity(time))throw new ArgumentOutOfRangeException(nameof(time));
            var clip=clips[name];Skeleton.SetToSetupPose();
            clip.Apply(Skeleton,0,Math.Min(clip.Duration,Math.Max(0,time)),false,null,1,Spine.MixBlend.Setup,Spine.MixDirection.In);
            RootX=horizontal.X-baseline[name][0];RootY=vertical.Y-baseline[name][1];
            horizontal.X=0;vertical.Y=0;Skeleton.UpdateWorldTransform();
        }
    }
}
