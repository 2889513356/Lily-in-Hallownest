using System;
using System.Runtime.CompilerServices;
using Spine;

namespace LilyMod
{
    internal enum HostActionPhase
    {
        None = 0, PogoWindup, PogoDive, PogoBounce, PogoRecover, PogoMissRecover,
        DreamWindup, DreamHold, DreamAntic, DreamRelease, DreamRecover, DreamCancel
    }

    // Host-only gestures on Lily's existing EL rig. No root travel, particles
    // or blade geometry. progress belongs to the host's actual action state.
    internal static class HostActionClips
    {
        static readonly ConditionalWeakTable<SkeletonData, Definition> definitions = new ConditionalWeakTable<SkeletonData, Definition>();
        static readonly ConditionalWeakTable<Skeleton, Rig> rigs = new ConditionalWeakTable<Skeleton, Rig>();

        sealed class Definition
        {
            internal readonly Animation Idle, Air, AirStart, JumpDown, JumpUp;
            internal readonly int Root, Control, Hip, Waist, Bust, Neck, Head,
                UpperR, LowerR, HandR, UpperL, LowerL, HandL,
                Skirt, SkirtL, SkirtR, SkirtC, Hair, HairL, HairR, Ribbon;
            internal readonly int HandSlotR, HandSlotL;
            internal Definition(SkeletonData d)
            {
                Idle = d.FindAnimation("locomotion/idle");
                Air = d.FindAnimation("locomotion/jump_apex");
                AirStart = d.FindAnimation("ATTACKS/summon_air_DEFAULT_C_start");
                JumpDown = d.FindAnimation("locomotion/jump_down");
                JumpUp = d.FindAnimation("locomotion/jump_up");
                Root = Bone(d,"root"); Control = Bone(d,"Ch_ctl2");
                Hip = Bone(d,"Hip"); Waist = Bone(d,"Waist"); Bust = Bone(d,"Bust");
                Neck = Bone(d,"Neck"); Head = Bone(d,"Head");
                UpperR = Bone(d,"Uparm_R"); LowerR = Bone(d,"Lowarm_R"); HandR = Bone(d,"Hand_R");
                UpperL = Bone(d,"Uparm_L"); LowerL = Bone(d,"Lowarm_L"); HandL = Bone(d,"Hand_L");
                Skirt = Bone(d,"Skirt"); SkirtL = Bone(d,"Skirt_L_01");
                SkirtR = Bone(d,"Skirt_R_01"); SkirtC = Bone(d,"Skirt_C_01");
                Hair = Bone(d,"Hair_0_B"); HairL = Bone(d,"Hair_L"); HairR = Bone(d,"Hair_R"); Ribbon = Bone(d,"Ribbon_0");
                HandSlotR=d.FindSlot("Hand_R").Index; HandSlotL=d.FindSlot("Hand_L").Index;
            }
            static int Bone(SkeletonData d,string n) { var b=d.FindBone(n); return b==null ? -1 : b.Index; }
        }

        sealed class Rig
        {
            internal readonly Definition D;
            internal readonly Bone[] B;
            internal readonly IkConstraint ArmIk;
            internal readonly Bone ArmProxyR, ArmProxyL;
            internal readonly Attachment OpenHandR, OpenHandL;
            internal Rig(Skeleton s)
            {
                D=definitions.GetValue(s.Data,d=>new Definition(d)); B=s.Bones.Items;
                for(int i=0;i<s.IkConstraints.Count;i++)
                    if(s.IkConstraints.Items[i].Data.Name=="IK_Arm_R") ArmIk=s.IkConstraints.Items[i];
                ArmProxyR=Proxy(s,Get(D.LowerR)); ArmProxyL=Proxy(s,Get(D.LowerL));
                // Existing open hand artwork used by Lily's source pound gesture.
                OpenHandR=s.GetAttachment(D.HandSlotR,"Hand_R_02_D1");
                OpenHandL=s.GetAttachment(D.HandSlotL,"Hand_L_01_D1");
            }
            internal Bone Get(int i) => i<0 ? null : B[i];
            static Bone Proxy(Skeleton s,Bone lower)
            { return lower==null ? null : new Bone(new BoneData(lower.Data.Index,"host-arm-end",lower.Parent.Data),s,lower.Parent); }
        }

