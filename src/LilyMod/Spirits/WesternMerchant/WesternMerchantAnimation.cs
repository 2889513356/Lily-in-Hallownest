using System;

namespace LilyMod
{
    // The EL SkeletonBinary replaces the complete root/root_y translate
    // timelines with RootMotionTimeline. They never write a rendered bone.
    // Only root.X and root_y.Y contribute to the frame's extracted motion.
    internal sealed class WesternMerchantAnimation
    {
        readonly Spine.Skeleton _sample;
        readonly Spine.Bone _root, _rootY;

        internal WesternMerchantAnimation(Spine.SkeletonData data)
        {
            _sample = new Spine.Skeleton(data);
            _root = _sample.FindBone("root"); _rootY = _sample.FindBone("root_y");
        }

        internal void Sample(Spine.Animation animation, float time, out float x, out float y)
        {
            _sample.SetToSetupPose();
            float t = Math.Max(0f, Math.Min(animation.Duration, time));
            animation.Apply(_sample, 0f, t, false, null, 1f, Spine.MixBlend.Setup, Spine.MixDirection.In);
            x = _root != null ? _root.X - _root.Data.X : 0f;
            y = _rootY != null ? _rootY.Y - _rootY.Data.Y : 0f;
        }

        internal void Delta(Spine.Animation animation, float previousTime, float currentTime, out float x, out float y)
        {
            // Crow actions do not loop or mix. The native first sample uses
            // Q(0) as its previous value, rather than a setup-pose jump.
            float ax, ay, bx, by;
            Sample(animation, Math.Max(0f, previousTime), out ax, out ay);
            Sample(animation, currentTime, out bx, out by);
            x = bx - ax; y = by - ay;
        }

        internal static void StripExtractedTranslation(Spine.Skeleton skeleton)
        {
            RestoreTranslation(skeleton.FindBone("root"));
            RestoreTranslation(skeleton.FindBone("root_y"));
        }

        static void RestoreTranslation(Spine.Bone bone)
        {
            if (bone == null) return;
            bone.X = bone.Data.X; bone.Y = bone.Data.Y;
        }
    }
}
