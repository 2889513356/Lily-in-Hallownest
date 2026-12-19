using System;
using System.IO;
using UnityEngine;
namespace LilyMod
{
    // PS_Spirit.fresh.json GPU ResourceData. No screenshot palette or HDR compression.
    internal sealed class CompanionNativeCurves
    {
        sealed class Row { public Vector4 cs, cb, ms, mb; public Vector4[] color, misc; }
        readonly Row[] rows = new Row[5];
        static Vector4 ReadVector(BinaryReader r) { return new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle()); }
        static Vector4[] ReadSamples(BinaryReader r)
        {
            int n=r.ReadInt32(); if(n<2 || n>4096) throw new InvalidDataException("Companion curve sample count");
            var a=new Vector4[n];
            for(int i=0;i<n;i++) a[i]=new Vector4(r.ReadByte()/255f,r.ReadByte()/255f,r.ReadByte()/255f,r.ReadByte()/255f);
            return a;
        }
        internal static CompanionNativeCurves Load(string path)
        {
            var result=new CompanionNativeCurves();
            using(var r=new BinaryReader(File.OpenRead(path)))
            {
                if(r.ReadUInt32()!=0x50434c45u || r.ReadInt32()!=1 || r.ReadInt32()!=5) throw new InvalidDataException("Companion curve header");
                for(int i=0;i<5;i++) result.rows[i]=new Row {cs=ReadVector(r),cb=ReadVector(r),ms=ReadVector(r),mb=ReadVector(r),color=ReadSamples(r),misc=ReadSamples(r)};
                if(r.BaseStream.Position!=r.BaseStream.Length) throw new InvalidDataException("Companion curve trailing bytes");
            }
            return result;
        }
        static Vector4 Sample(Vector4[] a,float age)
        {
            float f=Mathf.Clamp01(age)*(a.Length-1); int i=Mathf.Min((int)f,a.Length-2);
            return Vector4.Lerp(a[i],a[i+1],f-i);
        }
        internal Color ColorAt(int emitter,float age)
        {
            var r=rows[emitter]; var v=Vector4.Scale(Sample(r.color,age),r.cs)+r.cb;
            return new Color(v.x,v.y,v.z,v.w);
        }
        internal Vector2 SizeAt(int emitter,float age,float initialSize)
        {
            var r=rows[emitter]; var v=Vector4.Scale(Sample(r.misc,age),r.ms)+r.mb;
            // EmitterInfo.InvMaxSize normalizes the randomized spawn size.
            float max=emitter==0?18f:emitter==1?20f:emitter==2?30f:emitter==3?4f:12f;
            return new Vector2(v.x,v.y)*(initialSize/max);
        }
    }
}