        internal static void Apply(Skeleton skeleton,HostActionPhase phase,float progress,float age=0f)
        {
            if(skeleton==null||phase==HostActionPhase.None) return;
            var r=rigs.GetValue(skeleton,s=>new Rig(s)); var d=r.D;
            float p=Smooth(Clamp(progress)), t=Finite(age) ? Math.Max(0f,age) : 0f;
            bool air=(int)phase<(int)HostActionPhase.DreamWindup;
            skeleton.SetToSetupPose();
            Sample(skeleton,air ? d.Air : d.Idle,0f,true,1f);
            if(air)
            {
                if(phase==HostActionPhase.PogoWindup) Sample(skeleton,d.AirStart,.12f+.17f*p,false,p);
                else if(phase==HostActionPhase.PogoRecover||phase==HostActionPhase.PogoMissRecover)
                { Sample(skeleton,d.AirStart,.29f,false,1f-p); Sample(skeleton,phase==HostActionPhase.PogoRecover ? d.JumpUp : d.JumpDown,.08f+.12f*p,false,p); }
                else Sample(skeleton,d.AirStart,.29f,false,1f);
            }
            // Root keys can contain authored world travel. This overlay is visual.
            var root=r.Get(d.Root); if(root!=null){root.X=root.Data.X;root.Y=root.Data.Y;}
            if(r.ArmIk!=null) r.ArmIk.Mix=0f;
            // The host may restart age at each phase. Zero-ended breathing keeps
            // those transitions continuous without sharing a hidden global clock.
            float wave=(float)(Math.Sin(t*5.2f)*Math.Sin(p*Math.PI));
            float rightX=0f,rightY=0f,leftX=0f,leftY=0f,armWeight=1f;
            if(air)
            {
                float reach=phase==HostActionPhase.PogoWindup ? p : phase==HostActionPhase.PogoDive ? 1f : phase==HostActionPhase.PogoRecover ? 0f : 1f-p;
                float tuck=phase==HostActionPhase.PogoBounce ? .15f*(1f-p)+(float)Math.Sin(p*Math.PI)*.7f :
                    phase==HostActionPhase.PogoWindup ? .15f*p+(float)Math.Sin(p*Math.PI)*.45f :
                    phase==HostActionPhase.PogoDive ? .15f : phase==HostActionPhase.PogoMissRecover ? .15f*(1f-p) : 0f;
                Rotate(r,d.Waist,5f*reach-5f*tuck); Rotate(r,d.Bust,7f*reach-10f*tuck);
                Rotate(r,d.Neck,-6f*reach); Rotate(r,d.Head,8f*reach-4f*tuck); Offset(r,d.Hip,0f,9f*tuck);
                Rotate(r,d.Skirt,-5f*reach+7f*tuck); Rotate(r,d.SkirtL,-5f*reach); Rotate(r,d.SkirtR,5f*reach); Rotate(r,d.SkirtC,3f*reach);
                Rotate(r,d.Hair,-4f*reach+2f*wave); Rotate(r,d.HairL,-2f*reach); Rotate(r,d.HairR,-2f*reach); Rotate(r,d.Ribbon,4f*reach+wave);
                rightX=Lerp(-.35f,-.32f,reach); rightY=Lerp(-.25f,-.88f,reach);
                leftX=Lerp(-.20f,.12f,reach); leftY=Lerp(-.24f,-.50f,reach);
                armWeight=phase==HostActionPhase.PogoWindup ? p : (phase==HostActionPhase.PogoRecover||phase==HostActionPhase.PogoMissRecover) ? 1f-p : 1f;
            }
            else
            {
                float strength=(phase==HostActionPhase.DreamRecover||phase==HostActionPhase.DreamCancel) ? 1f-p : 1f;
                float gather=phase==HostActionPhase.DreamWindup ? p : strength;
                float release=phase==HostActionPhase.DreamRelease ? Smooth(Clamp(progress/.20f)) : phase==HostActionPhase.DreamRecover ? 1f-p : 0f;
                float antic=phase==HostActionPhase.DreamAntic ? p : phase==HostActionPhase.DreamRelease ? 1f-release : 0f;
                Rotate(r,d.Waist,-3f*gather+7f*release-2f*antic); Rotate(r,d.Bust,-4f*gather+10f*release-3f*antic);
                Rotate(r,d.Neck,3f*gather-6f*release); Rotate(r,d.Head,-3f*gather+3f*release);
                Offset(r,d.Bust,0f,(1.4f*wave+1.8f)*gather*strength);
                Rotate(r,d.Hair,-3f*release+wave*.6f); Rotate(r,d.Ribbon,4f*release+wave*.7f);
                Rotate(r,d.Skirt,2f*release); Rotate(r,d.SkirtL,-2f*release);
                float opening=phase==HostActionPhase.DreamWindup ? (float)Math.Sin(p*Math.PI) : 0f;
                rightX=Lerp(-.52f+.34f*antic-.18f*opening,-.98f,release);
                rightY=Lerp(.05f+.15f*antic-.35f*opening,-.05f,release);
                leftX=-.48f; leftY=Lerp(-.32f,-.29f,release); armWeight=gather;
            }
            skeleton.UpdateWorldTransform();
            Aim(r,d.UpperR,d.LowerR,d.HandR,r.ArmProxyR,rightX,rightY,-1,armWeight);
            Aim(r,d.UpperL,d.LowerL,d.HandL,r.ArmProxyL,leftX,leftY,-1,armWeight);
            Rotate(r,d.HandR,air ? -8f*armWeight : -5f*armWeight); Rotate(r,d.HandL,6f*armWeight);
            bool recovering=phase==HostActionPhase.PogoRecover||phase==HostActionPhase.PogoMissRecover||
                phase==HostActionPhase.DreamRecover||phase==HostActionPhase.DreamCancel;
            bool open=recovering ? progress<.72f : phase!=HostActionPhase.DreamWindup||progress>.24f;
            if(open&&r.OpenHandR!=null)skeleton.Slots.Items[d.HandSlotR].Attachment=r.OpenHandR;
            if(open&&r.OpenHandL!=null)skeleton.Slots.Items[d.HandSlotL].Attachment=r.OpenHandL;
            skeleton.UpdateWorldTransform();
        }

