using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace LilyMod
{
    internal sealed partial class LilyCompanionFx
    {
        // Fresh export 2026-11-15. UE postprocess/depth and exact 3D projection remain unverified.
        static AssetBundle nativeBundle;
        readonly Dictionary<Mote, NativeClock> nativeClocks = new Dictionary<Mote, NativeClock>();
        sealed class NativeClock { public double age; public readonly double[] next = new double[7]; }
        // E0 omitted duration provisionally 1s: NOT proven from EL class default object.
        // Other burst durations are serialized (.2/.1/.1); rate emitters 2/20/200 per second.
        static readonly double[] NativePeriods = { 1.0, .2, .1, .5, .05, .005, .1 };
        static readonly int[] NativeEmitter = { 0, 1, 2, 2, 3, 4, 4 };
        Vector4[] nativeBallColors, nativeSpiritColors, nativeHahenColors;
#if !UNITY_EDITOR
        CompanionGifComposite gifComposite; Camera gifCamera;
        void LateUpdate()
        {
            if(ballRenderer==null || spiritRenderer==null || hahenRenderer==null)return;
            var cameras=GameCameras.instance;var camera=cameras!=null?cameras.mainCamera:null;
            if(camera==null || (gifComposite!=null && gifComposite.enabled && gifCamera==camera))return;
            if(gifComposite==null)gifComposite=gameObject.AddComponent<CompanionGifComposite>();
            gifComposite.enabled=true;
            var shader=nativeBundle.LoadAsset<Shader>("Assets/Effects/ELCompanionComposite.shader");
            gifComposite.Initialize(camera,shader,new[]{ballRenderer,hahenRenderer,spiritRenderer});gifCamera=camera;
        }

#endif
        static Texture2D NativeTexture(string name)
        {
            string path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","fx",name+".png");
            var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(path))) throw new InvalidDataException(path);
            t.wrapMode=TextureWrapMode.Repeat; t.filterMode=FilterMode.Bilinear; t.Apply(false,true); return t;
        }
        static Material NativeMaterial(Texture2D texture,bool additive,bool maskSRGB)
        {
            string root=Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location);
            if(nativeBundle==null) nativeBundle=AssetBundle.LoadFromFile(Path.Combine(root,"elcompanionnative"));
            var shader=nativeBundle!=null?nativeBundle.LoadAsset<Shader>("Assets/Effects/ELCompanionNative.shader"):null;
            if(shader==null || !shader.isSupported) throw new InvalidOperationException("Native companion shader unavailable");
            var mat=new Material(shader){mainTexture=texture}; mat.SetFloat("_DstBlend",additive?1:10); mat.SetFloat("_MaskSRGB",maskSRGB?1:0); mat.SetFloat("_HostDisplay",0); return mat;
        }

        void AdvanceNative(ref Particle p,float dt)
        {
            p.age+=dt; p.rot+=p.rotRate*dt;
            if(p.mode==ModeLocal) p.off+=p.vel*dt;
            else { p.anchor+=p.vel*dt; p.pos=p.anchor; }
            if(p.mode==ModeOrbit)
            {
                // Bounded screen-plane projection of cooked orbit offsets; full 3D orbit pending.
                p.orbitA+=p.orbitW*dt;
                p.pos+=new Vector2(Mathf.Sin(p.orbitA),Mathf.Cos(p.orbitA))*p.orbitR;
            }
        }
        void SpawnNative(Mote m,int emitter,Vector2 birth,double birthTime,double endTime)
        {
            if(m.partCount>=MaxParticles) return;
            var p=new Particle {capIndex=emitter,anchor=birth,pos=birth,mode=emitter<3?ModeLocal:ModeWorld};
            p.kind=emitter==0?KindBall:emitter<3?KindSpirit:KindHahen;
            p.life=emitter==0?1f:emitter==1?.5f:emitter==2?1f:emitter==3?Rnd(m,.5f,1.5f):Rnd(m,.25f,.5f);
            p.sizeCm=emitter==0?18f:emitter==1?Rnd(m,14f,20f):emitter==2?Rnd(m,25f,30f):emitter==3?Rnd(m,2f,4f):Rnd(m,2f,12f);
            if(emitter==0) p.vel=new Vector2(0,.01f)*cm;
            if(emitter==1 || emitter==2)
            {
                float v=emitter==1?2f:15f;
                float vx=Rnd(m,-v,v),vy=Rnd(m,-v,v),vz=Rnd(m,-v,v);
                p.vel=new Vector2(vy,vz)*cm; p.tint=Mathf.Sqrt(vx*vx+vy*vy+vz*vz);
                // Exact StartLocation emitter-time lookup is pending; no random substitute.
                p.rot=emitter==1?Rnd(m,0,2*Mathf.PI):Mathf.Atan2(p.vel.y,p.vel.x);
                p.rotRate=(emitter==1?Rnd(m,0,1):Rnd(m,.2f,.5f))*2*Mathf.PI;
            }
            if(emitter==3)
            {
                float a=Rnd(m,0,2*Mathf.PI),z=Rnd(m,-1,1),r=Mathf.Sqrt(1-z*z)*5f;
                p.anchor+=new Vector2(Mathf.Cos(a)*r,z*5f)*cm;
                p.vel=new Vector2(Rnd(m,-4f,4f),Rnd(m,-20f,20f))*cm;
                p.mode=ModeOrbit; p.orbitA=Rnd(m,0,2*Mathf.PI); p.orbitW=Rnd(m,-2*Mathf.PI,2*Mathf.PI); p.orbitR=Rnd(m,0,2.5f)*cm;
                p.rot=Rnd(m,0,2*Mathf.PI); p.rotRate=Rnd(m,0,1)*2*Mathf.PI;
            }
            if(emitter==4)
            {
                p.anchor+=new Vector2(Rnd(m,-2f,2f),Rnd(m,-6f,6f))*cm;
                // Source velocity is depth-only X +/-2: no screen-plane inherited velocity.
                p.tint=Mathf.Abs(Rnd(m,-2f,2f)); p.vel=Vector2.zero; p.rot=0; p.rotRate=0;
            }
            p.nativeBirth=birthTime;
            double elapsed=Math.Max(0,endTime-birthTime);
            AdvanceNative(ref p,(float)elapsed);
            if(elapsed<p.life-0.000001) m.parts[m.partCount++]=p;
        }
        void StepParticles(Mote m,float dt)
        {
            if(m.hidden || dt<=0 || float.IsNaN(dt) || float.IsInfinity(dt)) return;
            NativeClock clock;
            if(!m.seeded || !nativeClocks.TryGetValue(m,out clock))
            {
                clock=new NativeClock();
                // Continuous rates first emit after one interval, bursts begin at zero.
                clock.next[3]=.5; clock.next[4]=.05; clock.next[5]=.005;
                nativeClocks[m]=clock; m.seeded=true;
            }
            double end=clock.age+dt;
            for(int i=m.partCount-1;i>=0;i--)
            {
                var p=m.parts[i]; AdvanceNative(ref p,dt);
                p.age=(float)(end-p.nativeBirth);
                if(end-p.nativeBirth>=p.life-0.000001) m.parts[i]=m.parts[--m.partCount]; else m.parts[i]=p;
            }
            Vector2 from=new Vector2(m.lastPosX,m.lastPosY);
            // Chronological event merge: deterministic RNG and subframe births across frame rates.
            int budget=8192;
            while(budget-->0)
            {
                int k=0; for(int j=1;j<clock.next.Length;j++) if(clock.next[j]<clock.next[k]) k=j;
                double time=clock.next[k]; if(time>end+1e-8) break;
                float fraction=Mathf.Clamp01((float)((time-clock.age)/dt));
                SpawnNative(m,NativeEmitter[k],Vector2.Lerp(from,m.pos,fraction),time,end);
                clock.next[k]+=NativePeriods[k];
            }
            clock.age=end;
        }
        static void UploadNative(Mesh mesh,Vector3[] vertices,Color[] colors,ref Vector4[] hdr)
        {
            if(hdr==null || hdr.Length!=colors.Length) hdr=new Vector4[colors.Length];
            for(int i=0;i<colors.Length;i++) { var c=colors[i]; hdr[i]=new Vector4(c.r,c.g,c.b,c.a); }
            mesh.vertices=vertices; mesh.SetUVs(1,hdr); mesh.RecalculateBounds();
        }
        static Vector2 ScaleNativeBySpeed(int emitter,Vector2 size,float speedCm)
        {
            // Fresh ResourceData.SizeBySpeed: XY speed scale, ZW maximum scale.
            // Captured VS 11128 explicitly uses min(max(speed * XY, 1), ZW).
            // Capture-to-companion draw association remains unverified; this matches
            // the observed shader variant, not a claim of full runtime equivalence.
            float speed=Mathf.Max(1f,Mathf.Max(0,speedCm));
            if(emitter==2) return new Vector2(size.x*Mathf.Min(speed,1f),size.y*Mathf.Min(speed,.6f));
            if(emitter==4) return new Vector2(size.x*Mathf.Min(speed,.5f),size.y*Mathf.Min(speed,1f));
            return size;
        }
        void Draw(Bounds lilyBounds,MeshRenderer sorting,bool visible)
        {
            Array.Clear(ballVerts,0,ballVerts.Length); Array.Clear(spiritVerts,0,spiritVerts.Length); Array.Clear(hahenVerts,0,hahenVerts.Length);
            Array.Clear(ballColors,0,ballColors.Length); Array.Clear(spiritColors,0,spiritColors.Length); Array.Clear(hahenColors,0,hahenColors.Length);
            int nb=0,ns=0,nh=0; float z=lilyBounds.center.z-.02f;
            // Keep emitter batches stable when dead particles swap array slots.
            // Fresh PS_Spirit list orders E4 before E3 and E2 before E1;
            // captured 8054/8059 also draws the ghost variant before the core.
            // Cross-material scene sorting remains a separate host approximation.
            for(int pass=0;pass<5;pass++)
            {
             int emitter=pass==0?0:pass==1?4:pass==2?3:pass==3?2:1;
             foreach(var m in motes)
             {
                if(m.hidden) continue;
                float visibility=1f-m.displayAlpha;
                for(int j=0;j<m.partCount;j++)
                {
                    var p=m.parts[j]; int e=p.capIndex; if(e!=emitter) continue; float t=p.age/p.life;
                    var color=nativeCurves.ColorAt(e,t); color.a*=visibility;
                    var size=nativeCurves.SizeAt(e,t,p.sizeCm)*cm*NativeVisualScale;
                    size=ScaleNativeBySpeed(e,size,p.tint);
                    if(size.x<=0 || size.y<=0 || color.a<=0) continue;
                    Vector2 center=p.mode==ModeLocal?m.pos+p.off:p.pos;
                    if(e==2) center+=new Vector2(-Mathf.Sin(p.rot),Mathf.Cos(p.rot))*size.y*.1f;
                    if(e==0) AddQuad(ballVerts,ballColors,ref nb,center,z,size.x,size.y,p.rot,color);
                    else if(e<3) AddQuad(spiritVerts,spiritColors,ref ns,center,z-.001f,size.x,size.y,p.rot,color);
                    else AddQuad(hahenVerts,hahenColors,ref nh,center,z-.002f,size.x,size.y,p.rot,color);
                }
             }
            }
            ballRenderer.enabled=visible&&nb>0; spiritRenderer.enabled=visible&&ns>0; hahenRenderer.enabled=visible&&nh>0;
            if(!visible) return;
            if(sorting!=null) {CopySorting(ballRenderer,sorting,0);CopySorting(hahenRenderer,sorting,1);CopySorting(spiritRenderer,sorting,2);}
            UploadNative(ballMesh,ballVerts,ballColors,ref nativeBallColors);
            UploadNative(spiritMesh,spiritVerts,spiritColors,ref nativeSpiritColors);
            UploadNative(hahenMesh,hahenVerts,hahenColors,ref nativeHahenColors);
        }
    }
}
