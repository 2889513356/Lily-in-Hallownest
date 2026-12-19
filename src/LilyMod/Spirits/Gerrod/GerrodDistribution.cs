using System;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
namespace LilyMod
{
    // Equipped Gerrod transport: cooked distributions and exact source curves share
    // one admission point. Unknown evaluators fail rather than use placeholder v.
    internal sealed class GerrodDistribution
    {
        readonly GerrodHermiteCurve hermite;
        readonly float[] values;
        readonly int dim,stride,sub;
        readonly float scale,bias;
        internal readonly int Operation,LockFlag;
        internal int Dimensions=>dim;
        internal bool IsHermite=>hermite!=null;
        internal GerrodDistribution(JToken source)
        {
            dim=(int?)source["d"]??1;stride=(int?)source["s"]??dim;
            sub=(int?)source["u"]??0;Operation=(int?)source["op"]??(sub>0?2:1);LockFlag=(int?)source["lock"]??0;
            if(dim<1||dim>3||Operation<1||Operation>2||LockFlag<0||LockFlag>4)throw new InvalidDataException("Invalid Gerrod distribution dimensions/operation");
            string evaluator=(string)source["evaluator"];
            if(evaluator!=null){
                if(evaluator!="source-hermite"||Operation!=1||sub!=0)throw new InvalidDataException("Unknown Gerrod distribution evaluator: "+evaluator);
                var points=source["sourcePoints"] as JArray;if(points==null)throw new InvalidDataException("Source curve keys missing");
                var keys=points.Select(p=>new GerrodHermiteCurve.Key{Time=(float)p["InVal"],Mode=(string)p["InterpMode"]??"CIM_Linear",Value=Vector(p["OutVal"],dim),Arrive=Vector(p["ArriveTangent"],dim),Leave=Vector(p["LeaveTangent"],dim)}).ToArray();
                hermite=new GerrodHermiteCurve(keys,dim);return;
            }
            values=source["v"]?.Values<float>().ToArray();scale=(float?)source["k"]??0;bias=(float?)source["b"]??0;
            if(values==null||values.Length==0||stride<dim||values.Length%stride!=0||sub<0||(sub>0&&(sub<dim||sub+dim>stride))||!Finite(scale)||scale<0||!Finite(bias)||values.Any(v=>!Finite(v)))throw new InvalidDataException("Malformed Gerrod distribution table");
            if(Operation==2&&sub==0)throw new InvalidDataException("Random distribution has no upper range");
        }
        static float[] Vector(JToken token,int count)
        {
            if(token==null)return new float[count];
            if(count==1)return new[]{token.Value<float>()};
            return new[]{(float?)token["X"]??0,(float?)token["Y"]??0,(float?)token["Z"]??0};
        }
        internal float At(float t,float random=.5f,int axis=0)
        {
            if(!Finite(t)||!Finite(random))throw new ArgumentOutOfRangeException("distribution sample");
            axis=Math.Max(0,Math.Min(dim-1,axis));if(hermite!=null)return hermite.At(t,axis);
            int count=values.Length/stride;float x=Math.Max(0,Math.Min(count-1,(t-bias)*scale));int a=(int)x,b=Math.Min(a+1,count-1);
            float lo=values[a*stride+axis],hi=values[b*stride+axis];random=Math.Max(0,Math.Min(1,random));
            if(sub>0){lo+=(values[a*stride+sub+axis]-lo)*random;hi+=(values[b*stride+sub+axis]-hi)*random;}
            return lo+(hi-lo)*(x-a);
        }
        static bool Finite(float v)=>!float.IsNaN(v)&&!float.IsInfinity(v);
    }
}
