using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilyMod
{
    public partial class LilyActor
    {
        readonly Dictionary<string, Spine.Animation> silvaLilyClips = new Dictionary<string, Spine.Animation>(StringComparer.Ordinal);
        internal float SilvaSkeletonUnit => UnitsPerSkeleton * _scale * Mathf.Abs(transform.lossyScale.y);

        Spine.Animation ResolveSilvaPose(string sourceBareName)
        {
            if (_data == null || string.IsNullOrEmpty(sourceBareName)) return null;
            if (silvaLilyClips.TryGetValue(sourceBareName, out var cached)) return cached;
            string full = sourceBareName.StartsWith("ATTACKS/", StringComparison.Ordinal) ? sourceBareName : "ATTACKS/" + sourceBareName;
            var clip = _data.FindAnimation(full);
            silvaLilyClips[sourceBareName] = clip;
            if (clip == null) ModLog.Warn("Lily Silva animation missing: " + full);
            return clip;
        }

        internal float SilvaPoseDuration(string sourceBareName) => ResolveSilvaPose(sourceBareName)?.Duration ?? 0f;

        // Called after the normal track update and before _state.Apply in Lily's LateUpdate.
        // Keep ownership of track zero, so locomotion resumes normally on the next frame.
        internal void SampleSilvaPose(string sourceBareName, bool loop, float localAge)
        {
            var clip = ResolveSilvaPose(sourceBareName);
            if (clip == null || _state == null || _skeleton == null || float.IsNaN(localAge) || float.IsInfinity(localAge)) return;
            var track = _state.GetCurrent(0);
            if (track == null || track.Animation != clip || track.Loop != loop)
            {
                // Selection is absolute. Discard the preceding attack/idle mix to avoid
                // blending an unrelated pose into a single-frame tap or into B's release.
                _state.ClearTrack(0);
                track = _state.SetAnimation(0, clip, loop);
                track.MixDuration = 0f;
            }
            _curAnim = clip.Name; _curLoop = loop;
            _skeleton.SetToSetupPose();
            float age = Mathf.Max(0f, localAge);
            track.TrackTime = loop ? age : Mathf.Min(age, clip.Duration);
        }
    }
}
