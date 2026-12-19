using System;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LilyMod
{
    // PS_Appear_M / PS_Return_M. The caller supplies the actor's world location at
    // the lifecycle event, not the moving blade transform. The batch never follows it.
    internal static class KnightSpiritTransitionFx
    {
        static Material shared;
        static Texture2D mask;
        static bool warned;
        static uint serial;

        public static void Emit(Vector3 position, MeshRenderer sortingSource, bool appearing)
        {
            GameObject go=null;
            try
            {
                if(!EnsureMaterial()) return;
                go=new GameObject(appearing ? "EL_Knight_PS_Appear_M" : "EL_Knight_PS_Return_M");
                if(sortingSource!=null)
                {
                    go.layer=sortingSource.gameObject.layer;
                    var scene=sortingSource.gameObject.scene;
                    if(scene.IsValid() && scene.isLoaded && scene!=go.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(go,scene);
                }
                go.transform.position=position;
                // Scale against standing Lily (519.4 Spine units ≈ 150 EL cm), independent
                // of transient animation bounds, blade display multipliers, or camera zoom.
                float cm=LilyActor.UnitsPerSkeleton*519.4f*Mathf.Max(.01f,LilyPlugin.Scale)/150f;
                var state=go.AddComponent<KnightSpiritTransitionBurst>();
                state.Initialize(appearing,cm,unchecked(++serial*2654435761u),sortingSource,shared);
            }
            catch(Exception ex)
            {
                if(go!=null) UnityEngine.Object.Destroy(go);
                if(!warned) {warned=true; ModLog.Warn("Knight spirit transition: "+ex.Message);}
            }
        }
        static bool EnsureMaterial()
        {
            if(shared!=null) return true;
            if(warned) return false;
            // Standard premultiplied sprite blend = straight source RGB * mask * alpha.
            // Use the source's green channel directly; do not run the sword-Dust halo shader.
            var shader=Shader.Find("Sprites/Default");
            if(shader==null || !shader.isSupported) throw new InvalidOperationException("Sprites/Default unavailable");
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
            try
            {
                if(!LilyActor.LoadPngStatic(texture,Convert.FromBase64String(KnightSpiritTransitionData.Mask)))
                    throw new InvalidOperationException("T_Hahen_G decode failed");
                var pixels=texture.GetPixels32();
                for(int i=0;i<pixels.Length;i++) pixels[i]=new Color32(255,255,255,pixels[i].g);
                texture.SetPixels32(pixels); texture.wrapMode=TextureWrapMode.Clamp;
                texture.filterMode=FilterMode.Bilinear; texture.Apply(false,true); texture.name="EL_Transition_T_Hahen_G";
                shared=new Material(shader){name="EL_Transition_MI_Hahen102",mainTexture=texture}; mask=texture;
                return true;
            }
            catch { UnityEngine.Object.Destroy(texture); throw; }
        }
        internal static void Warm() { EnsureMaterial(); }
        internal static void Release()
        {
            if(shared!=null) UnityEngine.Object.Destroy(shared);
            if(mask!=null) UnityEngine.Object.Destroy(mask);
            shared=null; mask=null; warned=false;
        }
    }

    // One renderer and mesh per event; no GameObject per fragment. These counters
    // intentionally distinguish the physical population from visually transparent chips.
    internal sealed class KnightSpiritTransitionBurst : MonoBehaviour
    {
        struct Fragment { internal float t,life,size,angle,spin; internal Vector2 start,velocity; }
        const float Rate=150f, Tau=2f*Mathf.PI;
        Fragment[] particles;
        Color[] gpu;
        Vector3[] vertices;
        Color32[] colors;
        Mesh mesh;
        MeshRenderer draw;
        float cmScale,worldCm,elapsed;
        bool gamma;
        uint random;
        public int BornCount {get;private set;}
        public int LiveCount {get;private set;}
        public int VisibleCount {get;private set;}
        public bool Appearing {get;private set;}
        public float Elapsed => elapsed;

        float Unit() {random^=random<<13; random^=random>>17; random^=random<<5;return (random>>8)*(1f/16777216f);}
        float Between(float a,float b) {return a+(b-a)*Unit();}
        internal void Initialize(bool appear,float cm,uint seed,MeshRenderer source,Material mat)
        {
            Appearing=appear; worldCm=cm; cmScale=cm*(appear?.5f:1f); random=seed==0?1u:seed;
            gamma=QualitySettings.activeColorSpace==ColorSpace.Gamma;
            gpu=appear?KnightSpiritTransitionData.Appear:KnightSpiritTransitionData.Return;
            int n=appear?75:60; // One non-looping 150/s emitter, .5/.4 sec; no burst list.
            particles=new Fragment[n];vertices=new Vector3[n*4];colors=new Color32[n*4];
            var uv=new Vector2[n*4];var indices=new int[n*6];
            for(int i=0;i<n;i++)
            {
                // Source disables both X signs on its sphere; project UE Y -> world X,
                // Z -> world Y. A uniformly sampled disk approximates the planar primitive.
                // There is no facing transform: both BP calls explicitly supply zero rotation.
                float phi=Tau*Unit(), radius=65f*Mathf.Sqrt(Unit());
                var disk=new Vector2(Mathf.Cos(phi)*radius,Mathf.Sin(phi)*radius);
                var start=new Vector2(10f+(appear?Between(-120f,70f):-50f),15f+(appear?Between(-10f,10f):0f))+disk;
                var vel=appear?new Vector2(Between(-100f,100f),Between(-40f,60f))+disk*.25f:
                               new Vector2(Between(-80f,80f),Between(-40f,40f));
                particles[i]=new Fragment{t=(i+1)/Rate,life=Between(.25f,appear?.5f:1.5f),
                    size=appear?Between(4,12):Between(2,4),angle=Tau*Unit(),spin=Tau*Unit(),start=start,velocity=vel};
                int v=i*4,j=i*6;uv[v]=new Vector2(0,0);uv[v+1]=new Vector2(1,0);uv[v+2]=new Vector2(1,1);uv[v+3]=new Vector2(0,1);
                indices[j]=v;indices[j+1]=v+2;indices[j+2]=v+1;indices[j+3]=v;indices[j+4]=v+3;indices[j+5]=v+2;
            }
            mesh=new Mesh{name=gameObject.name+"_Fragments"};mesh.MarkDynamic();mesh.vertices=vertices;mesh.uv=uv;mesh.colors32=colors;mesh.triangles=indices;
            // Covers even the full lifetime of a returning fragment under +100 cm/s².
            mesh.bounds=new Bounds(Vector3.zero,new Vector3(1500f*cm,1500f*cm,1f));
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            draw=gameObject.AddComponent<MeshRenderer>();draw.sharedMaterial=mat;draw.shadowCastingMode=ShadowCastingMode.Off;draw.receiveShadows=false;
            if(source!=null){draw.sortingLayerID=source.sortingLayerID;draw.sortingOrder=source.sortingOrder;}
            draw.enabled=false;
        }
        void Update(){Tick(Time.deltaTime);}
        internal void Tick(float dt)
        {
            if(mesh==null || dt<=0) return;
            elapsed+=dt; LiveCount=0;VisibleCount=0;
            while(BornCount<particles.Length && particles[BornCount].t<=elapsed+1e-6f) BornCount++;
            for(int i=0;i<BornCount;i++)
            {
                var p=particles[i];float age=Mathf.Max(0,elapsed-p.t);int v=i*4;
                if(age>=p.life){Clear(v);continue;}
                LiveCount++;
                float t=age/p.life,k=t*(gpu.Length-1);int ix=Math.Min((int)k,gpu.Length-2);
                Color hdr=Color.LerpUnclamped(gpu[ix],gpu[ix+1],k-ix);
                // Source GPU data has a red peak around 15..60, independent of its 0..0.25
                // opacity. Fit hue-preserving radiance to the host LDR output before blending.
                float peak=Mathf.Max(hdr.r,Mathf.Max(hdr.g,hdr.b));float div=1f/(1f+peak);
                float rr=hdr.r*div,gg=hdr.g*div,bb=hdr.b*div;
                if(gamma){rr=Mathf.LinearToGammaSpace(rr);gg=Mathf.LinearToGammaSpace(gg);bb=Mathf.LinearToGammaSpace(bb);}
                Color32 c=(Color32)new Color(rr,gg,bb,hdr.a);
                if(c.a==0){Clear(v);continue;} VisibleCount++;
                // Cooked misc XY shrinks linearly to zero; PSA_Square uses one size.
                // World-space acceleration is applied after the emitter's .5/1 scale.
                Vector2 center=(p.start+p.velocity*age)*cmScale+Vector2.up*(50f*worldCm*age*age);
                float radius=p.size*.5f*cmScale*(1f-t),a=p.angle+age*p.spin;
                Vector2 right=new Vector2(Mathf.Cos(a),Mathf.Sin(a))*radius,up=new Vector2(-right.y,right.x);
                vertices[v]=center-right-up;vertices[v+1]=center+right-up;vertices[v+2]=center+right+up;vertices[v+3]=center-right+up;
                colors[v]=colors[v+1]=colors[v+2]=colors[v+3]=c;
            }
            mesh.vertices=vertices;mesh.colors32=colors;draw.enabled=VisibleCount!=0;
            if(BornCount==particles.Length && LiveCount==0){enabled=false;Destroy(gameObject);}
        }
        void Clear(int v){vertices[v]=vertices[v+1]=vertices[v+2]=vertices[v+3]=Vector3.zero;}
        void OnDestroy(){if(mesh!=null) Destroy(mesh);}
    }
}