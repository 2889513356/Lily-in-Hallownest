using System;
using System.Collections.Generic;

namespace LilyMod
{
    // AAbilityHitbox has one repeat accumulator for its entire actor contact set.
    // Entry is immediate; the profile selects whether exited actors may reenter.
    // Empty sets retain the remainder.
    internal sealed class SilvaContactCadence
    {
        readonly HashSet<int> active=new HashSet<int>();
        readonly HashSet<int> hadContact=new HashSet<int>();
        readonly HashSet<int> sampled=new HashSet<int>();
        readonly List<int> snapshot=new List<int>(24);
        float elapsed;
        internal void Reset(){active.Clear();hadContact.Clear();sampled.Clear();snapshot.Clear();elapsed=0f;}
        internal void Sample(IList<int> contacts,float delta,float interval,Action<int> deliver,bool ignoreReentry=false)
        {
            sampled.Clear();snapshot.Clear();
            for(int i=0;i<contacts.Count;i++){int id=contacts[i];if(!sampled.Add(id))continue;
                if(!active.Contains(id)){if(ignoreReentry&&hadContact.Contains(id))continue;hadContact.Add(id);deliver(id);}
                snapshot.Add(id);}
            active.Clear();foreach(int id in snapshot)active.Add(id);
            if(!(interval>0f) || snapshot.Count==0)return;
            elapsed+=Math.Max(0f,delta);
            while(elapsed>=interval){elapsed-=interval;for(int i=0;i<snapshot.Count;i++)deliver(snapshot[i]);}
        }
    }
    // FAbilityTimeline stops existing instances before checking a crossed From key.
    // A stall crossing an entire not-yet-created entry still spawns it for one tick.
    internal sealed class SilvaAbilityWindow
    {
        bool active;float previous;
        internal bool Started {get;private set;}
        internal void Reset(){active=false;previous=0f;Started=false;}
        internal bool Sample(float time,float from,float to){
            Started=false;
            if(active && to>0f && time>=to)active=false;
            if(!active && previous<=from && time>=from){active=true;Started=true;}
            previous=time;return active;
        }
    }
}
