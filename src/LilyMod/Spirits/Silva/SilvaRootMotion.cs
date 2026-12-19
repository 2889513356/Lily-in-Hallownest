using System;
using System.Collections.Generic;

namespace LilyMod
{
    // Native Spine substitutes root/root_y translate timelines with delta extraction.
    // This sampler supplies the logical actor offset while the renderer retains raw root.
    internal sealed class SilvaRootMotion
    {
        readonly Spine.Skeleton pose;
        readonly Spine.Bone root,vertical;
        readonly Dictionary<string,SilvaVec3> baselines=new Dictionary<string,SilvaVec3>();
        internal SilvaRootMotion(Spine.SkeletonData data){pose=new Spine.Skeleton(data);root=pose.FindBone("root");vertical=pose.FindBone("root_y")??root;}
        SilvaVec3 Position(Spine.Animation clip,float time){pose.SetToSetupPose();clip.Apply(pose,0f,time,false,null,1f,Spine.MixBlend.Setup,Spine.MixDirection.In);
            return new SilvaVec3(root!=null?root.X:0f,0f,vertical!=null?vertical.Y:0f);}
        internal SilvaVec3 Sample(Spine.Animation clip,float time){
            if(clip==null || float.IsNaN(time) || float.IsInfinity(time))return SilvaVec3.Zero;
            if(!baselines.TryGetValue(clip.Name,out var start)){start=Position(clip,0f);baselines.Add(clip.Name,start);}
            var current=Position(clip,Math.Min(Math.Max(0f,time),clip.Duration));
            return new SilvaVec3(current.X-start.X,0f,current.Z-start.Z);
        }
    }
}
