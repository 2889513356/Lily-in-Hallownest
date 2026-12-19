using System;using System.Collections.Generic;
namespace LilyMod {
 // Sample the original clip at an absolute action time. Rendering and contact
 // queries share the same authored path/deform/rotation, without accumulating
 // a second AnimationState clock through collision substeps.
 internal sealed class GroaPose {
  internal readonly Spine.Skeleton Skeleton;
  readonly Dictionary<string,Spine.Animation> clips=new Dictionary<string,Spine.Animation>();
  internal GroaPose(Spine.SkeletonData data){
   var skin=new Spine.Skin("groa-source");
   foreach(var s in data.Skins)skin.AddSkin(s);
   // Shipping EL's actual ProcMeshSections differ from uniform scaling for
   // region quads: BR/BL/UL use unscaled offsets, UR keeps DefaultScale.
   // Verified against 146472 native vertices in run122, including four actual
   // ground/air casts. Correct only this privately loaded Groa data.
   foreach(var e in skin.GetAttachments())if(e.Attachment is Spine.RegionAttachment region){
    var offsets=region.Offset;
    for(int i=0;i<8;i+=2)if(i!=Spine.RegionAttachment.URX){
     offsets[i]/=GroaData.SourceSkeletonScale;offsets[i+1]/=GroaData.SourceSkeletonScale;
    }
   }
   Skeleton=new Spine.Skeleton(data);Skeleton.SetSkin(skin);
   foreach(var p in GroaData.Profiles){
    var animation=data.FindAnimation(p.Animation);
    if(animation==null)throw new ArgumentException("Missing original Groa clip "+p.Animation);
    clips.Add(p.Animation,animation);
   }
  }
  internal float Duration(string clip)=>clips[clip].Duration;
  internal void Sample(string clip,float seconds){
   if(float.IsNaN(seconds)||float.IsInfinity(seconds))throw new ArgumentOutOfRangeException(nameof(seconds));
   var animation=clips[clip];Skeleton.SetToSetupPose();
   animation.Apply(Skeleton,0,Math.Max(0,Math.Min(seconds,animation.Duration)),false,null,1,Spine.MixBlend.Setup,Spine.MixDirection.In);
   Skeleton.UpdateWorldTransform();
  }
 }
}
