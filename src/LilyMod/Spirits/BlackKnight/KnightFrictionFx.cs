using System;
using UnityEngine;
namespace LilyMod {
// PS_S5000_E_03: separate from E_01 Dust and E_02 ground flames.
// Geometry/schedule/curves come from the export. Local halo + warm display
// colours approximate EL bloom/tonemapping, measured from the user's reference.
internal sealed class KnightFrictionFx : MonoBehaviour {
    const int Capacity=KnightFrictionMath.PerCue*2;
    const int Quads=Capacity*3;
    const float Unit=.004416f; // same physical scale as the rendered knight, not 4x blade presentation
    struct Particle { public Vector3 origin,velocity; public float birth,life,size; public bool active; }
    Particle[] particles=new Particle[Capacity];
    Vector2[,] parents=new Vector2[2,5];
    int[] next=new int[2];
    Vector3[] vertices=new Vector3[Quads*4];
    Color[] colors=new Color[Quads*4];
    Vector2[] uv=new Vector2[Quads*4];
    int[] triangles=new int[Quads*6];
    KnightActor owner; MeshRenderer sorting,renderer; Mesh mesh; Material material; Texture2D texture;
    int generation,lastAdvancedFrame=-1; float[] cues; float clock; bool stopped;
    System.Random random;
    static int diagnosticInstances;
    bool diagnose,loggedBirth,loggedDraw,loggedPoseFailure;
    void OnWillRenderObject(){
        var camera=Camera.current;
        if(!diagnose||loggedDraw||camera==null||renderer==null||!renderer.enabled)return;
        loggedDraw=true;ModLog.Info("Knight friction DRAW camera="+camera.name+" layer="+gameObject.layer+" order="+renderer.sortingOrder+" z="+transform.position.z+" bounds="+renderer.bounds+" shader="+material.shader.name+" supported="+material.shader.isSupported);
    }
    public static KnightFrictionFx Create(KnightActor actor,MeshRenderer source,bool stand,int token) {
        if(actor==null||source==null)return null;
        var go=new GameObject("KnightFifthFriction");go.layer=actor.gameObject.layer;
        // Same scene lifecycle as the persistent actor; owner loss explicitly cleans up.
        if(Application.isPlaying)DontDestroyOnLoad(go);
        var fx=go.AddComponent<KnightFrictionFx>();
        try {fx.Init(actor,source,stand,token);return fx;}
        catch(Exception e){ModLog.Warn("Knight friction init failed: "+e);Destroy(go);return null;}
    }
    void Init(KnightActor actor,MeshRenderer source,bool stand,int token) {
        owner=actor;sorting=source;generation=token;random=new System.Random(unchecked(token*7919+193));
        diagnose=diagnosticInstances++<8;
        cues=stand?KnightFrictionData.StandCues:KnightFrictionData.MoveCues;
        transform.position=new Vector3(0,0,actor.transform.position.z);
        for(int c=0;c<2;c++)for(int j=0;j<5;j++)parents[c,j]=new Vector2(Range(KnightFrictionData.LocationMin[0],KnightFrictionData.LocationMax[0]),Range(KnightFrictionData.LocationMin[2],KnightFrictionData.LocationMax[2]));
        // A single atlas/mesh draw keeps each halo, warm body and core co-located.
        texture=new Texture2D(64,32,TextureFormat.RGBA32,false,false){name="FrictionHardAndSoft",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
        var pixels=new Color32[64*32];
        for(int y=0;y<32;y++)for(int x=0;x<64;x++){
            float dx=((x%32)+.5f)/16f-1f,dy=(y+.5f)/16f-1f,r=Mathf.Sqrt(dx*dx+dy*dy);
            // Reference: filled incandescent streaks, not hard elliptical outlines.
            // A continuous centre-to-edge profile also softens the elongated tips.
            float a=x<32?Mathf.Pow(Mathf.Clamp01(1f-r*r),1.35f):Mathf.Pow(Mathf.Clamp01(1f-r*r),2.4f);
            pixels[y*64+x]=new Color32(255,255,255,(byte)(a*255));
        }
        texture.SetPixels32(pixels);texture.Apply(false,true);
        var shader=Shader.Find("Sprites/Default");if(shader==null)throw new InvalidOperationException("Missing translucent sprite shader");
        material=new Material(shader){name="KnightFrictionWarmOnly",mainTexture=texture};material.SetColor("_Color",Color.white);
        mesh=new Mesh{name="KnightFrictionMesh"};mesh.MarkDynamic();
        gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;renderer=gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
        renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;renderer.receiveShadows=false;
        renderer.sortingLayerID=source.sortingLayerID;renderer.sortingOrder=source.sortingOrder;
        for(int q=0;q<Quads;q++){int v=q*4,t=q*6;float lo=q%3==0?.5f:0f,hi=lo+.5f;
            uv[v]=new Vector2(lo,0);uv[v+1]=new Vector2(hi,0);uv[v+2]=new Vector2(hi,1);uv[v+3]=new Vector2(lo,1);
            triangles[t]=v;triangles[t+1]=v+1;triangles[t+2]=v+2;triangles[t+3]=v;triangles[t+4]=v+2;triangles[t+5]=v+3;
        }
        mesh.vertices=vertices;mesh.uv=uv;mesh.colors=colors;mesh.triangles=triangles;renderer.enabled=false;
        ModLog.Info("Knight E_03 friction ready: cues="+cues[0]+","+cues[1]+" count=104 warm-only Weapon_01");
    }
    float Range(float lo,float hi)=>lo+(hi-lo)*(float)random.NextDouble();
    public void StopEmission(){stopped=true;}
    // Called after the actor's pose update, before main-blade/impact callbacks.
    public void Advance(float previous,float current,float playbackRate) {
        if(stopped||owner==null||generation!=owner.StrikeGeneration)return;
        float rate=Mathf.Max(.001f,playbackRate),dt=Mathf.Max(0,current-previous)/rate;clock+=dt;
        for(int c=0;c<2;c++)while(next[c]<KnightFrictionMath.PerCue){
            int index=next[c];float time=KnightFrictionMath.Birth(cues[c],index);if(time>current)break;next[c]++;
            float born=clock-(current-time)/rate;
            if(clock-born>KnightFrictionData.LifeMax)continue;
            Vector3 at,xAxis,yAxis;
            Vector2 parent=parents[c,random.Next(5)];
            if(!owner.SampleFrictionPose(time,parent.x,parent.y,out at,out xAxis,out yAxis)){
                if(diagnose&&!loggedPoseFailure){loggedPoseFailure=true;ModLog.Warn("Knight friction pose unavailable at track="+time);}continue;}
            if(diagnose&&!loggedBirth){loggedBirth=true;ModLog.Info("Knight friction BIRTH at="+at+" actor="+owner.transform.position+" track="+time+" rate="+rate);}
            float vx=Range(KnightFrictionData.VelocityMin[0],KnightFrictionData.VelocityMax[0]);
            float vy=Range(KnightFrictionData.VelocityMin[2],KnightFrictionData.VelocityMax[2]);
            particles[c*KnightFrictionMath.PerCue+index]=new Particle{origin=at,velocity=(xAxis*vx+yAxis*vy)*Unit*KnightFrictionData.NotifyScale,birth=born,life=Range(.5f,1f),size=Range(1.5f,2f)*Unit*KnightFrictionData.NotifyScale,active=true};
        }
        lastAdvancedFrame=Time.frameCount;Draw();
        if(next[0]==KnightFrictionMath.PerCue&&next[1]==KnightFrictionMath.PerCue)stopped=true;
    }
    void LateUpdate(){
        if(owner==null){Destroy(gameObject);return;}
        if(!LilyPlugin.AttackFx){Destroy(gameObject);return;}
        if(stopped && lastAdvancedFrame!=Time.frameCount){clock+=Time.deltaTime;Draw();}
    }
    void Draw(){
        bool any=false;Array.Clear(colors,0,colors.Length);
        for(int i=0;i<Capacity;i++){var p=particles[i];if(!p.active)continue;float age=clock-p.birth,t=age/p.life;if(age<0||t>=1)continue;any=true;
            float g=KnightFrictionData.Gravity*Unit; // source acceleration is world-space, not bone-rotated
            var position=p.origin+new Vector3(KnightFrictionMath.Travel(p.velocity.x,0,KnightFrictionData.Drag,age),KnightFrictionMath.Travel(p.velocity.y,g,KnightFrictionData.Drag,age),0);
            var v=new Vector2(KnightFrictionMath.Velocity(p.velocity.x,0,KnightFrictionData.Drag,age),KnightFrictionMath.Velocity(p.velocity.y,g,KnightFrictionData.Drag,age));
            Vector2 axis=v.sqrMagnitude>1e-8f?v.normalized:Vector2.up;
            float w=p.size*KnightFrictionMath.Sample(KnightFrictionData.Size,2,0,t),h=p.size*KnightFrictionMath.Sample(KnightFrictionData.Size,2,1,t);
            float alpha=KnightFrictionMath.Sample(KnightFrictionData.Color,4,3,t);
            float energy=KnightFrictionMath.Sample(KnightFrictionData.Color,4,0,t)/50f;
            // Reference screenshot warm bodies median (240,175,138), brightest cores
            // (255,199,168). HDR-to-display is explicitly an approximation, not Dust's ramp.
            // Preserve the HDR bright plateau instead of multiplying alpha by
            // a second linear energy fade. Width compensation is host-only: at
            // HK camera scale the source's 1.5-unit core otherwise becomes subpixel.
            float fade=alpha*(1f-Mathf.Exp(-energy*7.5f));
            // Screenshot comparison 2026-11-08: keep the requested 3x base,
            // but shorten the pointed leaves and fill them with a broad warm core.
            // This is a host display fit, not a claim of recovered EL material values.
            const float presentationScale=3f;
            w*=1.65f*presentationScale;h*=presentationScale*.78f;
            float cooling=Mathf.Clamp01((t-.30f)/.70f);
            Color body=Color.Lerp(new Color(1f,.46f,.14f),new Color(.86f,.14f,.025f),cooling);
            Color core=Color.Lerp(new Color(1f,.82f,.53f),new Color(1f,.36f,.075f),cooling);
            SetQuad(i*3,position,axis,w*3.8f,h*1.28f,new Color(1f,.32f,.085f,fade*.46f));
            body.a=fade;SetQuad(i*3+1,position,axis,w,h,body);
            core.a=fade;SetQuad(i*3+2,position,axis,w*.78f,h*.94f,core);
        }
        renderer.enabled=any;if(any){mesh.vertices=vertices;mesh.colors=colors;mesh.RecalculateBounds();}
        // Keep the actor's sorting band: lowering order lets HK background buildings cover sparks.
        // World-space particle XY stays fixed; only camera depth follows the actor.
        if(sorting!=null){renderer.sortingLayerID=sorting.sortingLayerID;renderer.sortingOrder=sorting.sortingOrder;
            var depth=transform.position;depth.z=sorting.transform.position.z;transform.position=depth;}
        if(stopped&&!any)Destroy(gameObject);
    }
    void SetQuad(int q,Vector3 at,Vector2 axis,float width,float length,Color color){
        var along=new Vector3(axis.x,axis.y,0)*length*.5f;var across=new Vector3(-axis.y,axis.x,0)*width*.5f;
        at.z=0;int k=q*4;vertices[k]=at-along-across;vertices[k+1]=at-along+across;vertices[k+2]=at+along+across;vertices[k+3]=at+along-across;
        colors[k]=colors[k+1]=colors[k+2]=colors[k+3]=color;
    }
    void OnDestroy(){if(mesh!=null)Destroy(mesh);if(material!=null)Destroy(material);if(texture!=null)Destroy(texture);}
}
}
