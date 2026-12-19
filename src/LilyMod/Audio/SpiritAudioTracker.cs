// 不依赖 Unity 的灵体音效调度核心。
// cue 时间来自 EL 原版动画通知（SpiritAudioData），按动画到达通知时刻播放，
// 每次播放会话每个 cue 只播放一次。
using System;
using System.Collections.Generic;

namespace LilyMod
{
    internal sealed class SpiritAudioTracker
    {
        readonly Dictionary<string,float> lastTime=new Dictionary<string,float>();
        readonly HashSet<string> fired=new HashSet<string>();

        public string[] Advance(string role,string animation,float now)
        {
            if(role==null || animation==null || float.IsNaN(now) || float.IsInfinity(now))
                return new string[0];
            string session=role+"|"+animation;
            float previous;
            // A new summon rewinds the animation clock (1.16s -> 0 / 0.1s).
            // Re-arm every cue; the old 0.4s lead-in clamped all early cues to
            // time zero, so a session starting at 0.1s skipped them forever.
            if(!lastTime.TryGetValue(session,out previous) || now<previous)
                fired.RemoveWhere(k=>k.StartsWith(session+"|",StringComparison.Ordinal));
            lastTime[session]=now;
            var play=new List<string>();
            var cues=SpiritAudioData.All;
            for(int i=0;i<cues.Length;i++)
            {
                var cue=cues[i];
                if(cue.Role!=role || cue.Animation!=animation)continue;
                string key=session+"|"+i;
                if(fired.Contains(key) || now<cue.Time)continue;
                fired.Add(key);
                play.Add(cue.File);
            }
            return play.ToArray();
        }
    }
}
