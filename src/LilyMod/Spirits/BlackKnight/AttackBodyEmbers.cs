using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using USceneManager = UnityEngine.SceneManagement.SceneManager;
namespace LilyMod
{
    // Deliberately authored for the two attacking bodies; independent of blade dust, idle auras, and summon transitions.
    internal static class AttackBodyEmbers
    {
        static readonly List<AttackBodyEmberBurst> active = new List<AttackBodyEmberBurst>(8);
        static Material shared; static Texture2D atlas; static bool warned;
        internal static void Emit(MeshRenderer wearer, bool knight, int seed)
        {
            if (!wearer || !wearer.enabled || !wearer.gameObject.activeInHierarchy || Time.timeScale <= 0f) return;
            GameObject go = null;
            try
            {
                Vector3 center; float height; Locate(wearer,knight,out center,out height);
                if (!EnsureMaterial()) return;
                // The knight can live in DontDestroyOnLoad; detached sparks belong to the currently played room instead.
                var scene=USceneManager.GetActiveScene(); if (!scene.IsValid() || !scene.isLoaded) return;
                go=new GameObject(knight ? "EL_Knight_AttackBodyEmbers" : "EL_Lily_AttackBodyEmbers");
                go.layer=wearer.gameObject.layer; if(go.scene!=scene)USceneManager.MoveGameObjectToScene(go,scene);
                go.transform.position=center;
                var b=go.AddComponent<AttackBodyEmberBurst>(); b.Init(wearer,knight,unchecked((uint)seed),height,shared); active.Add(b);
            }
            catch(Exception ex){if(go)UnityEngine.Object.Destroy(go);if(!warned){warned=true;ModLog.Warn("Body attack embers unavailable: "+ex.Message);}}
        }
        internal static void Locate(MeshRenderer wearer,bool knight,out Vector3 center,out float height)
        {
            if(AttackEmberAnchor.TryGet(wearer,knight,out center,out height) && height>.001f && height<100f && !float.IsNaN(center.x) && !float.IsNaN(center.y)) return;
            float standing=2.03f*Mathf.Max(.1f,LilyPlugin.Scale)*(knight?1.25f:1f);
            // A tall vertical sword and an extended horizontal sword both corrupt full-bounds centroids. Use root + torso for that case.
            height=knight?standing:Mathf.Clamp(wearer.bounds.size.y,standing*.55f,standing*1.3f);
            center=knight?wearer.transform.position+Vector3.up*(height*.49f):wearer.bounds.center;
        }
        static bool EnsureMaterial()
        {
            if(shared) return true; if(warned)return false;
            var sh=Shader.Find("Sprites/Default"); if(!sh || !sh.isSupported)throw new InvalidOperationException("Sprites/Default unavailable");
            Texture2D source=null;
            try
            {
                source=new Texture2D(2,2,TextureFormat.RGBA32,false,true);
                if(!LilyActor.LoadPngStatic(source,Convert.FromBase64String(KnightSpiritTransitionData.Mask)))throw new InvalidOperationException("source Hahen chip decode failed");
                const int n=64;var buf=new Color32[2*n*n];
                for(int y=0;y<n;y++)for(int x=0;x<n;x++){
                    float u=(x+.5f)/n,v=(y+.5f)/n;float g=source.GetPixelBilinear(u,v).g;
                    float r=((u-.5f)*(u-.5f)+(v-.5f)*(v-.5f))*4f;
                    float soft=Mathf.Clamp01((Mathf.Exp(-4.1f*r)-.025f)/.975f);int i=y*2*n+x;
                    buf[i]=new Color32(255,255,255,(byte)(255*Mathf.Clamp01(g*1.18f)));buf[i+n]=new Color32(255,255,255,(byte)(255*soft));
                }
                atlas=new Texture2D(n*2,n,TextureFormat.RGBA32,false,true){name="Attack embers / fragment and small light",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
                atlas.SetPixels32(buf);atlas.Apply(false,true); shared=new Material(sh){name="Dual body attack embers",mainTexture=atlas};return true;
            }
            finally{if(source)UnityEngine.Object.Destroy(source);}
        }
        internal static void Cancel(MeshRenderer wearer){if(!wearer)return;for(int i=active.Count-1;i>=0;i--){var b=active[i];if(b&&b.Wears(wearer))b.StopEmission();}}
        internal static void Forget(AttackBodyEmberBurst b){active.Remove(b);}
        internal static void Release(){for(int i=active.Count-1;i>=0;i--){var b=active[i];if(b){b.gameObject.SetActive(false);UnityEngine.Object.Destroy(b.gameObject);}}active.Clear();if(shared)UnityEngine.Object.Destroy(shared);if(atlas)UnityEngine.Object.Destroy(atlas);shared=null;atlas=null;warned=false;}
    }

