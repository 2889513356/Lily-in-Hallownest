using System;
namespace LilyMod
{
    // Gerrod has one CPU orbit per distortion emitter. Its three distributions
    // are spawn-only, and the orbit is a render offset, never particle velocity.
    internal sealed class GerrodOrbit
    {
        internal struct V3
        {
            internal float X,Y,Z;
            internal V3(float x,float y,float z){X=x;Y=y;Z=z;}
        }
        internal readonly V3 BaseOffset,Rate;
        internal V3 Rotation {get;private set;}
        internal V3 Offset {get;private set;}
        internal GerrodOrbit(V3 offset,V3 rotation,V3 rate)
        {BaseOffset=offset;Rotation=rotation;Rate=rate;Offset=Rotate(offset,rotation);}
        internal void Step(float delta)
        {
            if(float.IsNaN(delta)||float.IsInfinity(delta)||delta<0)throw new ArgumentOutOfRangeException("delta");
            if(delta==0)return;
            Rotation=new V3(Rotation.X+Rate.X*delta,Rotation.Y+Rate.Y*delta,Rotation.Z+Rate.Z*delta);
            Offset=Rotate(BaseOffset,Rotation);
        }
        // UE MakeFromEuler maps XYZ to roll/pitch/yaw. These signs are verified
        // against shipping FOrbitChainModuleInstancePayload, not Unity Euler.
        internal static V3 Rotate(V3 v,V3 turns)
        {
            double r=turns.X*(2*Math.PI),p=turns.Y*(2*Math.PI),y=turns.Z*(2*Math.PI);
            double sr=Math.Sin(r),cr=Math.Cos(r),sp=Math.Sin(p),cp=Math.Cos(p),sy=Math.Sin(y),cy=Math.Cos(y);
            return new V3((float)(v.X*cp*cy+v.Y*(sr*sp*cy-cr*sy)+v.Z*(-cr*sp*cy-sr*sy)),
                (float)(v.X*cp*sy+v.Y*(sr*sp*sy+cr*cy)+v.Z*(cy*sr-cr*sp*sy)),
                (float)(v.X*sp-v.Y*sr*cp+v.Z*cr*cp));
        }
    }
}
