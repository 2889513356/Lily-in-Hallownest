using System;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // Video-guided host approximation, not decoded EL material parity.
    // Does not move actors, change animation speed, or extend damage windows.
    internal sealed class KnightGroundRebuiltFx : MonoBehaviour
    {
        internal const float Duration=1.0f;
        const int Frames=64, Columns=8, Layers=3;
        const int CellWidth=512, CellHeight=384, Pad=4;
        const int AtlasWidth=CellWidth*Columns, AtlasHeight=CellHeight*8;
        const float Extent=1.50f, Height=1.125f;
        static Texture2D[] textures;
        static Material[] prototypes;
        static float flameHeightFraction;
        static bool failed;
        Mesh[] meshes;
        Material[] instances;
        float started;
        int face=1;
        static readonly int FrameA=Shader.PropertyToID("_FrameA"),FrameB=Shader.PropertyToID("_FrameB"),FrameMix=Shader.PropertyToID("_FrameMix");
        // First-ever ground impact used to decode three 4096x3072 RGBA atlases
        // (144 MiB), scan 12.6M pixels and upload 144 MiB on the sword-contact
        // frame. The fx-trace 2026-11-10 18:13 session measured a 333 ms frame
        // (normal 4.2 ms) on attack=5; later impacts hit the static cache.
        // Warm() moves that one-time cost to plugin startup, away from any attack.
        static bool loadLogged;
        static bool LoadAssets(bool warm)
        {
            if(prototypes!=null)return true;
            if(failed)return false;
            var tt=new Texture2D[Layers];var mm=new Material[Layers];
            var watch=System.Diagnostics.Stopwatch.StartNew();
            long decodeMs=0,scanMs=0;
            try {
                var dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","fx");
                for(int k=0;k<Layers;k++){
                    var file=Path.Combine(dir,"knight_ground_rebuilt_"+k+".png");
                    tt[k]=new Texture2D(2,2,TextureFormat.RGBA32,false);
                    if(!LilyActor.LoadPngStatic(tt[k],File.ReadAllBytes(file)))throw new IOException(file);
                    if(tt[k].width!=AtlasWidth||tt[k].height!=AtlasHeight)throw new IOException("Ground atlas dimensions: "+file);
                    tt[k].name="KnightGroundRebuilt"+k;tt[k].wrapMode=TextureWrapMode.Clamp;tt[k].filterMode=FilterMode.Bilinear;
                    mm[k]=KnightLiveMaterial.CreateGroundMaterial(tt[k]);
                }
                decodeMs=watch.ElapsedMilliseconds;
                var pixels=tt[1].GetPixels32();float peak=0f;
                for(int y=0;y<AtlasHeight;y++)for(int x=0;x<AtlasWidth;x++)
                    if(pixels[y*AtlasWidth+x].a>=64)peak=Mathf.Max(peak,(y%CellHeight)-(Pad+.10f*(CellHeight-2*Pad)));
                flameHeightFraction=Mathf.Max(.01f,peak/CellHeight);
                scanMs=watch.ElapsedMilliseconds-decodeMs;
                // No further CPU reads; release readable texture copies after calibration.
                foreach(var t in tt)t.Apply(false,true);
                textures=tt;prototypes=mm;
                if(!loadLogged){
                    loadLogged=true;
                    ModLog.Info("Knight ground atlas ready warm="+warm+" decodeMs="+decodeMs+
                        " scanMs="+scanMs+" uploadAndTotalMs="+(watch.ElapsedMilliseconds-decodeMs-scanMs)+
                        " flameHeightFraction="+flameHeightFraction.ToString("F5"));
                }
                return true;
            } catch(Exception e){
                foreach(var m in mm)if(m!=null)Destroy(m);
                foreach(var t in tt)if(t!=null)Destroy(t);
                // A warm-up failure must not permanently disable the impact fx:
                // the renderer may not be ready during plugin Awake, so allow a retry.
                if(!warm)failed=true;
                ModLog.Warn("Ground rewrite assets failed warm="+warm+": "+e.Message);return false;
            }
        }
        /// <summary>Decode/cache the ground atlases during startup, not on the first fifth strike.</summary>
        internal static void Warm(){LoadAssets(true);}
        internal void Initialize(float bedWidth,float facing,MeshRenderer sorting)
        {
            bool fromCache=prototypes!=null;
            if(!LoadAssets(false)){Destroy(gameObject);return;}
            started=Time.time;face=facing>=0?1:-1;
            meshes=new Mesh[Layers];instances=new Material[Layers];
            // The new contact-light atlas and the unchanged smoke atlas use different reference heights.
            // Smoke calibration below is the pre-existing ground plane (.62 / .23020833), not a second flash multiplier.
            const float WidthFit=1.12f, HeightFraction=.83f, SmokeHeightFraction=.62f, SmokeAtlasFraction=.23020833f;
            float w=bedWidth*Extent*CellWidth/(CellWidth-2f*Pad)*WidthFit,h=bedWidth*Height*CellHeight/(CellHeight-2f*Pad);
            var lily=LilyActor.Instance;var body=lily!=null?lily.GetComponent<MeshRenderer>():null;
            float bodyHeight=body!=null&&body.bounds.size.y>.01f?body.bounds.size.y:0f;
            if(bodyHeight>0)h=bodyHeight*HeightFraction/flameHeightFraction;
            else ModLog.Warn("Ground video fit: Lily body unavailable; retaining source height");
            int order=sorting!=null?sorting.sortingOrder:0;int layer=sorting!=null?sorting.sortingLayerID:0;
            for(int k=0;k<Layers;k++){
                var go=new GameObject("GroundRebuilt-"+k);go.layer=gameObject.layer;go.transform.SetParent(transform,false);
                go.transform.localPosition=new Vector3(0,0,-.002f-k*.0004f);
                var mesh=new Mesh{name=go.name};meshes[k]=mesh;
                // Sparks have an independent rise; short flame height must not flatten them.
                float layerHeight=h;
                if(bodyHeight>0){
                    if(k==0)layerHeight=bodyHeight*SmokeHeightFraction/SmokeAtlasFraction;
                    else if(k==2)layerHeight=bodyHeight*4f;
                }
                float bottom=-layerHeight*(Pad+.10f*(CellHeight-2*Pad))/CellHeight;
                mesh.vertices=new[]{new Vector3(-w*.5f,bottom,0),new Vector3(w*.5f,bottom,0),new Vector3(w*.5f,bottom+layerHeight,0),new Vector3(-w*.5f,bottom+layerHeight,0)};
                mesh.triangles=new[]{0,1,2,0,2,3};
                float left=face>0?0f:1f,right=1f-left;
                mesh.uv=new[]{new Vector2(left,0),new Vector2(right,0),new Vector2(right,1),new Vector2(left,1)};mesh.RecalculateBounds();
                go.AddComponent<MeshFilter>().sharedMesh=mesh;var mr=go.AddComponent<MeshRenderer>();
                instances[k]=new Material(prototypes[k]);mr.sharedMaterial=instances[k];mr.sortingLayerID=layer;mr.sortingOrder=order+1+k;
            }
            Render(0);
            ModLog.Info("Knight ground VIDEO v2: single-pass frame interpolation; bed="+bedWidth+" face="+face+" flame="+(h*flameHeightFraction)+" body="+bodyHeight+" duration="+Duration+" widthFit="+WidthFit+" heightFraction="+HeightFraction+" atlasFraction="+flameHeightFraction.ToString("F5")+"; fromCache="+fromCache+" frame="+Time.frameCount+"; visual acceptance pending");
        }
        static Vector4 FrameRect(int f){return new Vector4((f%Columns)/8f+.5f/AtlasWidth,1-(f/Columns+1)/8f+.5f/AtlasHeight,1f/8f-1f/AtlasWidth,1f/8f-1f/AtlasHeight);}
        void Render(float age)
        {
            float f=Mathf.Clamp01(age/Duration)*(Frames-1);int a=Mathf.FloorToInt(f);
            var ra=FrameRect(a);var rb=FrameRect(Mathf.Min(Frames-1,a+1));
            for(int k=0;k<Layers;k++){instances[k].SetVector(FrameA,ra);instances[k].SetVector(FrameB,rb);instances[k].SetFloat(FrameMix,f-a);}
        }
        void LateUpdate(){if(meshes==null)return;float age=Time.time-started;if(age>=Duration){Destroy(gameObject);return;}Render(age);}
        void OnDestroy(){if(meshes!=null)foreach(var m in meshes)if(m!=null)Destroy(m);if(instances!=null)foreach(var m in instances)if(m!=null)Destroy(m);}
    }
}
