using System;
namespace LilyMod
{
    // Serialized FInterpCurve slopes are derivatives per second, not Bezier handles.
    // Keep this independent of the shared FX sampler to preserve accepted skills.
    internal sealed class GerrodHermiteCurve
    {
        internal sealed class Key
        {
            internal float Time;
            internal string Mode;
            internal float[] Value, Arrive, Leave;
        }
        readonly Key[] keys;
        readonly int dimensions;
        internal GerrodHermiteCurve(Key[] source,int dimensions)
        {
            if(source==null||source.Length==0||dimensions<1||dimensions>3)throw new ArgumentException("Invalid source curve");
            this.dimensions=dimensions;keys=new Key[source.Length];
            for(int i=0;i<source.Length;i++){
                var k=source[i];
                if(k==null||!Finite(k.Time)||(i>0&&k.Time<=source[i-1].Time)||!Valid(k.Value,dimensions)||!Valid(k.Arrive,dimensions)||!Valid(k.Leave,dimensions))throw new ArgumentException("Invalid source key");
                switch(k.Mode){case "CIM_Constant":case "CIM_Linear":case "CIM_CurveAuto":case "CIM_CurveAutoClamped":case "CIM_CurveUser":case "CIM_CurveBreak":break;default:throw new ArgumentException("Unsupported source curve mode "+k.Mode);}
                keys[i]=new Key{Time=k.Time,Mode=k.Mode,Value=(float[])k.Value.Clone(),Arrive=(float[])k.Arrive.Clone(),Leave=(float[])k.Leave.Clone()};
            }
        }
        internal float At(float t,int axis=0)
        {
            if(!Finite(t))throw new ArgumentOutOfRangeException(nameof(t));
            axis=Math.Max(0,Math.Min(dimensions-1,axis));
            if(t<=keys[0].Time)return keys[0].Value[axis];
            if(t>=keys[keys.Length-1].Time)return keys[keys.Length-1].Value[axis];
            int lo=0,hi=keys.Length-1;
            while(hi-lo>1){int mid=(lo+hi)/2;if(t<keys[mid].Time)hi=mid;else lo=mid;}
            var a=keys[lo];var b=keys[hi];float dt=b.Time-a.Time,u=(t-a.Time)/dt;
            if(a.Mode=="CIM_Constant")return a.Value[axis];
            if(a.Mode=="CIM_Linear")return a.Value[axis]+(b.Value[axis]-a.Value[axis])*u;
            float u2=u*u,u3=u2*u;
            return (2*u3-3*u2+1)*a.Value[axis]+(u3-2*u2+u)*dt*a.Leave[axis]
                +(-2*u3+3*u2)*b.Value[axis]+(u3-u2)*dt*b.Arrive[axis];
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
        static bool Valid(float[] v,int n){if(v==null||v.Length!=n)return false;foreach(float x in v)if(!Finite(x))return false;return true;}
    }
}
