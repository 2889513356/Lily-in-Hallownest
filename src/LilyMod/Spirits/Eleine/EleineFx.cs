using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LilyMod
{
    // Cooked RawDistribution table sampler. Random ranges are sampled once per particle.
    internal sealed class FxCurve
    {
        readonly int dim,stride,sub; readonly float scale,bias; readonly float[] values;
        public FxCurve(int d,int s,int u,float k,float b,float[] v) { dim=d;stride=s;sub=u;scale=k;bias=b;values=v; }
        public float At(float time,float random=0.5f,int axis=0)
        {
            int count=values.Length/stride; if(count==0)return 0;
            float x=Mathf.Clamp((time-bias)*scale,0,count-1); int i=(int)x,j=Math.Min(i+1,count-1); axis=Math.Min(axis,dim-1);
            float a=values[i*stride+axis],b=values[j*stride+axis];
            if(sub>0) { a=Mathf.Lerp(a,values[i*stride+sub+axis],random); b=Mathf.Lerp(b,values[j*stride+sub+axis],random); }
            return Mathf.Lerp(a,b,x-i);
        }
        // Exact integral of the cooked piecewise-linear lookup, including clamped tails.
        internal float Integral(float from,float to,float random=.5f,int axis=0)
        {
            if(to<=from)return 0;
            int count=values.Length/stride;
            if(count<=1 || scale<=0)return At(from,random,axis)*(to-from);
            double sum=0;float left=from;
            for(int k=0;k<count;k++) {
                float boundary=bias+k/scale;
                if(boundary<=left)continue;
                float right=Math.Min(to,boundary);
                sum+=(At(left,random,axis)+At(right,random,axis))*.5*(right-left);
                left=right;if(left>=to)return (float)sum;
            }
            return (float)(sum+At(left,random,axis)*(to-left));
        }
        public Vector3 V(float t,float r) { return new Vector3(At(t,r,0),At(t,r,1),At(t,r,2)); }
    }
    internal sealed class FxCastEvent
    {
        public float time,rotation;
        public int system;
        public bool attach;
        public Vector3 offset,scale;
    }
    internal sealed class FxLayer
    {
        public string name,texture,dissolveTexture;
        // Witch-only source metadata. Other skills retain their existing renderer.
        public bool witchNative,additive; public int sourceOrder,materialMode;
        public Vector4 radialSettings,speedSettings;
        public FxCurve gpuColor,gpuAlpha,gpuSize,gpuSubImage;
        public float ribbonStep;
        public Vector3 acceleration,emitterOrigin;
        public bool velocityAligned,sphereSurface,sphereHasVelocity;
        public bool spherePositiveXOnly,sphereZeroY,scaleBySpeed,randomFlipUV;
        public Vector2 sizeSpeedMax;
        public FxCurve rateScale,orbitOffset,orbitRotation,orbitRate,sphereRadius,sphereVelocity,sphereCenter;
        public bool radial,distortion,local,mesh,bottomPivot,ribbon,killOnStop;
        public float duration,delay,pivotY; public bool flipU; public int loops,tiles,atlasSize;
        public float[] burstTimes; public int[] burstCounts;
        public FxCurve rate,life,size,velocity,location,color,alpha,sizeLife,rotation,rotationRate,meshRotation,meshRotationRate,subImage,dissolve,edge,panX,panY,colorScale,alphaScale,drag;
    }

    // Separate renderer for Eleine; never changes the knight FX or attack timing.
    // Material masks are baked offline and shared. They remain approximations of
    // stripped UE shader graphs; refraction and UE bloom are not reproduced.
    public sealed class EleineFx : MonoBehaviour
    {
        const float Units=.005f;
        sealed class Part
        {
            public FxLayer layer; public bool flipU,flipV; public float born,life,random,rotation,rotationRate,ribbonSpan;
            public Vector3 position,velocity,size,orbitOffset,orbitRotation,orbitRate;
            public Matrix4x4 basis=Matrix4x4.identity;
            public GameObject go; public Mesh mesh;
            public MeshRenderer renderer; public Material material;
            public readonly Vector3[] verts=new Vector3[4]; public readonly Vector2[] uv=new Vector2[4];
            public readonly Color[] colors=new Color[4]; public int materialFrame=-1;
            // Glowing-tube rods: a narrow additive child mesh sharing this particle's
            // transform, so the hot centreline can never drift off the coloured body.
            public Mesh coreMesh; public MeshRenderer coreRenderer;
            public readonly Vector3[] coreVerts=new Vector3[4]; public readonly Color[] coreColors=new Color[4];
            // Scene-local darkening: additive rods cannot hold hue over bright rock,
            // so each rod tints the backdrop behind itself instead of relying on the
            // (much larger, much fainter) smoke sheet.
            public Mesh darkMesh; public MeshRenderer darkRenderer;
            public readonly Vector3[] darkVerts=new Vector3[4]; public readonly Color[] darkColors=new Color[4];
        }
        FxLayer[] layers; float start,stopAt; bool stopped;
        readonly DashEmissionWindow dashStars=new DashEmissionWindow();
        int dashAuditId,dashStarBirths;
        static int dashAuditSequence;
        public void EndDashStars() {
            if(systemId!=101)return;
            dashStars.End(Mathf.Max(0,Time.time-start));
            if(dashAuditId>0 && dashAuditId<=8)ModLog.Info("DashStarAudit end id="+dashAuditId+" time="+dashStars.EndTime.ToString("F4")+" born="+dashStarBirths);
        }
        int systemId;
        bool movementReported, knightGround, groundReported;
        KnightActor dustOwner;
        int dustSegment, dustGeneration;
        Vector3 dustOriginOffset;
        internal void FollowKnightDustOrigin(KnightActor knight, int segment, Vector3 pivot)
        {
            dustOwner = knight; dustSegment = segment; dustGeneration = knight.StrikeGeneration;
            dustOriginOffset = pivot - knight.BladeEffectAnchor(segment);
        }
        readonly HashSet<string> reportedLayers=new HashSet<string>();
        Matrix4x4 spawnBasis;
        float[] credits; int[] burstIndex, emitterCycles; Vector3 lastPosition;
        readonly List<Part> parts=new List<Part>();
        static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();
        public static void Preload()
        {
            WitchNativeMaterial.Warm();
            foreach(int system in new[]{0,2,3})
                foreach(var layer in EleineFxData.Systems[system])
                    if(!layer.distortion) SharedMaterial(layer.texture);
        }
        public static void ReleaseResources()
        {
            foreach(var m in materials.Values)if(m!=null)Destroy(m);
            foreach(var t in textures.Values)if(t!=null)Destroy(t);
            materials.Clear();textures.Clear();KnightWarmEmber.Release();DashGlowMaterial.Release();DashSparkRebuiltFx.ReleaseResources();WitchNativeMaterial.Release();
        }
        static Shader additiveShader; static bool additiveProbed;
        static Shader Additive()
        {
            if(!additiveProbed) {
                additiveProbed=true;
                additiveShader=Shader.Find("Legacy Shaders/Particles/Additive");
                if(additiveShader==null)additiveShader=Shader.Find("Particles/Additive");
                if(additiveShader==null)additiveShader=Shader.Find("Mobile/Particles/Additive");
                ModLog.Info("Eleine FX additive shader="+(additiveShader!=null?additiveShader.name:"unavailable"));
            }
            return additiveShader;
        }
        // The halo is alpha-blended for the same reason as the body: additive
        // magenta over Hollow Knight's blue-grey rock raises blue faster than red
        // and reads as a grey-violet slab. Tinting keeps the glow pink.
        static Material SharedHaloMaterial(string name)
        {
            string key="halo:"+name;
            if(materials.TryGetValue(key,out var m))return m;
            var texture=Texture(name);if(texture==null)return null;
            m=new Material(Shader.Find("Sprites/Default")){mainTexture=texture};
            materials[key]=m;return m;
        }
        // Dark underlay behind each rod. Alpha-blended so it actually removes light
        // from the backdrop (additive can only add), which is the only way additive
        // magenta keeps its hue over Hollow Knight's bright rock.
        static Material SharedShadeMaterial(string name)
        {
            string key="shade:"+name;
            if(materials.TryGetValue(key,out var m))return m;
            var texture=Texture(name);if(texture==null)return null;
            m=new Material(Shader.Find("Sprites/Default")){mainTexture=texture};
            materials[key]=m;return m;
        }
        // The rod BODY is alpha-blended, not additive. Additive pink over Hollow
        // Knight's relatively bright rock can only add to the background, so every
        // channel rises and the bed reads pale; an alpha-blended body replaces the
        // background and keeps the capture's saturated magenta/purple. The narrow
        // additive core (hibana_glow) still supplies the white-hot centre.
        static Material SharedBodyMaterial(string name)
        {
            string key="body:"+name;
            if(materials.TryGetValue(key,out var m))return m;
            var texture=Texture(name);if(texture==null)return null;
            m=new Material(Shader.Find("Sprites/Default")){mainTexture=texture};
            materials[key]=m;return m;
        }
        static Material SharedMaterial(string name)
        {
            if(materials.TryGetValue(name,out var m))return m;
            var texture=Texture(name);if(texture==null)return null;
            if(name=="knight_dust_cooked") {
                try { m=KnightLiveMaterial.CreateDustMaterial(texture); }
                catch(Exception e) { ModLog.Warn("Knight Dust material failed: "+e.Message);return null; }
                materials[name]=m;return m;
            }
            if(name=="movement_dash_spark_hdr" || name=="movement_dash_feather_hdr") {
                try { m=DashGlowMaterial.Create(texture,name=="movement_dash_feather_hdr"); }
                catch(Exception e) {
                    ModLog.Warn("Dash glow fallback: "+e.Message);
                    m=new Material(Shader.Find("Sprites/Default")){mainTexture=Texture(name=="movement_dash_feather_hdr"?"movement_t_hane_a2":"movement_dash_spark_original")};
                }
                materials[name]=m;return m;
            }
            // MI_BallHard is an unlit emissive ball (RadialGradientDensity 16);
            // its neon build-up comes from additive stacking, so both the hard
            // core disc and its soft bloom underlay render additively.
            // MI_Aura / MI_Aura02 override M_Aura to BLEND_Additive; their single
            // exported mask is rendered additively here (NomalTex flow omitted).
            var shader=name=="heal_t_pray_glow"||name=="heal_t_ballsoft_g"||name=="knight_t_ballhard"||name=="knight_t_ballhard_soft"||name=="knight_t_rod"||name=="knight_t_rod_soft"||name.StartsWith("aura_t_")?Additive():null;
            m=new Material(shader!=null?shader:Shader.Find("Sprites/Default")){mainTexture=texture};
            materials[name]=m;return m;
        }
        MeshRenderer sortingSource;
        public static EleineFx Create(Transform owner,int system,MeshRenderer sorting,float duration,float tailLifetime=2f)
        {
            var go=new GameObject("EleineFX-"+system); go.transform.SetParent(owner,false);
            var fx=go.AddComponent<EleineFx>(); fx.layers=EleineFxData.Systems[system];
            fx.systemId=system;
            fx.spawnBasis=go.transform.localToWorldMatrix;
            // Finite safety lifetime, independent of emitter update/parent teardown.
            // Source ordinary particles live at most 1.2s after emission.
            Destroy(go,float.IsPositiveInfinity(duration)?3f:duration+tailLifetime);
            fx.credits=new float[fx.layers.Length];fx.burstIndex=new int[fx.layers.Length];
            fx.emitterCycles=new int[fx.layers.Length];
            fx.sortingSource=sorting; fx.start=Time.time;fx.stopAt=duration;fx.lastPosition=go.transform.position;
            return fx;
        }
        internal static EleineFx CreateShadowWarp(Transform owner,MeshRenderer sorting,float duration)
        {
            var fx=Create(owner,2,sorting,duration);
            // Same source particle asset, but no Eleine screenshot-tuned scale override.
            fx.systemId=2182;
            return fx;
        }
        internal static EleineFx CreateShadowShards(Transform owner,MeshRenderer sorting)
        {
            var fx=Create(owner,2,sorting,.4f);
            fx.layers=ShadowBladeData.Shards;fx.systemId=2182;
            fx.credits=new float[fx.layers.Length];fx.burstIndex=new int[fx.layers.Length];fx.emitterCycles=new int[fx.layers.Length];
            return fx;
        }
        internal static EleineFx CreateKnightDust(Transform owner,int segment,MeshRenderer sorting)
        {
            var fx=Create(owner,2,sorting,.5f);
            var sets=new[]{KnightParticleData.A,KnightParticleData.B,KnightParticleData.C,KnightParticleData.D,KnightParticleData.E_01};
            fx.layers=sets[Mathf.Clamp(segment,0,4)];fx.systemId=2182;
            fx.credits=new float[fx.layers.Length];fx.burstIndex=new int[fx.layers.Length];fx.emitterCycles=new int[fx.layers.Length];
            return fx;
        }
        // The ground hit is not an ordinary long-lived Cascade emitter anymore.
        // Its own renderer is authored around the twelve original attack_E frames:
        // short, irregular violet needles, a brief molten contact line, red debris
        // and only a few isolated motes. The sword arc and damage are untouched.
        // Ground-impact sprites are rendered in world units by their own mesh;
        // the caller supplies the blade-bed span separately, not a transform scale.
        internal static MonoBehaviour CreateKnightGround(Transform owner,MeshRenderer sorting,float bedWidth,float facing)
        {
            var go=new GameObject("KnightGroundImpactFX");
            go.layer=sorting!=null?sorting.gameObject.layer:owner.gameObject.layer;
            go.transform.position=owner.position;
            var fx=go.AddComponent<KnightGroundRebuiltFx>();
            fx.Initialize(Mathf.Clamp(bedWidth,2f,6f),facing,sorting);
            Destroy(go,KnightGroundRebuiltFx.Duration+.15f);
            return fx;
        }
        public static EleineFx CreateMovement(Transform owner,int system,MeshRenderer sorting)
        {
            var go=new GameObject("LilyMovementFX-"+system);
            // CA_Dodge/CA_JumpAir explicitly attach to Feet. EmitterOrigin provides height.
            go.layer=owner.gameObject.layer;
            go.transform.position=owner.position+new Vector3(0,0,-.02f);
            go.transform.localScale=new Vector3(LilyActor.Instance.SpiritFacing,1,1);
            if(system==1)go.transform.SetParent(owner,true);
            var fx=go.AddComponent<EleineFx>();
            // Independent reconstruction owns dash stars. Never run both renderers.
            fx.layers=system==1?MovementFxData.Systems[system].Where(l=>l.texture!="movement_t_kirakira_g").ToArray():MovementFxData.Systems[system];fx.systemId=100+system;
            fx.spawnBasis=go.transform.localToWorldMatrix;fx.credits=new float[fx.layers.Length];
            fx.burstIndex=new int[fx.layers.Length];fx.emitterCycles=new int[fx.layers.Length];
            fx.sortingSource=sorting;fx.start=Time.time;fx.stopAt=float.PositiveInfinity;
            fx.lastPosition=go.transform.position;
            if(system==1) {
                fx.dashAuditId=++dashAuditSequence;
                if(fx.dashAuditId<=8)ModLog.Info("DashStarAudit emission-boundary-v1 id="+fx.dashAuditId+" frame="+Time.frameCount+" mvid="+typeof(EleineFx).Module.ModuleVersionId);
            }
            ModLog.Info("MovementFX spawn system="+system+" anchor="+go.transform.position+" layers="+fx.layers.Length);
            Destroy(go,4f);return fx;
        }
        // Heal uses the same source-centimetre conversion as Lily movement,
        // without movement's enlarged visual geometry or star replacements.
        internal static EleineFx CreateHeal(Transform owner,MeshRenderer sorting,bool execute)
        {
            var go=new GameObject(execute?"LilyHeal-Execute":"LilyHeal-Charge");
            go.layer=sorting!=null?sorting.gameObject.layer:owner.gameObject.layer;
            go.transform.position=owner.position;
            go.transform.SetParent(owner,true);
            var fx=go.AddComponent<EleineFx>();
            fx.layers=HealFxData.Systems[execute?1:0];fx.systemId=execute?201:200;
            fx.spawnBasis=go.transform.localToWorldMatrix;fx.sortingSource=sorting;
            fx.credits=new float[fx.layers.Length];fx.burstIndex=new int[fx.layers.Length];
            fx.emitterCycles=new int[fx.layers.Length];fx.start=Time.time;
            fx.stopAt=float.PositiveInfinity;fx.lastPosition=go.transform.position;
            Destroy(go,3f);return fx;
        }
        public void Stop(bool immediate=false)
        {
            if(stopped) { if(immediate)Destroy(gameObject); return; }
            stopped=true; transform.SetParent(null,true);
            for(int i=parts.Count-1;i>=0;i--)
                if(parts[i].layer.killOnStop) { Dispose(parts[i]);parts.RemoveAt(i); }
            if(immediate)Destroy(gameObject);
        }
        static Texture2D Texture(string name)
        {
            if(textures.TryGetValue(name,out var t))return t;
            if(name=="knight_dust_cooked")return Texture("knight_t_hahen_g");
            // Dash-only bloom compensation: do not alter shared jump/feather textures.
            if(name=="dash_star") {
                // User-selected anime silhouette: solid five-point star, no sparkle rays.
                const int n=256;
                var points=new Vector2[10];
                for(int k=0;k<10;k++) {
                    float angle=(90+k*36)*Mathf.Deg2Rad,r=k%2==0?.49f:.235f;
                    points[k]=new Vector2(Mathf.Cos(angle)*r,Mathf.Sin(angle)*r);
                }
                var mask=new float[n*n];var blur=new float[n*n];var glow=new float[n*n];
                for(int y=0;y<n;y++)for(int x=0;x<n;x++) {
                    float coverage=0;
                    for(int sy=0;sy<2;sy++)for(int sx=0;sx<2;sx++) {
                        float px=(x+(sx+.5f)/2)/n*2-1,py=(y+(sy+.5f)/2)/n*2-1;
                        bool inside=false;
                        for(int a=0,b=9;a<10;b=a++) {
                            var pa=points[a];var pb=points[b];
                            if((pa.y>py)!=(pb.y>py) && px<(pb.x-pa.x)*(py-pa.y)/(pb.y-pa.y)+pa.x)inside=!inside;
                        }
                        if(inside)coverage+=.25f;
                    }
                    mask[y*n+x]=coverage;
                }
                const int radius=24;const float sigma=10f;
                float sum=0;var kernel=new float[radius*2+1];
                for(int k=-radius;k<=radius;k++){float weight=Mathf.Exp(-k*k/(2*sigma*sigma));kernel[k+radius]=weight;sum+=weight;}
                for(int y=0;y<n;y++)for(int x=0;x<n;x++) {
                    float value=0;for(int k=-radius;k<=radius;k++)value+=mask[y*n+Mathf.Clamp(x+k,0,n-1)]*kernel[k+radius];
                    blur[y*n+x]=value/sum;
                }
                for(int y=0;y<n;y++)for(int x=0;x<n;x++) {
                    float value=0;for(int k=-radius;k<=radius;k++)value+=blur[Mathf.Clamp(y+k,0,n-1)*n+x]*kernel[k+radius];
                    glow[y*n+x]=value/sum;
                }
                var pixels=new Color[n*n];
                for(int i=0;i<pixels.Length;i++) {
                    float core=mask[i],halo=glow[i];
                    float highlight=Mathf.Clamp01((float)(i/n)/n);
                    var fill=new Color(1,Mathf.Lerp(.83f,.97f,highlight),Mathf.Lerp(.22f,.62f,highlight),1);
                    var tint=Color.Lerp(new Color(1,.78f,.06f,1),fill,core);
                    tint.a=core+(1-core)*Mathf.Clamp01(halo*1.3f);
                    pixels[i]=tint;
                }
                t=new Texture2D(n,n,TextureFormat.RGBA32,false);t.SetPixels(pixels);
                t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;t.Apply(false,true);
                textures[name]=t;return t;
            }
            if(name=="dash_streak") {
                const int n=128;
                t=new Texture2D(n,n,TextureFormat.RGBA32,false);
                var pixels=new Color[n*n];
                for(int y=0;y<n;y++)for(int x=0;x<n;x++) {
                    float px=(x+.5f)/n*2-1,py=(y+.5f)/n*2-1;
                    float r2=px*px+py*py;
                    if(name=="dash_streak") {
                        // Long axis is Y (PSA_Velocity); tapered luminous core plus soft skirt.
                        float taper=Mathf.Pow(Mathf.Max(0,1-py*py),2);
                        float core=Mathf.Exp(-px*px*65)*taper;
                        float halo=Mathf.Exp(-px*px*7-py*py*3)*.52f;
                        pixels[y*n+x]=new Color(1, .985f,.94f,Mathf.Clamp01(core*1.8f+halo)*Mathf.Clamp01((1-Mathf.Abs(py))*10));
                    }
                }
                t.SetPixels(pixels);t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;
                t.Apply(false,true);textures[name]=t;return t;
            }
            string path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin",name.StartsWith("shadow_")?"shadow":(name.StartsWith("movement_") || name.StartsWith("knight_") || name.StartsWith("heal_"))?"fx":"eleine",(name.StartsWith("shadow_")?name.Substring(7):name)+".png");
            if(!File.Exists(path)) { ModLog.Warn("Eleine FX missing texture: "+name); textures[name]=null;return null; }
            bool dashPacked=name=="movement_dash_spark_hdr" || name=="movement_dash_feather_hdr";
            t=new Texture2D(2,2,TextureFormat.RGBA32,false,dashPacked); LilyActor.LoadPngStatic(t,File.ReadAllBytes(path));
            t.wrapMode=dashPacked||name.StartsWith("fxb_")||name.StartsWith("heal_")?TextureWrapMode.Clamp:TextureWrapMode.Repeat;
            if(dashPacked)t.filterMode=FilterMode.Bilinear;
            t.Apply(false,true); textures[name]=t;return t;
        }
        void LateUpdate() { Advance(Time.time-start,Time.deltaTime); }
        internal void Advance(float elapsed,float dt)
        {
            if(layers==null)return;
            if(LilyActor.Instance==null || (systemId<100 && LilyActor.Instance.SpiritUnavailable)) { Destroy(gameObject); return; }
            if(dt<=0)return;
            if (!stopped && dustOwner != null && dustOwner.Ready && dustOwner.StrikeGeneration == dustGeneration)
                transform.position = dustOwner.BladeEffectAnchor(dustSegment) + dustOriginOffset;
            if(elapsed>=stopAt && !stopped) Stop();
            if(!stopped)
            for(int i=0;i<layers.Length;i++)
            {
                var l=layers[i]; if(l.distortion)continue; // No fake opaque quad in place of scene refraction.
                float age=elapsed-l.delay;if(age<0)continue;
                float duration=Mathf.Max(.0001f,l.duration);
                int currentCycle=(int)(age/duration);
                int finalCycle=l.loops==0?currentCycle:Math.Min(currentCycle,l.loops-1);
                // Replay bursts for each elapsed cycle, including short cycles crossed
                // by a slow frame. The hand aura loops twice in the source asset.
                while(emitterCycles[i]<=finalCycle)
                {
                    float cycleAge=age-emitterCycles[i]*duration;
                    while(burstIndex[i]<l.burstTimes.Length && cycleAge>=l.burstTimes[burstIndex[i]])
                    {
                        int b=burstIndex[i]++;
                        for(int k=0;k<l.burstCounts[b];k++)Spawn(l,elapsed,l.burstTimes[b]);
                    }
                    if(cycleAge<duration)break;
                    emitterCycles[i]++;burstIndex[i]=0;
                }
                bool emitting=l.loops==0 || age<duration*l.loops;
                if(!l.ribbon)
                {
                    float from=Mathf.Max(0,age-dt),to=l.loops==0?age:Mathf.Min(age,duration*l.loops);
                    if(systemId==101 && l.texture=="movement_t_kirakira_g")to=dashStars.ClipAge(to,l.delay);
                    // Clip the last frame at the emission boundary; sample curves
                    // in emitter time, not total system age (which includes delay).
                    while(from<to)
                    {
                        float cycleStart=Mathf.Floor(from/duration)*duration;
                        float end=Mathf.Min(to,cycleStart+duration);
                        if(end<=from)break;
                        // The capture is a dense wall of overlapping short flames, not a row of
                        // separate rods: at the correct height the decoded rate reads right,
                        // and thinning it only opened gaps the original does not have.
                        float density=l.texture=="knight_dust_cooked"?LilyPlugin.KnightDustDensity:l.name=="e_02-hibana"?2.2f:(l.name=="e_02-hahen"?2.6f:1f);
                        // At the default slider (2), the first slash uses the EL rate: 50/s for 0.25 s.
                        if(l.name=="a-Dust") density*=.5f;
                        credits[i]+=Mathf.Max(0,l.rate.At((from+end)*.5f-cycleStart))*(l.rateScale==null?1f:l.rateScale.At((from+end)*.5f-cycleStart))*(end-from)*density;
                        from=end;
                    }
                    int count=Math.Min(32,(int)credits[i]);credits[i]-=count;
                    for(int k=0;k<count;k++)Spawn(l,elapsed,Mathf.Repeat(age,duration));
                }
                // Ribbon approximated as connected history quads, not independent glowing balls.
                if(l.ribbon && emitting && (transform.position-lastPosition).sqrMagnitude>.0001f)
                    SpawnRibbon(l,lastPosition,transform.position,elapsed);
            }
            lastPosition=transform.position;
            if(IsAura && !movementReported && elapsed>=.5f) {
                movementReported=true;
                ModLog.Info("EL ambient aura active layers="+layers.Length+" particles="+parts.Count);
            }
            else if(systemId>=100 && !IsAura && !movementReported && elapsed>=.05f) {
                movementReported=true;
                ModLog.Info("MovementFX emitted system="+systemId+" particles="+parts.Count);
            }
            for(int i=parts.Count-1;i>=0;i--)
            {
                var p=parts[i];float age=elapsed-p.born;
                if(p.go==null || age>=p.life) { Dispose(p);parts.RemoveAt(i);continue; }
                float t=Mathf.Clamp01(age/p.life);
                if(!p.layer.ribbon) { var acceleration=new Vector3(p.layer.acceleration.x,p.layer.acceleration.z,0)*ParticleUnits;
                    if(systemId==2182 && !p.layer.local)acceleration=p.basis.MultiplyVector(acceleration);
                    p.velocity+=acceleration*dt; p.velocity*=Mathf.Exp(-Mathf.Max(0,p.layer.drag.At(t,p.random))*dt);p.position+=p.velocity*dt;p.rotation+=p.rotationRate*dt; }
                Draw(p,t,age);
            }
            if(knightGround && !groundReported && elapsed>=.25f) {
                groundReported=true;
                var cam=Camera.main;
                float viewHeight=cam!=null && cam.orthographic?cam.orthographicSize*2f:10f;
                ModLog.Info("Knight ground particles="+parts.Count+" anchor="+transform.position+" cam="+(cam!=null?cam.name:"none")+" view="+viewHeight);
                foreach(var group in parts.GroupBy(x=>x.layer.name)) {
                    var first=group.First();var size=first.renderer.bounds.size;
                    float pxW=size.x/viewHeight*Screen.height,pxH=size.y/viewHeight*Screen.height;
                    string onScreen=cam!=null?cam.WorldToScreenPoint(first.go.transform.position).ToString("F0"):"nocam";
                    ModLog.Info("Knight ground layer="+group.Key+" count="+group.Count()+" px="+pxW.ToString("F1")+"x"+pxH.ToString("F1")+" screen="+onScreen+" visible="+first.renderer.isVisible+" sort="+first.renderer.sortingLayerID+":"+first.renderer.sortingOrder+" alpha="+first.colors[0].a.ToString("F2")+" rgb="+first.colors[0].r.ToString("F2")+","+first.colors[0].g.ToString("F2")+","+first.colors[0].b.ToString("F2")+" material="+(first.material!=null));
                }
            }
            bool complete=true;
            foreach(var l in layers)
                if(!l.distortion && (l.loops==0 || elapsed<l.delay+l.duration*l.loops)) { complete=false;break; }
            // Natural completion is not deactivation: bKillOnDeactivate must not
            // truncate the remaining particles when finite emitters finish.
            if((stopped || complete) && parts.Count==0)Destroy(gameObject);
        }
        // 300 = persistent EL ambient aura. It uses the same source centimetre
        // conversion as the knight/shadow particles, not the enlarged movement FX.
        bool IsAura => systemId==300;
        float ParticleUnits => IsAura||systemId==2182?Units:systemId>=100?.02f:Units;
        static Vector3 SampleVector(FxCurve c,float time) {
            return c==null?Vector3.zero:new Vector3(c.At(time,UnityEngine.Random.value,0),c.At(time,UnityEngine.Random.value,1),c.At(time,UnityEngine.Random.value,2));
        }
        void Spawn(FxLayer l,float elapsed,float emitterTime)
        {
            if(parts.Count>=256 || l.distortion)return;
            if(Texture(l.texture)==null) {
                if(knightGround && reportedLayers.Add(l.name))ModLog.Warn("Knight ground layer skipped: "+l.name+" texture="+l.texture);
                return;
            }
            if(systemId==101 && l.texture=="movement_t_kirakira_g") {
                dashStarBirths++;
                if(dashAuditId>0 && dashAuditId<=8)ModLog.Info("DashStarAudit birth id="+dashAuditId+" n="+dashStarBirths+" time="+elapsed.ToString("F4")+" end="+dashStars.EndTime.ToString("F4"));
            }
            var p=new Part{layer=l,born=elapsed,random=UnityEngine.Random.value};
            p.flipU=l.flipU;
            if(l.randomFlipUV){p.flipU=UnityEngine.Random.value<.5f;p.flipV=UnityEngine.Random.value<.5f;}
            bool cookedDust=l.texture=="knight_dust_cooked";
            p.life=Mathf.Max(.01f,l.life.At(emitterTime,cookedDust?UnityEngine.Random.value:p.random));
            var s=l.size.V(emitterTime,cookedDust?UnityEngine.Random.value:p.random);p.size=l.mesh?new Vector3(s.x,s.z,1)*100*ParticleUnits:new Vector3(s.x,s.y,1)*ParticleUnits;
            var v=systemId>=100&&!IsAura?SampleVector(l.velocity,emitterTime):l.velocity.V(emitterTime,p.random);
            var pos=systemId>=100&&!IsAura?SampleVector(l.location,emitterTime):l.location.V(emitterTime,p.random);
            pos+=l.emitterOrigin;
            if(l.sphereRadius!=null) {
                var radial=UnityEngine.Random.onUnitSphere;
                if(l.sphereZeroY)radial.y=0;
                if(l.spherePositiveXOnly)radial.x=Mathf.Abs(radial.x);
                radial=radial.normalized*l.sphereRadius.At(emitterTime,p.random);
                if(!l.sphereSurface)radial*=Mathf.Pow(UnityEngine.Random.value,1f/3f);
                pos+=radial+SampleVector(l.sphereCenter,emitterTime);
                if(l.sphereHasVelocity)v+=radial*l.sphereVelocity.At(emitterTime,p.random);
            }
            p.orbitOffset=SampleVector(l.orbitOffset,emitterTime);
            p.orbitRotation=SampleVector(l.orbitRotation,emitterTime);
            p.orbitRate=SampleVector(l.orbitRate,emitterTime);
            p.position=new Vector3(pos.x,pos.z,0)*ParticleUnits;p.velocity=new Vector3(v.x,v.z,0)*ParticleUnits;
            p.rotation=(l.mesh?l.meshRotation.At(emitterTime,p.random,1):l.rotation.At(emitterTime,cookedDust?UnityEngine.Random.value:p.random))*360;
            p.rotationRate=(l.mesh?l.meshRotationRate.At(emitterTime,p.random,1):l.rotationRate.At(emitterTime,cookedDust?UnityEngine.Random.value:p.random))*360;
            Make(p,l.local);parts.Add(p);
        }
        void SpawnRibbon(FxLayer l,Vector3 a,Vector3 b,float elapsed)
        {
            if(parts.Count>=256 || Texture(l.texture)==null)return;
            var p=new Part{layer=l,born=elapsed,life=Mathf.Max(.01f,l.life.At(0)),random=.5f};
            p.ribbonSpan=Mathf.Max(.001f,Time.deltaTime);
            p.position=(a+b)*.5f;var d=b-a;p.size=new Vector3(d.magnitude+.002f,l.size.At(0)*Units,1);
            p.rotation=Mathf.Atan2(d.y,d.x)*Mathf.Rad2Deg;Make(p,false,true);parts.Add(p);
        }
        void Make(Part p,bool local,bool worldPosition=false)
        {
            p.go=new GameObject("EL-"+p.layer.name);
            if(systemId>=100)p.go.layer=gameObject.layer;
            // World-space quads are not children: they also need an independent
            // expiry so a disabled emitter cannot leave a frozen visible quad.
            Destroy(p.go,p.life+.05f);
            if(local)p.go.transform.SetParent(transform,false);
            else if(!worldPosition)
            {
                // Detached staff arcs must retain the signed source transform.
                // SetParent(worldPositionStays) decomposes a rotated reflection.
                var sourceBasis=systemId==3?spawnBasis:transform.localToWorldMatrix;
                p.position=sourceBasis.MultiplyPoint3x4(p.position);
                p.velocity=sourceBasis.MultiplyVector(p.velocity);
                // Preserve signed axes and scale-before-rotation. Euler+lossyScale
                // loses reflections and produces the wrong mirrored staff arc.
                // Exception: the ground burst reuses the anchor scale purely as an
                // emitter footprint (blade span). Carrying that magnitude into the
                // quad basis would fatten every 1:10 streak by the same 4x and turn
                // the bed of thin rods into a solid slab, so there only the facing
                // sign survives (the anchor has no rotation).
                p.basis=knightGround
                    ?Matrix4x4.Scale(new Vector3(Mathf.Sign(sourceBasis.lossyScale.x),1f,1f))
                    :sourceBasis;
            }
            p.mesh=new Mesh();p.go.AddComponent<MeshFilter>().sharedMesh=p.mesh;
            p.renderer=p.go.AddComponent<MeshRenderer>();
            string texture=p.layer.texture;
            if(systemId==101 && texture=="movement_t_ballsoft_g")texture="dash_streak";
            // Dash-only float HDR shaders: original shapes, independent feather glow.
            if(systemId==101 && texture=="movement_t_kirakira_g")texture="movement_dash_spark_hdr";
            if(systemId==101 && texture=="movement_t_hane_a2")texture="movement_dash_feather_hdr";
            p.material=SharedMaterial(texture);
            // MI_Hahen102 uses a single material from emission to death. Feed it the cooked RGB without switching on hue.
            if(systemId==2182 && texture=="knight_dust_cooked" && p.material!=null)
                p.material=KnightWarmEmber.Get(p.material) ?? p.material;
            p.renderer.sharedMaterial=p.material;
            p.mesh.MarkDynamic();
            if(sortingSource!=null) { p.renderer.sortingLayerID=sortingSource.sortingLayerID;p.renderer.sortingOrder=sortingSource.sortingOrder; }
            p.mesh.vertices=p.verts;p.mesh.uv=p.uv;p.mesh.triangles=new[]{0,1,2,0,2,3};
            if(knightGround && p.layer.name=="e_02-hibana") {
                var coreGo=new GameObject("RodCore");
                coreGo.transform.SetParent(p.go.transform,false);
                p.coreMesh=new Mesh();
                coreGo.AddComponent<MeshFilter>().sharedMesh=p.coreMesh;
                p.coreRenderer=coreGo.AddComponent<MeshRenderer>();
                p.coreRenderer.sharedMaterial=SharedMaterial("knight_t_rod");
                p.coreMesh.MarkDynamic();
                p.coreMesh.triangles=new[]{0,1,2,0,2,3};
                if(sortingSource!=null) { p.coreRenderer.sortingLayerID=sortingSource.sortingLayerID; }
                var darkGo=new GameObject("RodShade");
                darkGo.transform.SetParent(p.go.transform,false);
                p.darkMesh=new Mesh();
                darkGo.AddComponent<MeshFilter>().sharedMesh=p.darkMesh;
                p.darkRenderer=darkGo.AddComponent<MeshRenderer>();
                p.darkRenderer.sharedMaterial=SharedShadeMaterial("knight_t_rod_soft");
                p.darkMesh.MarkDynamic();
                p.darkMesh.triangles=new[]{0,1,2,0,2,3};
                if(sortingSource!=null) { p.darkRenderer.sortingLayerID=sortingSource.sortingLayerID; }
            }
        }
        void Draw(Part p,float t,float age)
        {
            var l=p.layer;var mul=l.sizeLife.V(t,p.random);
            var rgb=Vector3.Scale(l.color.V(t,p.random),l.colorScale.V(t,p.random));
            bool swordDust = systemId==2182 && l.texture=="knight_dust_cooked";
            float w=p.size.x*mul.x,h=p.size.y*(l.mesh?mul.z:mul.y);
            // Host readability adjustment applies only to knight airborne Dust,
            // not ground impact, smoke, liquid or other spirits.
            if(l.texture=="knight_dust_cooked") { w*=9f;h*=9f; } // 3x existing body, 3x transparent halo padding; shader remaps core.
            else if(l.texture=="knight_t_hahen_g" && l.name!="e_02-hahen" && l.name!="e_02-Dust") { w*=3f;h*=3f; }
            // Source ground streaks are 1.5-4cm wide and rely on UE bloom halo.
            // Without bloom a 1px quad disappears, so widen the streak body only;
            // height, timing, colour ramp and lifetime stay at source values.
            // Source streak body is ~1px wide after unit conversion; the mask centre
            // is only a third of the quad, so widen to a readable 4-12px core.
            // Match the source streak silhouette (thin and tall, ~1:5) at a size that
            // survives the compressed 10-unit tk2d view.
            // One body height per streak, ~10px body: the source cluster reads as a
            // dense bed of tall thin rods, not a low fringe.
            if(l.name=="e_02-hibana") {
                // Measured off the capture: rod height is 0.67x Lily's, while the
                // current build measured 1.14x. Width ratio already matches, so only
                // the height scales down: short flames, not two-body-height needles.
                w*=14f;h*=5.8f;
                // The capture's bed is not a picket fence: rod heights vary ~2x at
                // any instant because rods are born across the whole burst window
                // and collapse quickly. A per-rod height factor restores that spread.
                h*=Mathf.Lerp(.66f,1.24f,p.random);
            }
            // Bloom underlay: the source's 16x emissive + UE bloom halo is not
            // reproducible in Hollow Knight, so re-emit the same rods as a wide,
            // dim, soft-disc pass behind the hard cores. Keep the halo close to
            // the core: at 2.8x width the bed read as a milky wall instead of
            // separate needles, so the envelope is only slightly wider than the rod.
            if(l.name=="e_02-hibana_glow") {
                // Rod-shaped halo hugging the streak (a round mask squashed 1:14
                // collapses to a hairline and leaves the bed looking like plastic).
                w*=14f*1.45f;h*=5.8f*1.02f;
            }
            // Secondary ground debris: the reference bed is a broad mass of embers
            // and smoke puffs under the sword, not a thin fringe of dots.
            if(l.name=="e_02-hahen") { w*=2.4f;h*=2.4f; }
            if(l.name=="e_02-impact") { w*=1.7f;h*=1.7f; }
            // Source embers are 2-6cm; at 1 world unit = 108px that is 3-4px and
            // vanishes next to the 12px streaks. Widen the spark body to ~10px so
            // the flying debris reads at the capture's density.
            if(l.name=="e_02-Dust") { w*=3f;h*=3f; }
            // Source smoke spans ~8m; opaque at 9 world units it blankets the whole
            // picture and buries the streaks. Keep it as the faint ground haze it is.
            if(l.name=="e_02-smoke") { w*=.95f;h*=.78f; }
            if(l.scaleBySpeed) {
                float speed=p.basis.inverse.MultiplyVector(p.velocity).magnitude/ParticleUnits;
                w*=Mathf.Min(speed,l.sizeSpeedMax.x);h*=Mathf.Min(speed,l.sizeSpeedMax.y);
            }
            // Scale visual geometry only: no change to emitter anchors or collision.
            float visual=IsAura || systemId==2182 || systemId==200 || systemId==201?1f:systemId>=100?1.6f:systemId==3?LilyPlugin.EleineStaffFxScale:LilyPlugin.EleineFxScale;
            if(!l.ribbon)w*=visual;
            h*=visual;
            if(systemId==101 && l.texture=="movement_t_ballsoft_g") {
                // HK has no UE bloom: widen the luminous cross-section, not the whole trail.
                // Prevent the source growth curve turning late particles into screen-wide hairlines.
                w=p.size.x*visual*11.25f*Mathf.Lerp(1f,.25f,t);
                h=p.size.y*visual*Mathf.Lerp(.96f,1.56f,t);
            }
            // Recording comparison: feathers read as oversized white cutouts in HK.
            // Dash-only display fit; do not alter spawn positions, life or the beams.
            if(systemId==101 && l.texture=="movement_t_hane_a2") { w*=.62f;h*=.62f; }
            // Packed 512px maps retain the exact 256px core; padding is not body enlargement.
            if(systemId==101 && (l.texture=="movement_t_kirakira_g" || l.texture=="movement_t_hane_a2")) {
                float padding=p.material!=null && p.material.shader.name=="Lily/ELDashGlow"?2f:(l.texture=="movement_t_kirakira_g"?1.5f:1f);
                w*=padding;h*=padding;
            }
            var orbit=Quaternion.Euler((p.orbitRotation+p.orbitRate*age)*360)*p.orbitOffset;
            var orbit2D=new Vector3(orbit.x,orbit.z,0)*ParticleUnits;
            if(!l.local)orbit2D=p.basis.MultiplyVector(orbit2D);
            p.go.transform.localPosition=p.position+orbit2D+new Vector3(0,0,-.002f);
            p.go.transform.localRotation=Quaternion.identity;
            if(knightGround && sortingSource!=null) {
                p.renderer.sortingLayerID=sortingSource.sortingLayerID;
                // Haze behind, impact mid, streaks on top: the 9-unit smoke quad must
                // never sit in front of the bright streaks.
                int bias=l.name=="e_02-smoke"?0:(l.name=="e_02-hibana_glow"?1:(l.name=="e_02-hibana"||l.name=="e_02-hahen"?2:1));
                p.renderer.sortingOrder=sortingSource.sortingOrder+bias;
                var world=p.go.transform.position;world.z=sortingSource.transform.position.z-.02f;p.go.transform.position=world;
            }
            float bottom=(l.bottomPivot?0:-.5f)+l.pivotY;
            p.verts[0]=new Vector3(-w/2,h*bottom,0);p.verts[1]=new Vector3(w/2,h*bottom,0);
            p.verts[2]=new Vector3(w/2,h*(bottom+1),0);p.verts[3]=new Vector3(-w/2,h*(bottom+1),0);
            // Source rods taper into a point at the tip. A straight 1:10 quad of the
            // hard disc ends in a flat cap and reads as a picket fence at 1080p,
            // so pinch the top edge; the disc mask then forms a needle silhouette.
            if(l.name=="e_02-hibana") { p.verts[2].x*=.86f;p.verts[3].x*=.86f; }
            if(l.ribbon)
            {
                float older=Mathf.Clamp01(t+p.ribbonSpan/p.life);
                float oldWidth=Mathf.Pow(1f-older,.7f),newWidth=Mathf.Pow(1f-t,.7f);
                p.verts[0].y*=oldWidth;p.verts[3].y*=oldWidth;
                p.verts[1].y*=newWidth;p.verts[2].y*=newWidth;
            }
            // Directional flight wisps follow the projectile, not a rotating billboard.
            var rotation=Quaternion.Euler(0,0,systemId==0 && l.radial?0:p.rotation);
            if(l.velocityAligned && p.velocity.sqrMagnitude>0.00000001f) {
                // Cascade PSA_Velocity aligns the long local Y axis to velocity.
                // World particles already carry a mirrored world velocity: do not mirror twice.
                rotation=Quaternion.Euler(0,0,Mathf.Atan2(p.velocity.y,p.velocity.x)*Mathf.Rad2Deg-90f);
                for(int k=0;k<4;k++)p.verts[k]=rotation*p.verts[k];
            } else if (swordDust)
            {
                // Keep one silhouette per particle; only the source size-over-life and rotation evolve.
                var ux=p.basis.MultiplyVector(Vector3.right).normalized;
                var uy=p.basis.MultiplyVector(Vector3.up).normalized;
                float sx=p.random>.84f?2.05f:1.64f, sy=p.random>.84f?1.24f:1.40f;
                for(int k=0;k<4;k++)
                {
                    var corner=p.verts[k];
                    corner=new Vector3(corner.x*sx,corner.y*sy,0f);
                    corner=rotation*corner;
                    p.verts[k]=ux*corner.x+uy*corner.y;
                }
            } else for(int k=0;k<4;k++)p.verts[k]=p.basis.MultiplyVector(rotation*p.verts[k]);
            float u=0,v=0,du=1,dv=1;
            if(l.tiles>1) { int frame=Mathf.Clamp((int)l.subImage.At(t,p.random),0,l.tiles*l.tiles-1);du=dv=1f/l.tiles;u=(frame%l.tiles)*du;v=1-(frame/l.tiles+1)*dv; }
            if(l.atlasSize>0)
            {
                int frame=l.ribbon?0:Mathf.Clamp((int)(t*31),0,31);
                float cell=l.atlasSize+4;
                u=((frame%8)*cell+2)/(cell*8);
                v=1-((frame/8+1)*cell-2)/(cell*4);
                du=l.atlasSize/(cell*8);dv=l.atlasSize/(cell*4);
            }
            // Sample one continuous strip over trail age, never repeat a whole image per frame.
            float left=u,right=u+du;
            if(l.ribbon) { left=u+du*(1f-Mathf.Clamp01(t+p.ribbonSpan/p.life));right=u+du*(1f-t); }
            p.uv[0]=new Vector2(left,v);p.uv[1]=new Vector2(right,v);p.uv[2]=new Vector2(right,v+dv);p.uv[3]=new Vector2(left,v+dv);
            if(p.flipU || p.flipV)for(int k=0;k<4;k++)p.uv[k]=new Vector2(p.flipU?2*u+du-p.uv[k].x:p.uv[k].x,p.flipV?2*v+dv-p.uv[k].y:p.uv[k].y);
            float alpha=Mathf.Clamp01(l.alpha.At(t,p.random)*l.alphaScale.At(t,p.random));
            if(l.name=="e_02-smoke") {
                // Additive light cannot stay saturated over a bright backdrop: the
                // rock already carries green, and adding pink only pushes every
                // channel up until it clips to white. The capture's bed always sits
                // inside a dark red haze, so that haze does double duty here - it is
                // the scene-local backdrop that lets the rods keep their hue.
                alpha=Mathf.Clamp01(alpha*1.9f);
                rgb=new Vector3(.085f,.004f,.055f);
            }
            if(l.name=="e_02-hibana_glow") alpha*=.26f;
            // e_02-hibana now carries a hue ramp measured off the original capture,
            // so no runtime white lift: stacking the additively blended rods already
            // reaches the capture's blown core (255,220,255) on its own.
            if(systemId==0 && l.radial && p.life<.75f)
                rgb=Vector3.one; // Warm-to-white temperature is now spatially baked into the core.
            // Dash sparkle preserves source colour peaks and AlphaOverLife.
            // The former five-point-star constant-white / long fade override is removed.
            if(systemId==101 && l.texture=="movement_t_ballsoft_g") {
                // Baked white core / gold halo replaces clipped HDR, which otherwise washes stars white.
                rgb=Vector3.one;
                alpha=Mathf.SmoothStep(0,1,Mathf.Clamp01(t/.06f))*Mathf.Pow(1-t,.65f);
            }
            // The additive core is a white-hot centreline, not another magenta rod.
            // Additive light over Hollow Knight's blue-grey rock turns grey unless the
            // emission is strongly red-weighted, so keep the halo magenta rather than
            // pale pink: R pinned high, G pulled down, B held mid.
            if(l.name=="e_02-hibana_glow") rgb=new Vector3(1f,Mathf.Min(rgb.y,.34f),Mathf.Max(rgb.z,.60f));
            // The capture's ground bed is white-hot molten debris, not dark red specks.
            if(l.name=="e_02-hahen") rgb=new Vector3(1f,.58f,.40f);
            // Preserve HDR RGB independently from alpha; Unity camera tone mapping differs from UE.
            var color=new Color(rgb.x,rgb.y,rgb.z,alpha);for(int k=0;k<4;k++)p.colors[k]=color;
            if(l.name=="e_02-hibana") {
                // Measured off the original capture rod by rod: the base is violet
                // (213,102,220), the middle blows out to pink-white, and the tip warms
                // to pink-red (225,89,101) - i.e. purple at the root, pink at the tip.
                // An earlier pass had this inverted (white root, violet tip), which is
                // why the bed read as a white fence. Bake root->tip into vertex colours;
                // no white lift at the root, or the whole rod washes out.
                float lean=Mathf.Lerp(-.10f,.10f,p.random);
                var root=Vector3.Lerp(rgb,new Vector3(.88f,.06f,.94f),.55f+lean);
                var tip=Vector3.Lerp(rgb,new Vector3(1f,.18f,.40f),.58f+lean);
                // Older rods cool into rose/red instead of turning white.
                float warm=Mathf.Clamp01(t*1.25f);
                root=Vector3.Lerp(root,new Vector3(rgb.x*.90f,rgb.y*.55f,rgb.z*.96f),warm*.35f);
                tip=Vector3.Lerp(tip,new Vector3(rgb.x,rgb.y*.82f,rgb.z*.62f),warm*.5f);
                p.colors[0]=new Color(root.x,root.y,root.z,alpha);
                p.colors[1]=new Color(root.x,root.y,root.z,alpha);
                p.colors[2]=new Color(tip.x,tip.y,tip.z,alpha*.94f);
                p.colors[3]=new Color(tip.x,tip.y,tip.z,alpha*.96f);
            }
            if(l.ribbon)
            {
                float oldFade=Mathf.Pow(1f-Mathf.Clamp01(t+p.ribbonSpan/p.life),2);
                float newFade=(1f-t)*(1f-t);
                p.colors[0].a*=oldFade;p.colors[3].a*=oldFade;
                p.colors[1].a*=newFade;p.colors[2].a*=newFade;
            }
            p.mesh.vertices=p.verts;p.mesh.uv=p.uv;p.mesh.colors=p.colors;p.mesh.RecalculateBounds();
            if(p.coreRenderer!=null) {
                // Same particle, same transform: pinch laterally instead of emitting
                // a second particle, which is what made the cores sit beside the rods.
                for(int k=0;k<4;k++)p.coreVerts[k]=new Vector3(p.verts[k].x*.30f,p.verts[k].y,p.verts[k].z);
                // Root hotspot: the capture's molten bed is white-hot where the rods
                // leave the ground, so the core is strongest over the lowest ~12% and
                // then settles into violet. Keeping it off the whole lower third is
                // what stops the bed from clipping to white.
                var hot=Vector3.Lerp(new Vector3(p.colors[2].r,p.colors[2].g,p.colors[2].b),new Vector3(1f,.62f,.92f),.45f);
                float coreA=Mathf.Clamp01(alpha*.45f);
                p.coreColors[0]=new Color(hot.x,hot.y,hot.z,coreA*1.15f);
                p.coreColors[1]=p.coreColors[0];
                p.coreColors[2]=new Color(hot.x,hot.y,hot.z,coreA*.35f);
                p.coreColors[3]=p.coreColors[2];
                p.coreMesh.vertices=p.coreVerts;p.coreMesh.uv=p.uv;p.coreMesh.colors=p.coreColors;p.coreMesh.RecalculateBounds();
                p.coreRenderer.sortingOrder=p.renderer.sortingOrder+1;
            }
            if(p.darkRenderer!=null) {
                // 2.3x wide, dark violet, drawn behind the rod: a per-rod backdrop.
                for(int k=0;k<4;k++)p.darkVerts[k]=new Vector3(p.verts[k].x*2.25f,p.verts[k].y,p.verts[k].z);
                var shade=new Color(.055f,.004f,.040f,Mathf.Clamp01(alpha*.70f));
                for(int k=0;k<4;k++)p.darkColors[k]=shade;
                p.darkMesh.vertices=p.darkVerts;p.darkMesh.uv=p.uv;p.darkMesh.colors=p.darkColors;p.darkMesh.RecalculateBounds();
                p.darkRenderer.sortingOrder=p.renderer.sortingOrder-1;
            }
            // Animated material masks are pre-baked; casting only selects UV cells.
        }
        void Dispose(Part p) { if(p.go!=null)Destroy(p.go);if(p.mesh!=null)Destroy(p.mesh);if(p.coreMesh!=null)Destroy(p.coreMesh);if(p.darkMesh!=null)Destroy(p.darkMesh); }
        void OnDisable()
        {
            stopped=true;
            foreach(var p in parts)Dispose(p);
            parts.Clear();
        }
        void OnDestroy() { foreach(var p in parts)Dispose(p);parts.Clear(); }
    }

        // Ground-only attack_E renderer. Other knight strikes, the falling sword arc,
        // damage windows and other spirits keep their existing code and source data.
    internal sealed class KnightGroundImpactFx : MonoBehaviour
    {
        // The source PS_S5000_E_02 has smoke, impact, fragments and motes.
        // The earlier rod-only imitation produced the visible picket fence.
        const int FlameCount=18, ShardCount=64, MoteCount=5, SmokeCount=12, StreakCount=52, ContactCount=9;
        const int LayerCount=9;
        static int Sections(int k) { return k==4 || k==6 ? 3 : 1; }
        // Local soft coverage approximation, not EL bloom or a decoded material.
        static Texture2D SoftCoverage()
        {
            const int size=64;var pixels=new Color[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++) {
                float u=(x+.5f)/size*2f-1f,v=(y+.5f)/size*2f-1f;
                float r=u*u+v*v;float a=Mathf.Max(0f,(Mathf.Exp(-4f*r)-Mathf.Exp(-4f))/(1f-Mathf.Exp(-4f)));
                pixels[y*size+x]=new Color(1f,1f,1f,a); }
            var texture=new Texture2D(size,size,TextureFormat.RGBA32,false);
            texture.name="KnightGroundSoftCoverage";texture.SetPixels(pixels);texture.Apply(false,true);
            texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;return texture;
        }
        struct Sprite { public float x,y,w,h,delay,life,speedX,speedY,phase; }
        Sprite[] flames,shards,motes,smoke,streaks,contact;
        Mesh[] meshes; Material[] mats; Texture2D[] tex; MeshRenderer[] renderers;
        Vector3[][] geometry; Color[][] tint; Vector2[][] uvCache; int[][] indexCache;
        float started,width,face; int order; int layer; float z;
        static float Hash(int index,int salt)
        {
            uint n=(uint)(index*131+salt*193+739391);
            n^=n<<13;n^=n>>17;n^=n<<5;
            return (n&0xffffffu)/16777215f;
        }
        static Texture2D Load(string name)
        {
            var path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","fx",name+".png");
            if(!File.Exists(path)) { ModLog.Warn("Knight ground missing original texture: "+path);return null; }
            var t=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(path))) { Destroy(t);return null; }
            t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;return t;
        }
        public void Initialize(float span,float facing,MeshRenderer source)
        {
            // User also permits overall expansion: another 20% over the current bed.
            // Keep the impact center, individual particle scales and damage unchanged.
            started=Time.time;width=span*1.20f*1.20f;face=facing;
            order=source!=null?source.sortingOrder:0;
            layer=source!=null?source.sortingLayerID:0;
            z=source!=null?source.transform.position.z-.02f:transform.position.z;
            flames=new Sprite[FlameCount];shards=new Sprite[ShardCount];motes=new Sprite[MoteCount];smoke=new Sprite[SmokeCount];streaks=new Sprite[StreakCount];contact=new Sprite[ContactCount];
            meshes=new Mesh[LayerCount];mats=new Material[LayerCount];tex=new Texture2D[LayerCount];renderers=new MeshRenderer[LayerCount];
            geometry=new Vector3[LayerCount][];tint=new Color[LayerCount][];uvCache=new Vector2[LayerCount][];indexCache=new int[LayerCount][];
            var shader=Shader.Find("Sprites/Default");
            for(int k=0;k<LayerCount;k++)
            {
                int particles=k==0?FlameCount:k==1||k==8?ShardCount:k==2?MoteCount:k==3?SmokeCount:k==5?ContactCount:StreakCount;
                int count=particles*Sections(k);
                geometry[k]=new Vector3[count*4];tint[k]=new Color[count*4];
                uvCache[k]=new Vector2[count*4];indexCache[k]=new int[count*6];
                for(int i=0;i<count;i++) { int b=i*4,u=i*6;
                    uvCache[k][b]=new Vector2(0,0);uvCache[k][b+1]=new Vector2(1,0);
                    uvCache[k][b+2]=new Vector2(1,1);uvCache[k][b+3]=new Vector2(0,1);
                    indexCache[k][u]=b;indexCache[k][u+1]=b+1;indexCache[k][u+2]=b+2;
                    indexCache[k][u+3]=b;indexCache[k][u+4]=b+2;indexCache[k][u+5]=b+3; }
                tex[k]=k>=7||k==5?SoftCoverage():Load(k==0?"knight_t_smoke64_a":k==1?"knight_t_hahen_g":k==2?"knight_t_ballhard":k==3?"knight_t_smoke64_g_02":k==4?"knight_t_rod_soft":"knight_t_rod");
                var go=new GameObject(k==0?"ImpactLayeredFlames":k==1?"ImpactWarmFragments":k==2?"ImpactVioletMotes":k==3?"ImpactDarkSmoke":k==4?"ImpactShortGlints":k==5?"ImpactContactGlow":k==6?"ImpactGlintCore":k==7?"ImpactGlintHalo":"ImpactEmberHalo");
                go.layer=gameObject.layer;go.transform.SetParent(transform,false);go.transform.localPosition=new Vector3(0,0,-.001f*k);
                meshes[k]=new Mesh {name=go.name};meshes[k].MarkDynamic();go.AddComponent<MeshFilter>().sharedMesh=meshes[k];
                meshes[k].vertices=geometry[k];meshes[k].uv=uvCache[k];meshes[k].triangles=indexCache[k];
                renderers[k]=go.AddComponent<MeshRenderer>();renderers[k].sortingLayerID=layer;
                renderers[k].sortingOrder=order+(k==3?0:k==5?1:k==7?2:k==0?3:k==4?4:k==6?5:k==8?6:7);
                if(tex[k]!=null && shader!=null) { mats[k]=new Material(shader){mainTexture=tex[k]};renderers[k].sharedMaterial=mats[k]; }
                else {renderers[k].enabled=false;ModLog.Warn("Knight ground layer unavailable: "+go.name);}
            }
            for(int i=0;i<FlameCount;i++)
            {
                // Smoke atlas replaces the rod texture: scattered and overlapping tongues.
                float u=Hash(i,1);
                flames[i]=new Sprite {x=(u-.5f)*width*.91f,
                    w=Mathf.Lerp(.16f,.36f,Hash(i,2)),h=Mathf.Lerp(.27f,.87f,Hash(i,3)),
                    delay=Hash(i,4)*.16f,life=Mathf.Lerp(.33f,.61f,Hash(i,5)),phase=Hash(i,6)};
            }
            for(int i=0;i<ShardCount;i++)
            {
                shards[i]=new Sprite {x=(Hash(i,7)-.5f)*width*.94f,
                    // Screenshot-guided warm debris: visible flecks, not subpixel dust.
                    y=.035f+Hash(i,8)*.12f,w=Mathf.Lerp(.045f,.105f,Hash(i,9)),h=Mathf.Lerp(.065f,.17f,Hash(i,10)),
                    delay=Hash(i,11)*.23f,life=Mathf.Lerp(.45f,.88f,Hash(i,12)),
                    speedX=(Hash(i,13)-.5f)*2.6f,speedY=Mathf.Lerp(1.8f,4.1f,Hash(i,14)),phase=Hash(i,15)};
            }
            for(int i=0;i<MoteCount;i++)
                motes[i]=new Sprite {x=(Hash(i,16)-.5f)*width*1.15f,
                    y=Hash(i,17)*1.15f,w=.045f+Hash(i,18)*.055f,h=.045f+Hash(i,18)*.055f,
                    delay=.03f+Hash(i,19)*.22f,life=.48f+Hash(i,20)*.55f,
                    speedX=(Hash(i,21)-.5f)*.48f,speedY=.24f+Hash(i,22)*.6f,phase=Hash(i,23)};
            for(int i=0;i<SmokeCount;i++)
                smoke[i]=new Sprite {x=(Hash(i,31)-.5f)*width*.88f,
                    y=-.02f+Hash(i,32)*.10f,w=Mathf.Lerp(.32f,.66f,Hash(i,33)),
                    h=Mathf.Lerp(.20f,.42f,Hash(i,34)),delay=Hash(i,35)*.20f,
                    life=Mathf.Lerp(.40f,.76f,Hash(i,36)),
                    speedX=(Hash(i,37)-.5f)*.28f,speedY=.08f+Hash(i,38)*.23f,phase=Hash(i,39)};
            for(int i=0;i<StreakCount;i++)
                streaks[i]=new Sprite {x=(Hash(i,41)-.5f)*width*.92f,
                    // Shared body/core/halo: user requests current width x1.6, height x1.4.
                    // Preserve previous scale factors and the existing emission spread.
                    w=Mathf.Lerp(.11f,.21f,Hash(i,42))*1.40f*1.60f,h=Mathf.Lerp(.28f,.95f,Hash(i,43))*1.35f*1.40f,
                    // Source hibana: 260/s for .2s, lifetime .5..1s.
                    delay=i/260f,life=Mathf.Lerp(.5f,1f,Hash(i,45)),phase=Hash(i,46)};
            for(int i=0;i<ContactCount;i++)
                contact[i]=new Sprite {x=(Hash(i,51)-.5f)*width*.76f,
                    y=-.035f+Hash(i,52)*.045f,w=Mathf.Lerp(.30f,.65f,Hash(i,53)),
                    h=Mathf.Lerp(.055f,.115f,Hash(i,54)),delay=Hash(i,55)*.10f,
                    life=Mathf.Lerp(.20f,.36f,Hash(i,56)),phase=Hash(i,57)};
            ModLog.Info("Knight attack_E ground layered: span="+width.ToString("F2")+" face="+face+" flames="+FlameCount);
        }
        static void Quad(Vector3[] vertices,Color[] colors,int n,float x,float y,float w,float h,Color bottom,Color top)
        {
            int b=n*4;vertices[b]=new Vector3(x-w*.5f,y,0);vertices[b+1]=new Vector3(x+w*.5f,y,0);
            vertices[b+2]=new Vector3(x+w*.35f,y+h,0);vertices[b+3]=new Vector3(x-w*.35f,y+h,0);
            colors[b]=colors[b+1]=bottom;colors[b+2]=colors[b+3]=top;
        }
        void DrawGroup(int k,Sprite[] sprites,float elapsed)
        {
            if(renderers[k]==null || !renderers[k].enabled)return;
            int max=sprites.Length;var verts=geometry[k];var colors=tint[k];
            for(int i=0;i<max;i++)
            {
                var p=sprites[i];float age=elapsed-p.delay;float t=Mathf.Clamp01(age/p.life);
                float fade=FxBladeData.GroundVisualEnvelope(age,p.life);
                bool spark=k==1||k==8, glint=k==4||k==6||k==7;
                float x=face*(p.x+p.speedX*Mathf.Max(0,age));
                float y=spark?FxBladeData.GroundSparkHeight(p.y,p.speedY,4.8f,age):p.y+p.speedY*Mathf.Max(0,age);
                if(spark && y<0f)fade=0f;
                float h=p.h*(k==0?Mathf.Lerp(.55f,1f,Mathf.Clamp01(age/.09f))*(1f-.65f*t):1f);
                float warm=FxBladeData.GroundEmberMix(elapsed,p.phase);
                Color bottom,top;
                if(k==0) {bottom=Color.Lerp(new Color(1f,.24f,.65f),new Color(.66f,.055f,.025f),warm);top=bottom;bottom.a=.85f*fade;top.a=.45f*fade;}
                else if(spark) {
                    bottom=Color.Lerp(new Color(1f,.72f,.32f),new Color(1f,.14f,.035f),t);
                    top=Color.Lerp(new Color(1f,.89f,.59f),new Color(1f,.30f,.075f),t);
                    bottom.a=(k==8?.40f:.97f)*fade;top.a=bottom.a;
                }
                else if(k==2) {bottom=top=new Color(.76f,.27f,1f,.60f*fade);}
                else if(k==3) {bottom=new Color(.32f,.025f,.06f,.40f*fade);top=new Color(.17f,.015f,.04f,.16f*fade);}
                else if(glint) {
                    // Host approximation: separate body, thin core and soft coverage.
                    // User target: pink AND violet coexist in the same frame.
                    float pink=Hash(i,71);
                    Color violet=k==6?Color.Lerp(new Color(.88f,.69f,1f),new Color(1f,.83f,.94f),pink)
                        :Color.Lerp(new Color(.59f,.065f,1f),new Color(1f,.12f,.56f),pink);
                    Color ember=k==6?new Color(1f,.67f,.32f):new Color(1f,.13f,.025f);
                    bottom=Color.Lerp(violet,ember,warm);top=bottom;
                    bottom.a=(k==6?.95f:k==7?.30f:.86f)*fade;top.a=bottom.a*.32f;
                    h*=Mathf.Lerp(.82f,1f,Mathf.Clamp01(age/.04f))*Mathf.Lerp(1f,.52f,t);
                }
                else {bottom=top=new Color(1f,.16f,.23f,.62f*fade);}
                int sections=Sections(k);
                if(sections>1) {
                    // Three connected UV slices, not three copies of the rod.
                    // Vary width and lean; upper portions dissolve ahead of the base.
                    float lean=face*(p.phase-.5f)*.18f*h;
                    float stripWidth=p.w*(k==6?.23f:1f);
                    for(int s=0;s<sections;s++) {
                        float lo=s/(float)sections,hi=(s+1f)/sections;
                        float gap=Mathf.Clamp01((t-.23f)/.65f)*.11f;
                        float segmentH=h*(hi-lo)*(1f-gap);int n=i*sections+s,b=n*4;
                        float shape=s==0?1f:s==1?Mathf.Lerp(.55f,1.12f,Hash(i,64)):.24f;
                        Color cb=Color.Lerp(bottom,top,lo),ct=Color.Lerp(bottom,top,hi);
                        float breakup=1f-Mathf.Clamp01((t-(.68f-.16f*s)-p.phase*.08f)/.24f);
                        cb.a*=breakup;ct.a*=breakup;
                        Quad(verts,colors,n,x+lean*lo,y+h*lo,stripWidth*shape,segmentH,cb,ct);
                        verts[b+2].x+=lean*(hi-lo);verts[b+3].x+=lean*(hi-lo);
                        uvCache[k][b]=new Vector2(0,lo);uvCache[k][b+1]=new Vector2(1,lo);
                        uvCache[k][b+2]=new Vector2(1,hi);uvCache[k][b+3]=new Vector2(0,hi);
                    }
                } else {
                    float drawW=k==7?p.w*3.1f:k==8?p.w*3f:p.w;
                    float drawH=k==8?p.h*2.2f:h;
                    Quad(verts,colors,i,x,y-(k==8?p.h*.6f:0f),drawW,drawH,bottom,top);
                    if(spark) {
                        float angle=(p.phase-.5f)*2.4f+(p.phase-.5f)*3f*Mathf.Max(0,age);
                        float c=Mathf.Cos(angle),sn=Mathf.Sin(angle);int b=i*4;
                        float cy=y+p.h*.5f;
                        for(int j=0;j<4;j++) {float dx=verts[b+j].x-x,dy=verts[b+j].y-cy;
                            verts[b+j]=new Vector3(x+dx*c-dy*sn,cy+dx*sn+dy*c,0f);}
                    }
                }
                if(k==0 || k==3)
                {
                    int frame=Mathf.Clamp((int)(t*31f)+((int)(p.phase*7f)),0,63);
                    float u=(frame%8)*.125f,v=1f-(frame/8+1)*.125f;int b=i*4;
                    uvCache[k][b]=new Vector2(u,v);uvCache[k][b+1]=new Vector2(u+.125f,v);
                    uvCache[k][b+2]=new Vector2(u+.125f,v+.125f);uvCache[k][b+3]=new Vector2(u,v+.125f);
                }
            }
            var mesh=meshes[k];mesh.vertices=verts;mesh.uv=uvCache[k];mesh.colors=colors;mesh.RecalculateBounds();
        }
        void LateUpdate()
        {
            if(meshes==null)return;float age=Time.time-started;
            if(age>1.17f) { Destroy(gameObject);return; }
            transform.position=new Vector3(transform.position.x,transform.position.y,z);
            DrawGroup(3,smoke,age);DrawGroup(5,contact,age);DrawGroup(7,streaks,age);
            DrawGroup(0,flames,age);DrawGroup(4,streaks,age);DrawGroup(6,streaks,age);
            DrawGroup(8,shards,age);DrawGroup(1,shards,age);DrawGroup(2,motes,age);
        }
        void OnDestroy()
        {
            if(meshes!=null)foreach(var m in meshes)if(m!=null)Destroy(m);
            if(mats!=null)foreach(var m in mats)if(m!=null)Destroy(m);
            if(tex!=null)foreach(var t in tex)if(t!=null)Destroy(t);
        }
    }
}
