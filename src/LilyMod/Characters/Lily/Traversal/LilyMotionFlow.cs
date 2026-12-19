using System;

namespace LilyMod
{
    // Clip lengths are supplied by the loaded EL skeleton. No gameplay locks or
    // velocities are owned here; an interrupted pose can always be abandoned.
    public struct LilyMotionPose
    {
        public string Animation;
        public bool Loop;
        public float Time,SeatWeight;
        public int Revision;
    }

    public sealed class LilyGroundMotion
    {
        readonly Func<string,float> duration;
        string target,clip;float age;bool loop;int facing,revision;
        public LilyGroundMotion(Func<string,float> duration){this.duration=duration;}
        public void Reset(){target=clip=null;age=0;facing=0;}
        void Begin(string value,bool repeat,float time=0){clip=value;loop=repeat;age=Math.Max(0,time);revision++;}
        static string Entry(string value)=>value=="ACTION/lookup_loop"?"ACTION/lookup_start":value=="ACTION/look_down_loop"?"ACTION/look_down_start":null;
        static string Exit(string value)=>value=="ACTION/lookup_loop"?"ACTION/lookup_end":value=="ACTION/look_down_loop"?"ACTION/look_down_end":null;
        public LilyMotionPose Tick(string intent,float delta,int face,bool landed)
        {
            delta=Math.Max(0,delta);age+=delta;
            bool changed=intent!=target;
            if(landed&&intent=="locomotion/idle")Begin("locomotion/landing",false);
            else if(clip==null)Begin(Entry(intent)??intent,Entry(intent)==null);
            else if(facing!=0&&face!=facing&&(intent=="locomotion/run"||intent=="locomotion/idle")&&(target=="locomotion/run"||target=="locomotion/idle"))
                Begin(clip=="locomotion/run"||clip=="locomotion/run_stop"||clip=="locomotion/run_turn"?"locomotion/run_turn":"locomotion/idle_turn",false);
            else if(changed)
            {
                string end=Exit(target),start=Entry(intent);
                if(intent=="locomotion/idle"&&clip=="locomotion/run"&&age>=.25f)Begin("locomotion/run_stop",false);
                else if(intent=="locomotion/idle"&&end!=null)Begin(end,false);
                else Begin(start??intent,start==null);
            }
            else if(!loop&&age>=duration(clip))Begin(intent,true,age-duration(clip));
            target=intent;facing=face;
            return new LilyMotionPose{Animation=clip,Loop=loop,Time=age,Revision=revision};
        }
    }

    public enum LilyRestIntent { Idle,Relax,Lookup,Sleep,Exit }
    public sealed class LilyRestMotion
    {
        public static LilyRestIntent FromHostClip(string host,bool exiting)
        {
            host=host??"";
            if(exiting||host=="Get Off")return LilyRestIntent.Exit;
            if(host.Contains("Wake"))return LilyRestIntent.Idle;
            if(host.Contains("Asleep"))return LilyRestIntent.Sleep;
            if(host.Contains("Map")&&!host.Contains("Close"))return LilyRestIntent.Lookup;
            if(host.Contains("Lean"))return LilyRestIntent.Relax;
            return LilyRestIntent.Idle;
        }
        enum Phase { None,Sit,Idle,Relax,LookIn,Look,LookOut,SleepIn,Sleep,Wake,Stand,Done }
        readonly Func<string,float> duration;
        Phase phase;float age;int revision;LilyRestIntent previous;
        public bool Active=>phase!=Phase.None;
        public bool Complete=>phase==Phase.Done;
        public LilyRestMotion(Func<string,float> duration){this.duration=duration;}
        public void Reset(){phase=Phase.None;age=0;previous=LilyRestIntent.Idle;}
        void Begin(Phase next,float time=0){phase=next;age=Math.Max(0,time);revision++;}
        string Clip
        {
            get {switch(phase){case Phase.Sit:return "rest/rest_start";case Phase.Relax:return "rest/rest_loop_relax1";
                case Phase.LookIn:return "rest/rest_lookup_start";case Phase.Look:return "rest/rest_lookup_loop";case Phase.LookOut:return "rest/rest_lookup_end";
                case Phase.SleepIn:case Phase.Wake:return "rest/rest_sleep_end";case Phase.Sleep:return "rest/rest_sleep_loop";
                case Phase.Stand:case Phase.Done:return "rest/rest_end";default:return "rest/rest_loop";}}
        }
        public LilyMotionPose Tick(LilyRestIntent intent,float delta)
        {
            age+=Math.Max(0,delta);
            if(phase==Phase.None)Begin(intent==LilyRestIntent.Exit?Phase.Stand:Phase.Sit);
            bool asleep=phase==Phase.Sleep||phase==Phase.SleepIn;
            if(intent==LilyRestIntent.Exit&&phase!=Phase.Wake&&phase!=Phase.Stand&&phase!=Phase.Done)
                Begin(asleep?Phase.Wake:Phase.Stand,phase==Phase.SleepIn?Math.Max(0,duration(Clip)-age):0);
            else if(intent!=LilyRestIntent.Sleep&&asleep)
                Begin(Phase.Wake,phase==Phase.SleepIn?Math.Max(0,duration(Clip)-age):0);
            else if(intent==LilyRestIntent.Sleep&&phase!=Phase.Sit&&phase!=Phase.SleepIn&&phase!=Phase.Sleep&&phase!=Phase.Stand&&phase!=Phase.Done)
                Begin(Phase.SleepIn,phase==Phase.Wake?Math.Max(0,duration(Clip)-age):0);
            else if(intent==LilyRestIntent.Lookup&&(phase==Phase.Idle||phase==Phase.Relax))Begin(Phase.LookIn);
            else if(intent!=LilyRestIntent.Lookup&&(phase==Phase.Look||phase==Phase.LookIn))Begin(Phase.LookOut);
            else if(intent==LilyRestIntent.Relax&&previous!=intent&&phase==Phase.Idle)Begin(Phase.Relax);
            // Source has a wake clip but no rest_sleep_start. The host adaptation
            // plays that original clip backwards for entry, rather than snapping
            // upright -> lying down. No new pose or texture is invented.
            for(int n=0;n<3;n++)
            {
                float length=duration(Clip);if(length<=0||age<length)break;
                float extra=age-length;
                switch(phase)
                {
                    case Phase.Sit:Begin(intent==LilyRestIntent.Sleep?Phase.SleepIn:intent==LilyRestIntent.Lookup?Phase.LookIn:Phase.Idle,extra);break;
                    case Phase.Relax:case Phase.LookOut:Begin(Phase.Idle,extra);break;
                    case Phase.LookIn:Begin(Phase.Look,extra);break;
                    case Phase.SleepIn:Begin(Phase.Sleep,extra);break;
                    case Phase.Wake:Begin(intent==LilyRestIntent.Exit?Phase.Stand:Phase.Idle,extra);break;
                    case Phase.Stand:Begin(Phase.Done,length);break;
                    default:n=3;break;
                }
            }
            previous=intent;float d=duration(Clip);float t=Math.Min(age,d);float weight=1;
            if(phase==Phase.Sit)weight=d>0?t/d:1;
            if(phase==Phase.Stand)weight=d>0?1-t/d:0;
            if(phase==Phase.Done)weight=0;
            weight=weight*weight*(3-2*weight);
            bool repeat=phase==Phase.Idle||phase==Phase.Look||phase==Phase.Sleep;
            return new LilyMotionPose{Animation=Clip,Loop=repeat,Time=phase==Phase.SleepIn?Math.Max(0,d-age):repeat?age:t,SeatWeight=weight,Revision=revision};
        }
    }
}