        static void Aim(Rig r,int upperIndex,int lowerIndex,int handIndex,Bone proxy,float x,float y,int bend,float alpha)
        {
            var upper=r.Get(upperIndex); var lower=r.Get(lowerIndex); var hand=r.Get(handIndex); var frame=r.Get(r.D.Control);
            if(upper==null||lower==null||hand==null||frame==null||proxy==null||alpha<=0f) return;
            // This rig's hand is not located at Lowarm.Data.Length. A private
            // proxy lets Spine's solver use the actual wrist endpoint without
            // mutating shared SkeletonData or stretching the source artwork.
            proxy.Data.Length=(float)Math.Sqrt(hand.X*hand.X+hand.Y*hand.Y);
            proxy.X=lower.X;proxy.Y=lower.Y;proxy.Rotation=lower.Rotation;
            proxy.ScaleX=lower.ScaleX;proxy.ScaleY=lower.ScaleY;
            proxy.ShearX=lower.ShearX;proxy.ShearY=lower.ShearY;proxy.UpdateWorldTransform();
            float length=(float)Math.Sqrt(lower.X*lower.X+lower.Y*lower.Y)+proxy.Data.Length;
            float ox,oy,tx,ty; frame.LocalToWorld(0f,0f,out ox,out oy); frame.LocalToWorld(x*length,y*length,out tx,out ty);
            tx=upper.WorldX+tx-ox;ty=upper.WorldY+ty-oy; tx=Lerp(hand.WorldX,tx,alpha);ty=Lerp(hand.WorldY,ty,alpha);
            IkConstraint.Apply(upper,proxy,tx,ty,bend,false,0f,1f);
            upper.Rotation=upper.AppliedRotation;lower.Rotation=proxy.AppliedRotation;
        }
        static void Sample(Skeleton s,Animation clip,float time,bool loop,float alpha)
        { if(clip!=null&&alpha>0f)clip.Apply(s,0f,time,loop,null,alpha,MixBlend.Replace,MixDirection.In); }
        static void Rotate(Rig r,int i,float angle) { var b=r.Get(i);if(b!=null)b.Rotation+=angle; }
        static void Offset(Rig r,int i,float x,float y) { var b=r.Get(i);if(b!=null){b.X+=x;b.Y+=y;} }
        static float Lerp(float a,float b,float t)=>a+(b-a)*t;
        static float Clamp(float p)=>Finite(p) ? Math.Max(0f,Math.Min(1f,p)) : 0f;
        static bool Finite(float p)=>!float.IsNaN(p)&&!float.IsInfinity(p);
        static float Smooth(float p)=>p*p*(3f-2f*p);
    }
}