    internal sealed class AttackBodyEmberBurst : MonoBehaviour
    {
        struct Spark{public bool born; public float at,life,sx,sy,vx,vy,side,width,stretch,heat,rot,spin,birthH;public Vector3 start;}
        Spark[] sparks; Mesh mesh;MeshRenderer draw;MeshRenderer wearer;bool knight,stop;uint rng;float elapsed,lastTime;Vector3 basePoint;Vector3[] verts;Color32[] colors;Vector2[] uv;
        public int BornCount{get;private set;} public int LiveCount{get;private set;} public float Elapsed=>elapsed;
        internal bool Wears(MeshRenderer r)=>wearer==r;
        internal void StopEmission(){stop=true;}
        float R(){rng^=rng<<13;rng^=rng>>17;rng^=rng<<5;return (rng>>8)*(1f/16777216f);}
        float Rand(float a,float b)=>a+(b-a)*R();
        internal void Init(MeshRenderer w,bool k,uint seed,float h,Material mat)
        {
            wearer=w; knight=k; rng=seed^(k?0xb49704d1u:0x6a09e667u);if(rng==0)rng=71539u;
            basePoint=transform.position;lastTime=Time.time;int count=k?8:6;float window=k?.15f:.13f;
            sparks=new Spark[count];int firstSide=R()<.5f?-1:1;
            for(int i=0;i<count;i++){
                int side=(i%2==0?1:-1)*firstSide;float at=i==0?0:window*(i+Rand(-.24f,.24f))/(count-1);
                bool accent=i==1||i==count-2; sparks[i]=new Spark{at=at,side=side,life=Rand(.27f,.42f)+(accent?.035f:0),sx=side*Rand(.034f,k?.135f:.112f),sy=Rand(-.18f,.16f),vx=side*Rand(.48f,1.22f),vy=Rand(.32f,1.08f),width=(accent?Rand(.030f,.039f):Rand(.019f,.031f)),stretch=Rand(.8f,1.48f),heat=Rand(0,1),rot=Rand(-1.4f,1.4f),spin=Rand(-5f,5f)};
            }
            int total=count*12;verts=new Vector3[total];colors=new Color32[total];uv=new Vector2[total];var indices=new int[count*18];
            // Three quads per mote: small ember halo, irregular true shard mask, concentrated warm core.
            for(int j=0;j<count*3;j++){int a=j*4,ix=j*6;bool shard=j%3==1;float l=shard?.004f:.504f,r=shard?.496f:.996f;
                uv[a]=new Vector2(l,.006f);uv[a+1]=new Vector2(r,.006f);uv[a+2]=new Vector2(r,.994f);uv[a+3]=new Vector2(l,.994f);
                indices[ix]=a;indices[ix+1]=a+1;indices[ix+2]=a+2;indices[ix+3]=a;indices[ix+4]=a+2;indices[ix+5]=a+3;
            }
            mesh=new Mesh{name="Body attack spark batch"};mesh.MarkDynamic();mesh.vertices=verts;mesh.uv=uv;mesh.colors32=colors;mesh.triangles=indices;
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;draw=gameObject.AddComponent<MeshRenderer>();draw.sharedMaterial=mat;draw.receiveShadows=false;draw.shadowCastingMode=ShadowCastingMode.Off;draw.sortingLayerID=wearer.sortingLayerID;draw.sortingOrder=Mathf.Min(32767,wearer.sortingOrder+1);
            Sample(0,basePoint,h);
        }
        void LateUpdate(){if(sparks==null || Time.deltaTime<=0)return;float now=Time.time;if(now<=lastTime)return;lastTime=now;float t=elapsed+Time.deltaTime;bool valid=wearer && wearer.enabled && wearer.gameObject.activeInHierarchy;if(!valid)stop=true;
            Vector3 center=basePoint;float h=1f;if(!stop&&BornCount<sparks.Length)AttackBodyEmbers.Locate(wearer,knight,out center,out h);Sample(t,center,h);if(LiveCount==0&&(stop||BornCount==sparks.Length))Destroy(gameObject);}
        void Sample(float t,Vector3 center,float h){elapsed=t;LiveCount=0;for(int i=0;i<sparks.Length;i++){
                Spark p=sparks[i];if(!p.born && !stop && t>=p.at){p.born=true;p.birthH=h;p.start=center-basePoint+new Vector3(p.sx*h,p.sy*h,-.011f);sparks[i]=p;BornCount++;}
                int q=i*12;float dt=t-p.at;if(!p.born||dt>=p.life){for(int j=0;j<12;j++)colors[q+j]=new Color32(0,0,0,0);continue;}
                LiveCount++;float u=Mathf.Clamp01(dt/p.life);float ease=(1f-Mathf.Exp(-2.8f*dt))/2.8f;
                Vector3 pos=p.start+new Vector3(p.vx*ease+p.side*.10f*dt*dt,p.vy*ease+.19f*dt*dt,0)*p.birthH;
                float alpha=Mathf.Clamp01((1.0f-u)/.49f);float size=p.birthH*p.width*Mathf.Lerp(1f,.63f,u);float ang=p.rot+p.spin*dt;
                if(knight){
                    Quad(q,pos,size*2.65f,size*2.65f,0,new Color32(239,42,18,(byte)(59*alpha)));
                    Quad(q+4,pos,size*p.stretch,size,ang,new Color32((byte)Mathf.Lerp(255,202,u),(byte)(46+32*p.heat),(byte)(21+9*p.heat),(byte)(246*alpha)));
                    Quad(q+8,pos,size*.70f,size*.70f,0,new Color32(255,(byte)(113+38*p.heat),55,(byte)(232*alpha*Mathf.Lerp(1,.44f,u))));
                }else{
                    // Match the nearby motes in the EL recording: a peach core, a warm shard and a wider, dim red rim.
                    size*=1.82f;
                    float halo=size*3.20f,core=size*1.04f;
                    Quad(q,pos,halo,halo,0,new Color32(255,76,35,(byte)(96*alpha)));
                    Quad(q+4,pos,size*p.stretch,size,ang,new Color32((byte)Mathf.Lerp(255,223,u),(byte)(151+29*p.heat-18*u),(byte)(103+23*p.heat-15*u),(byte)(248*alpha)));
                    Quad(q+8,pos,core,core,0,new Color32(255,(byte)(211+23*p.heat),(byte)(171+24*p.heat),(byte)(249*alpha*Mathf.Lerp(1,.78f,u))));
                }
            }mesh.vertices=verts;mesh.colors32=colors;mesh.RecalculateBounds();draw.enabled=LiveCount>0;}
        void Quad(int j,Vector3 c,float w,float h,float a,Color32 col){float x=Mathf.Cos(a),y=Mathf.Sin(a);Vector3 r=new Vector3(x,y,0)*(w*.5f),u=new Vector3(-y,x,0)*(h*.5f);verts[j]=c-r-u;verts[j+1]=c+r-u;verts[j+2]=c+r+u;verts[j+3]=c-r+u;colors[j]=colors[j+1]=colors[j+2]=colors[j+3]=col;}
        void OnDestroy(){AttackBodyEmbers.Forget(this);if(mesh)Destroy(mesh);}
    }
}
