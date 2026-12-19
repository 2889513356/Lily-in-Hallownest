using System;
using System.Collections.Generic;
using UnityEngine;
using RM = LilyMod.WitchFlightRibbonMotion;
namespace LilyMod {
 // Dedicated witch path. Never changes the shared knight/heal/dash/aura renderer.
 public sealed class WitchFx : MonoBehaviour {
  const float Units=.005f;
  // Host-only presentation fit for the user's in-game size feedback (2026-11-21).
  // Scales flight head dimensions / ribbon thickness, not source data or motion.
  internal const float FlightPresentationScale=1.6125f;
  sealed class Emitter {public FxLayer data;public uint rng;public double next;public int cycle,burst;public Vector3 ribbonPoint,ribbonVelocity;public double ribbonBirth;public Matrix4x4 ribbonBasis;public bool ribbonReady;
   public RM.MovementState movement=new RM.MovementState();
   public readonly List<Particle> ribbonParticles=new List<Particle>();
  }
  sealed class Particle {
   public FxLayer data;public double born;public float life,random,rotation,spin;
   public Vector3 origin,velocity,size,orbit,orbitRotation,orbitRate;
   public Vector3 sourceLocation,sourceVelocity;public RM.Basis sourceBasis;
   public RM.Endpoint ribbonNode;public Particle ribbonPrevious;public Emitter ribbonEmitter;
   public RM.V3 ribbonUp;public int ribbonSubdivisions,ribbonHeadSteps,ribbonTotalSteps;
   public Matrix4x4 basis;public bool ribbon;public Vector3 ribbonA,ribbonB,ribbonVelocityA,ribbonVelocityB,ribbonNormalA,ribbonNormalB;public float ribbonU0,ribbonU1,ribbonSpan;
   public GameObject go;public Mesh mesh;public MeshRenderer renderer;public MaterialPropertyBlock block=new MaterialPropertyBlock();
   public Vector3[] vertices=new Vector3[4];public Vector2[] uv=new Vector2[4];public Color[] colors=new Color[4];
   public List<Vector4> dynamicVertices=new List<Vector4>{Vector4.zero,Vector4.zero,Vector4.zero,Vector4.zero};
  }
  readonly List<Particle> particles=new List<Particle>();
  Emitter[] emitters;MeshRenderer sorting;float started;double previous,stopAt;bool stopped;int system;
  Matrix4x4 lastBasis;long ribbonTick;float sourceHorizontalSign=1;
  static readonly RM.RibbonSettings FlightRibbonSettings=new RM.RibbonSettings();
  // Explicit UE4.26 reference compatibility choice. The actual unversioned EL
  // IoStore package has no custom-version entries to prove its legacy flag.
  const bool FlightLegacySpawning=false;
  internal static bool ValidationMode;
  internal int LiveCount=>particles.Count;internal int TotalBorn {get;private set;}
  internal double ParticleAgeSum {get{double sum=0;foreach(var p in particles)sum+=previous-p.born;return sum;}}
  static float Random(Emitter e){uint x=e.rng;x^=x<<13;x^=x>>17;x^=x<<5;e.rng=x;return (x>>8)/16777216f;}
  static Vector3 Vector(FxCurve c,float t,Emitter e){return c==null?Vector3.zero:new Vector3(c.At(t,Random(e),0),c.At(t,Random(e),1),c.At(t,Random(e),2));}
  static Vector3 Project(Vector3 p){return new Vector3(p.x,p.z,0)*Units;}
  static RM.V3 Source(Vector3 p){return new RM.V3(p.x,p.y,p.z);}
  static Vector3 Host(RM.V3 p){var h=RM.SourcePointToHostPlane(p);return new Vector3(h.X,h.Y,0);}
  static RM.V3 SourcePoint(Vector3 host){return RM.HostPointToSource(host.x,host.y);}
  RM.Basis FlightBasis(Matrix4x4 matrix){var f=matrix.MultiplyVector(Vector3.right);return RM.Basis.FromHostForward(f.x,f.y,sourceHorizontalSign);}
  static Vector3 FlightVector(Vector3 source,RM.Basis basis){return Host(basis.Rotate(Source(source)));}
  public static WitchFx Create(Transform owner,int sourceSystem,MeshRenderer source,float duration,float lateness=0){
   var go=new GameObject("WitchSourceFX-"+sourceSystem);go.layer=source!=null?source.gameObject.layer:owner.gameObject.layer;go.transform.SetParent(owner,false);
   var fx=go.AddComponent<WitchFx>();fx.system=sourceSystem;fx.sorting=source;fx.started=Time.time-Mathf.Max(0,lateness);fx.stopAt=duration;
   var data=WitchFxData.Systems[sourceSystem];fx.emitters=new Emitter[data.Length];fx.lastBasis=go.transform.localToWorldMatrix;
   for(int i=0;i<data.Length;i++)fx.emitters[i]=new Emitter{data=data[i],rng=(uint)(0x9E3779B9u+(uint)i*104729u),next=data[i].delay};
   if(lateness>0)fx.Advance(lateness);
   return fx;
  }
  public void Stop(bool immediate=false){
   if(immediate){
    stopped=true;foreach(var p in particles)Dispose(p);particles.Clear();
    if(ValidationMode)DestroyImmediate(gameObject);else Destroy(gameObject);return;
   }
   if(stopped)return;
   stopped=true;stopAt=Math.Min(stopAt,previous);transform.SetParent(null,true);
   for(int i=particles.Count-1;i>=0;i--)if(particles[i].data.killOnStop){Dispose(particles[i]);particles.RemoveAt(i);}
  }
  void LateUpdate(){
   var lily=LilyActor.Instance;
   bool released=system==0||system==4||system==5;
   if(!ValidationMode&&(lily==null||(released?lily.ProjectileOwnerUnavailable:lily.SpiritUnavailable))){Stop(true);return;}
   if(Time.deltaTime>0)Advance(Time.time-started);
  }
  Matrix4x4 At(double t,double end){
   // Birth interpolation, not inherited velocity; world particles remain at their birth location.
   var now=transform.localToWorldMatrix;float f=end<=previous?1:Mathf.Clamp01((float)((t-previous)/(end-previous)));
   var result=now;Vector3 a=lastBasis.GetColumn(3),b=now.GetColumn(3);result.SetColumn(3,new Vector4(Mathf.Lerp(a.x,b.x,f),Mathf.Lerp(a.y,b.y,f),Mathf.Lerp(a.z,b.z,f),1));return result;
  }
  internal void Advance(double elapsed){
   if(double.IsNaN(elapsed)||double.IsInfinity(elapsed)||elapsed<previous||emitters==null)return;
   double end=Math.Min(elapsed,stopAt);
   if(system==0){
    var forward=transform.localToWorldMatrix.MultiplyVector(Vector3.right);if(Mathf.Abs(forward.x)>1e-6f)sourceHorizontalSign=forward.x<0?-1:1;
    ribbonTick++;
    // Source KillParticles precedes reset/modules/spawn and uses strict >1.
    for(int i=particles.Count-1;i>=0;i--)if(particles[i].ribbonNode!=null&&particles[i].ribbonNode.IsDeadAtTickStart){Dispose(particles[i]);particles.RemoveAt(i);}
   }
   if(!stopped)foreach(var e in emitters){
    var l=e.data;if(l.distortion)continue;double dur=Math.Max(.0001,l.duration);
    double final=l.loops==0?end:Math.Min(end,l.delay+dur*l.loops);
    // Replay each burst at its scheduled birth, including crossed short cycles.
    while(l.loops==0||e.cycle<l.loops){
     double cycleStart=l.delay+e.cycle*dur;if(cycleStart>final+1e-8)break;
     while(e.burst<l.burstTimes.Length){
      double birth=cycleStart+l.burstTimes[e.burst];if(birth>final+1e-8)break;
      int idx=e.burst++;for(int k=0;k<l.burstCounts[idx];k++)Spawn(e,birth,l.burstTimes[idx],At(birth,elapsed),elapsed);
     }
     if(cycleStart+dur>final+1e-8)break;e.cycle++;e.burst=0;
    }
    if(l.ribbon){if(system==0)EmitFlightRibbon(e,elapsed,final);else EmitRibbon(e,elapsed,final);continue;}
    // All four original witch systems have constant cooked Rate/RateScale.
    float rate=l.rate.At(0)*(l.rateScale==null?1:l.rateScale.At(0));
    if(rate>0){
     double interval=1.0/rate;if(e.next<=l.delay+1e-9)e.next=l.delay+interval;
     int guard=0;while(e.next<=final+1e-8&&guard++<4096){
      double birth=e.next;e.next+=interval;if(l.loops!=0&&birth>=l.delay+dur*l.loops-1e-8)break;
      Spawn(e,birth,(float)((birth-l.delay)%dur),At(birth,elapsed),elapsed);
     }
    }
   }
   if(system==0)UpdateFlightRibbons(elapsed);
   for(int i=particles.Count-1;i>=0;i--){var p=particles[i];double age=elapsed-p.born;
    if(p.ribbonNode!=null){DrawFlightRibbon(p,elapsed);continue;}
    if(age>=p.life-1e-7){Dispose(p);particles.RemoveAt(i);}else Draw(p,(float)Math.Max(0,age));
   }
   previous=elapsed;lastBasis=transform.localToWorldMatrix;
   if(!stopped&&elapsed>=stopAt)Stop();
   bool complete=stopped;
   if(!complete){complete=true;foreach(var e in emitters)if(!e.data.distortion&&(e.data.loops==0||elapsed<e.data.delay+e.data.duration*e.data.loops)){complete=false;break;}}
   if(complete&&particles.Count==0&&!ValidationMode)Destroy(gameObject);
  }
  void EmitFlightRibbon(Emitter e,double elapsed,double final){
   var l=e.data;
   // TrailBase is a local-space, zero-offset/velocity source particle. RunningTime
   // is read at tick START, while emitterTime is advanced by the source tick.
   var owner=At(final,elapsed);var current=SourcePoint(owner.GetColumn(3));
   float runningTime=(float)previous,dt=(float)Math.Max(0,elapsed-previous);
   e.movement.ObserveSource(current,runningTime);
   // Native UpdateSourceData runs during emitter delay too; only spawn waits.
   if(final<l.delay)return;
   var plan=e.movement.Plan(dt,runningTime,e.ribbonParticles.Count,FlightRibbonSettings);
   int excess=plan.Count+e.ribbonParticles.Count-FlightRibbonSettings.MaxParticleInTrailCount;
   for(int k=0;k<excess&&e.ribbonParticles.Count>0;k++){
    var oldest=e.ribbonParticles[0];Dispose(oldest);particles.Remove(oldest);
   }
   plan.Count=Math.Min(plan.Count,FlightRibbonSettings.MaxParticleInTrailCount-e.ribbonParticles.Count);
   var cachedBasis=FlightBasis(transform.localToWorldMatrix);
   float emitterTime=(float)((final-l.delay)%Math.Max(.0001,l.duration));
   int created=0;
   for(int k=0;k<plan.Count;k++){
    var sample=plan.Sample(k);double birth=elapsed-sample.PartialSeconds;
    var p=Spawn(e,birth,emitterTime,owner,elapsed);if(p==null)continue;
    p.ribbon=true;p.ribbonEmitter=e;
    // SkipRibbonSpawnInterp reference default=1. Initial modules use the cached
    // component basis and one current emitterTime for this whole movement batch.
    p.ribbonNode=RM.Spawn(TotalBorn,p.life,sample.Position,Source(p.sourceLocation),
      Source(p.sourceVelocity),cachedBasis,sample.PartialSeconds,sample.TrailSpawnTime,RM.V3.Zero);
    p.ribbonNode.Tangent=sample.Tangent;p.ribbonNode.SpawnedTessellationPoints=sample.SpawnedTessellationPoints;
    e.ribbonParticles.Add(p);created++;
   }
   if(created>0)plan.CommitSuccessfulMovementSpawn();
  }
  void UpdateFlightRibbons(double elapsed){
   var basis=FlightBasis(transform.localToWorldMatrix);float dt=(float)Math.Max(0,elapsed-previous);
   var cam=Camera.main;
   // UE camera is on +depth X; Unity's ordinary 2D camera is on -Z. Preserve
   // three dimensions through CameraUp and only then project to the host plane.
   RM.V3 view=cam!=null?new RM.V3(-cam.transform.position.z/EleineProjectileMotion.UnitsPerSourceUnit,
     cam.transform.position.x/EleineProjectileMotion.UnitsPerSourceUnit,cam.transform.position.y/EleineProjectileMotion.UnitsPerSourceUnit):new RM.V3(100000,0,0);
   foreach(var e in emitters)if(e.data.ribbon){
    var nodes=new List<RM.Endpoint>(e.ribbonParticles.Count);
    for(int i=e.ribbonParticles.Count-1;i>=0;i--){var p=e.ribbonParticles[i];RM.StepUnique(p.ribbonNode,ribbonTick,dt,basis,FlightLegacySpawning,RM.V3.Zero);nodes.Add(p.ribbonNode);}
    RM.RecalculateTangents(nodes);
    int total=0;
    for(int i=0;i<e.ribbonParticles.Count;i++){
     var p=e.ribbonParticles[i];p.ribbonPrevious=i==0?null:e.ribbonParticles[i-1];
     p.ribbonSubdivisions=i==0?0:RM.RenderingInterpolationCount(p.ribbonNode,p.ribbonPrevious.ribbonNode,FlightRibbonSettings);
     total+=p.ribbonSubdivisions;
     var up=RM.V3.Cross(p.ribbonNode.Tangent.Normalized,(p.ribbonNode.Position-view).Normalized).Normalized;
     p.ribbonUp=up.Length>1e-8f?up:new RM.V3(0,0,1);
    }
    int headSteps=0;
    for(int i=e.ribbonParticles.Count-1;i>=0;i--){var p=e.ribbonParticles[i];p.ribbonHeadSteps=headSteps;p.ribbonTotalSteps=total;headSteps+=p.ribbonSubdivisions;}
   }
  }
  float FlightRibbonWidth(Particle p){
   float t=Mathf.Clamp01(p.ribbonNode.RelativeTime);var l=p.data;
   Vector3 mul=l.gpuSize!=null?l.gpuSize.V(t,p.random):l.sizeLife.V(t,p.random);
   return p.size.x*mul.x*LilyPlugin.EleineFxScale*FlightPresentationScale;
  }
  void DrawFlightRibbon(Particle p,double elapsed){
   var older=p.ribbonPrevious;int count=p.ribbonSubdivisions;
   if(older==null||count<=0||p.ribbonTotalSteps<=0){p.renderer.enabled=false;p.mesh.Clear();return;}
   p.renderer.enabled=true;var l=p.data;
   int vertexCount=2*(count+1);if(p.vertices.Length!=vertexCount){p.vertices=new Vector3[vertexCount];p.uv=new Vector2[vertexCount];p.colors=new Color[vertexCount];}
   p.dynamicVertices.Clear();
   var indices=new int[count*6];
   float newerAge=Mathf.Clamp01(p.ribbonNode.RelativeTime),olderAge=Mathf.Clamp01(older.ribbonNode.RelativeTime);
   Color nc=WitchNativeMaterial.SourceColor(l,newerAge,p.random),oc=WitchNativeMaterial.SourceColor(l,olderAge,older.random);
   Vector4 nd=WitchNativeMaterial.SourceDynamic(l,newerAge,p.random),od=WitchNativeMaterial.SourceDynamic(l,olderAge,older.random);
   float nw=FlightRibbonWidth(p),ow=FlightRibbonWidth(older);
   Vector3 origin=Host(p.ribbonNode.Position);origin.z=transform.position.z-.002f-l.sourceOrder*.00015f;
   for(int j=0;j<=count;j++){
    float weight;RM.V3 center;
    if(j==0){weight=1;center=p.ribbonNode.Position;}else{var v=RM.RenderInterval(p.ribbonNode,older.ribbonNode,count,j-1);weight=v.WeightTowardNewer;center=v.Position;}
    // Source Up is interpolated without renormalization; shared endpoints use
    // identical cached values, width, material parameters and full-range U.
    RM.V3 up=older.ribbonUp*(1-weight)+p.ribbonUp*weight;
    Vector3 half=Host(up)*(Mathf.Lerp(ow,nw,weight)/EleineProjectileMotion.UnitsPerSourceUnit);
    Vector3 c=Host(center);c.z=origin.z;
    int q=j*2;p.vertices[q]=c-origin-half;p.vertices[q+1]=c-origin+half;
    float u=(p.ribbonHeadSteps+j)/(float)p.ribbonTotalSteps;
    p.uv[q]=new Vector2(u,1);p.uv[q+1]=new Vector2(u,0);
    Color color=Color.LerpUnclamped(oc,nc,weight);p.colors[q]=p.colors[q+1]=color;
    Vector4 dynamic=Vector4.LerpUnclamped(od,nd,weight);p.dynamicVertices.Add(dynamic);p.dynamicVertices.Add(dynamic);
    if(j<count){int k=j*6;indices[k]=q;indices[k+1]=q+2;indices[k+2]=q+3;indices[k+3]=q;indices[k+4]=q+3;indices[k+5]=q+1;}
   }
   p.go.transform.position=origin;p.mesh.Clear();p.mesh.vertices=p.vertices;p.mesh.uv=p.uv;p.mesh.colors=p.colors;p.mesh.SetUVs(1,p.dynamicVertices);p.mesh.triangles=indices;p.mesh.RecalculateBounds();
   p.block.SetFloat("_VertexParameters",1);
   WitchNativeMaterial.Apply(p.renderer,p.block,l,newerAge,p.random,started+(float)elapsed,false);
  }
  void EmitRibbon(Emitter e,double elapsed,double final){
   var l=e.data;if(final<l.delay)return;
   Vector3 now=At(final,elapsed).GetColumn(3);
   if(!e.ribbonReady){e.ribbonBirth=Math.Max(previous,l.delay);var initialBasis=At(e.ribbonBirth,elapsed);e.ribbonPoint=initialBasis.GetColumn(3);
    if(system==0)e.ribbonVelocity=initialBasis.MultiplyVector(Project(l.velocity.V((float)((e.ribbonBirth-l.delay)%Math.Max(.0001,l.duration)),0)));
    if(system==0)e.ribbonBasis=initialBasis;
    e.ribbonReady=true;}
   float step=Math.Max(.001f,l.ribbonStep*Units);Vector3 delta=now-e.ribbonPoint;float distance=delta.magnitude;
   // Source MaxFrameDistance=100cm applies to this frame's source movement,
   // not accumulated spawn residual, and has no frame-time-dependent allowance.
   double segmentStart=Math.Max(previous,l.delay);
   Vector3 frameStart=At(segmentStart,elapsed).GetColumn(3);
   float frameDistance=Vector3.Distance(frameStart,now);
   bool discontinuity=system==0?frameDistance>100*Units:distance>100*Units+20f*(float)(elapsed-previous);
   if(discontinuity){e.ribbonPoint=now;e.ribbonBirth=final;
    if(system==0){e.ribbonBasis=At(final,elapsed);e.ribbonVelocity=e.ribbonBasis.MultiplyVector(Project(l.velocity.V((float)((final-l.delay)%Math.Max(.0001,l.duration)),0)));}
    return;}
   int count=Math.Min(1024,(int)((distance+1e-7f)/step));if(count==0)return;Vector3 direction=delta/distance;
   for(int k=0;k<count;k++){
    Vector3 a=e.ribbonPoint,b=a+direction*step;e.ribbonPoint=b;
    // Residual distance belongs to preceding frames, not the current timestep.
    double birth=frameDistance>1e-8f?final-(final-segmentStart)*Mathf.Clamp01((distance-(k+1)*step)/frameDistance):final;
    double startBirth=e.ribbonBirth;e.ribbonBirth=birth;
    var olderBasis=e.ribbonBasis;
    var birthBasis=system==0?At(birth,elapsed):Matrix4x4.identity;
    if(system==0)e.ribbonBasis=birthBasis;
    float emitterTime=system==0?(float)((birth-l.delay)%Math.Max(.0001,l.duration)):0;
    var p=Spawn(e,birth,emitterTime,birthBasis,elapsed);
    if(p==null){if(system==0)e.ribbonVelocity=birthBasis.MultiplyVector(Project(l.velocity.V(emitterTime,0)));continue;}
    p.ribbon=true;p.ribbonA=a;p.ribbonB=b;
    if(system==0){
     // Spawn already evaluates source InitialLocation + emitterOrigin. Preserve
     // that world offset instead of replacing it with the owner centerline.
     // This source has a constant local offset (20,0,5); evaluate the older
     // endpoint in its own interpolated basis so shared edges remain identical.
     // At() retains current rotation, so reuse the actual recorded birth basis.
     Vector3 offset=birthBasis.inverse.MultiplyPoint3x4(p.origin);
     p.ribbonA+=olderBasis.MultiplyVector(offset);
     p.ribbonB+=birthBasis.MultiplyVector(offset);
    }
    if(system==0){p.ribbonVelocityA=e.ribbonVelocity;p.ribbonVelocityB=p.velocity;e.ribbonVelocity=p.velocity;}
    // Endpoints share birth timestamps, including residual distance across frames.
    p.ribbonU0=(float)Math.Max(0,(birth-startBirth)/p.life);
   }
  }
  Particle Spawn(Emitter e,double birth,float emitterTime,Matrix4x4 basis,double elapsed){
   var l=e.data;float random=Random(e),life=Math.Max(.001f,l.life.At(emitterTime,Random(e)));
   // Keep captured source ribbon lifetime (0.2s); projectile timeout is independent.
   Vector3 size=Vector(l.size,emitterTime,e),velocity=Vector(l.velocity,emitterTime,e),location=Vector(l.location,emitterTime,e)+l.emitterOrigin;
   if(l.sphereRadius!=null){
    Vector3 axis;float length;int attempts=0;
    do {axis=new Vector3(Random(e)*2-1,l.sphereZeroY?0:Random(e)*2-1,Random(e)*2-1);length=axis.sqrMagnitude;} while((length>1||length<1e-8f)&&++attempts<64);
    if(l.sphereSurface)axis=axis.normalized;
    Vector3 offset=axis*l.sphereRadius.At(emitterTime,Random(e));
    location+=offset+Vector(l.sphereCenter,emitterTime,e);
    if(l.sphereHasVelocity)velocity+=offset*l.sphereVelocity.At(emitterTime,Random(e));
   }
   float rot=(l.mesh?l.meshRotation.At(emitterTime,Random(e),1):l.rotation.At(emitterTime,Random(e)))*360;
   float spin=(l.mesh?l.meshRotationRate.At(emitterTime,Random(e),1):l.rotationRate.At(emitterTime,Random(e)))*360;
   Vector3 orbit=Vector(l.orbitOffset,emitterTime,e),orbitRot=Vector(l.orbitRotation,emitterTime,e),orbitRate=Vector(l.orbitRate,emitterTime,e);
    TotalBorn++;if(!(system==0&&l.ribbon)&&elapsed-birth>=life-1e-7)return null;
   if(particles.Count>=2048){ModLog.Warn("Witch particle capacity exceeded");return null;}
   var p=new Particle{data=l,born=birth,life=life,random=random,rotation=rot,spin=spin,
    origin=Project(location),velocity=Project(velocity),size=l.mesh?new Vector3(size.x,size.z,1)*100*Units:new Vector3(size.x,size.y,1)*Units,
    basis=basis,orbit=orbit,orbitRotation=orbitRot,orbitRate=orbitRate,
     sourceLocation=location,sourceVelocity=velocity};
    if(system==0){p.sourceBasis=FlightBasis(basis);p.origin=l.local?FlightVector(location,p.sourceBasis):(Vector3)basis.GetColumn(3)+FlightVector(location,p.sourceBasis);p.velocity=FlightVector(velocity,p.sourceBasis);}
   if(system!=0&&!l.local){p.origin=basis.MultiplyPoint3x4(p.origin);p.velocity=basis.MultiplyVector(p.velocity);}
   p.go=new GameObject("Witch-"+l.sourceOrder+"-"+l.name);p.go.layer=gameObject.layer;
   if(l.local&&system!=0)p.go.transform.SetParent(transform,false);
   p.mesh=new Mesh{name=p.go.name};p.mesh.MarkDynamic();p.go.AddComponent<MeshFilter>().sharedMesh=p.mesh;p.renderer=p.go.AddComponent<MeshRenderer>();
   try{p.renderer.sharedMaterial=WitchNativeMaterial.Get(l,system==0);}catch(Exception ex){Dispose(p);ModLog.Warn("Witch particle material: "+ex.Message);return null;}
   if(sorting!=null){p.renderer.sortingLayerID=sorting.sortingLayerID;p.renderer.sortingOrder=sorting.sortingOrder;}
   // Stable intra-effect depth follows the actual emitter reference array.
   p.mesh.vertices=p.vertices;p.mesh.uv=p.uv;p.mesh.triangles=new[]{0,1,2,0,2,3};particles.Add(p);
   if(system==0&&!ValidationMode)WitchFlightComposite.Register(p.renderer);return p;
  }
  void Draw(Particle p,float age){
   var l=p.data;float t=Mathf.Clamp01(age/p.life);Vector3 mul=l.gpuSize!=null?l.gpuSize.V(t,p.random):l.sizeLife.V(t,p.random);
   float w=p.size.x*mul.x,h=p.size.y*(l.mesh?mul.z:mul.y);
   Vector3 acceleration=system==0?FlightVector(l.acceleration,p.sourceBasis):Project(l.acceleration);if(system!=0&&!l.local)acceleration=p.basis.MultiplyVector(acceleration);
   float drag=Mathf.Max(0,l.drag.At(t,p.random));Vector3 displacement,velocity;
   if(drag>1e-5){float decay=Mathf.Exp(-drag*age),integral=(1-decay)/drag;velocity=p.velocity*decay+acceleration*integral;displacement=p.velocity*integral+acceleration*(age-integral)/drag;}
   else{velocity=p.velocity+acceleration*age;displacement=p.velocity*age+acceleration*(.5f*age*age);}
   if(l.velocityAligned&&l.speedSettings.z>0&&l.speedSettings.w>0){float speed=(l.local?velocity:p.basis.inverse.MultiplyVector(velocity)).magnitude/Units;
    w*=Mathf.Min(Mathf.Max(speed*l.speedSettings.x,1),l.speedSettings.z);h*=Mathf.Min(Mathf.Max(speed*l.speedSettings.y,1),l.speedSettings.w);}
   float visual=system==3?LilyPlugin.EleineStaffFxScale:LilyPlugin.EleineFxScale;
   if(system==0)visual*=FlightPresentationScale;
   w*=visual;h*=visual;
   Vector3 orbit=Project(Quaternion.Euler((p.orbitRotation+p.orbitRate*age)*360)*p.orbit);if(!l.local)orbit=p.basis.MultiplyVector(orbit);
   Vector3 pos=p.origin+displacement+orbit;
    if(system==0&&l.local){
     var currentBasis=FlightBasis(transform.localToWorldMatrix);
     Vector3 rawDisplacement=p.sourceVelocity*age+l.acceleration*(.5f*age*age);
     // Source flight local layers have zero drag/acceleration; keep their source
     // local vertical axis up on leftward travel instead of applying host Z180.
     pos=transform.position+FlightVector(p.sourceLocation+rawDisplacement,currentBasis)+orbit;
     velocity=FlightVector(p.sourceVelocity+l.acceleration*age,currentBasis);
    }
    float angle=p.rotation+p.spin*age;
   if(l.velocityAligned&&velocity.sqrMagnitude>1e-10)angle=Mathf.Atan2(velocity.y,velocity.x)*Mathf.Rad2Deg-90;
   float bottom=(l.bottomPivot?0:-.5f)+l.pivotY;
   p.vertices[0]=new Vector3(-w*.5f,h*bottom,0);p.vertices[1]=new Vector3(w*.5f,h*bottom,0);p.vertices[2]=new Vector3(w*.5f,h*(bottom+1),0);p.vertices[3]=new Vector3(-w*.5f,h*(bottom+1),0);
   if(p.ribbon){
    Vector3 a=p.ribbonA,b=p.ribbonB;
    if(system==0){a+=p.ribbonVelocityA*(age+p.ribbonU0*p.life);b+=p.ribbonVelocityB*age;}
    pos=(a+b)*.5f;Vector3 d=b-a;Vector3 normal=new Vector3(-d.y,d.x,0).normalized*h*(system==0?1f:.5f);
    Vector3 na=system==0?p.ribbonNormalA*h:normal,nb=system==0?p.ribbonNormalB*h:normal;
    p.vertices[0]=a-pos-na;p.vertices[1]=b-pos-nb;p.vertices[2]=b-pos+nb;p.vertices[3]=a-pos+na;
   }else{var rot=Quaternion.Euler(0,0,angle);for(int k=0;k<4;k++){var v=rot*p.vertices[k];p.vertices[k]=system==0?v:l.local||l.velocityAligned?v:p.basis.MultiplyVector(v);}}
   pos.z-=.002f+l.sourceOrder*.00015f;
   // Captured radial emitters precede trail/liquid draws; do not force layer 0 over them.
   p.go.transform.localPosition=pos;
   float u=0,v0=0,du=1,dv=1;if(l.tiles>1){int frame=Mathf.Clamp((int)(l.gpuSubImage!=null?l.gpuSubImage.At(t):l.subImage.At(t,p.random)),0,l.tiles*l.tiles-1);du=dv=1f/l.tiles;u=frame%l.tiles*du;v0=1-(frame/l.tiles+1)*dv;}
   float left=u,right=u+du;if(p.ribbon){
    // T_ProjectileLine01 bright head is U=0; old samples must progress toward U=1.
    if(system==0){
     // Captured ribbon V is top-down; the shader converts source V to Unity V.
     // Preserve the directed strip side labels in both flight directions.
     v0=1;dv=-1;left=Mathf.Clamp01(p.ribbonU1+p.ribbonSpan);right=Mathf.Clamp01(p.ribbonU1);
    }
    else{left=1-Mathf.Clamp01(t+.01f/p.life);right=1-t;}
   }
   if(l.randomFlipUV&&p.random<.5f){float swap=left;left=right;right=swap;}
   p.uv[0]=new Vector2(left,v0);p.uv[1]=new Vector2(right,v0);p.uv[2]=new Vector2(right,v0+dv);p.uv[3]=new Vector2(left,v0+dv);
   for(int k=0;k<4;k++)p.colors[k]=Color.white;
   // Capture34227 forwards HDR COLOR and dynamic TEXCOORD per endpoint.
   // Adjacent segments share a birth timestamp, hence identical seam parameters.
   if(system==0&&p.ribbon){
    float older=Mathf.Clamp01(t+p.ribbonU0);
    p.colors[0]=p.colors[3]=WitchNativeMaterial.SourceColor(l,older,p.random);
    p.colors[1]=p.colors[2]=WitchNativeMaterial.SourceColor(l,t,p.random);
    p.dynamicVertices[0]=p.dynamicVertices[3]=WitchNativeMaterial.SourceDynamic(l,older,p.random);
    p.dynamicVertices[1]=p.dynamicVertices[2]=WitchNativeMaterial.SourceDynamic(l,t,p.random);
    p.mesh.SetUVs(1,p.dynamicVertices);p.block.SetFloat("_VertexParameters",1);
   }
   // Original ribbon alpha comes from its particle curve and material dissolve only.
   if(system==0&&l.sourceOrder==4&&l.tiles>1){
    float frameValue=Mathf.Clamp(l.gpuSubImage!=null?l.gpuSubImage.At(t):l.subImage.At(t,p.random),0,l.tiles*l.tiles-1);
    int current=(int)frameValue,next=Mathf.Min(current+1,l.tiles*l.tiles-1);
    p.block.SetFloat("_SubImageBlend",frameValue-current);
    p.block.SetVector("_NextFrameUv",new Vector4((next%l.tiles-current%l.tiles)/(float)l.tiles,-(next/l.tiles-current/l.tiles)/(float)l.tiles,0,0));
   }
   p.mesh.vertices=p.vertices;p.mesh.uv=p.uv;p.mesh.colors=p.colors;p.mesh.RecalculateBounds();
   WitchNativeMaterial.Apply(p.renderer,p.block,l,t,p.random,started+(float)previous+age-(float)(previous-p.born),system==3);
  }
  static void Dispose(Particle p){if(p.ribbonEmitter!=null)p.ribbonEmitter.ribbonParticles.Remove(p);if(!ValidationMode)WitchFlightComposite.Unregister(p.renderer);if(p.go!=null){if(ValidationMode)DestroyImmediate(p.go);else Destroy(p.go);}if(p.mesh!=null){if(ValidationMode)DestroyImmediate(p.mesh);else Destroy(p.mesh);}}
  void OnDisable(){foreach(var p in particles)Dispose(p);particles.Clear();}
  void OnDestroy(){foreach(var p in particles)Dispose(p);particles.Clear();}
 }
}
