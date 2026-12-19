using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using UnityEngine;

namespace LilyMod {
 // Executes the exported Cascade stack. The data, cooked GPU curves, material keys
 // and source coordinate system are independent of accepted skills.
 // Mesh Euler rotation-rate transport still requires native particle-instance comparison.
 internal sealed class NewSpiritCascade : MonoBehaviour {
  sealed class Curve {
   readonly GerrodDistribution sampler;internal int dimensions,randomOffset,lockFlag,operation;
   internal Curve(JToken j){sampler=new GerrodDistribution(j);dimensions=sampler.Dimensions;randomOffset=I(j,"u");lockFlag=sampler.LockFlag;operation=sampler.Operation;}
   internal float At(float t,float r=.5f,int axis=0)=>sampler.At(t,r,axis);
   internal Vector3 V(float t,Vector3 r){if(lockFlag==1)r.y=r.x;else if(lockFlag==2)r.z=r.x;else if(lockFlag==3)r.z=r.y;else if(lockFlag==4)r.y=r.z=r.x;return new Vector3(At(t,r.x,0),At(t,r.y,1),At(t,r.z,2));}
  }
  sealed class Module {
   internal string type;internal int index;internal bool enabled;
   internal JObject props;internal readonly Dictionary<string,Curve> curves=new Dictionary<string,Curve>();
   internal Curve Get(string n) {curves.TryGetValue(n,out var c);return c;}
  }
  sealed class Emitter {
   internal string name,type,material,alignment,sort;internal int index,loops,maxTrail;
   internal bool enabled,local,killDeactivate,killComplete,processBursts=true,gpuUseFixedStep;
   internal float duration,delay;internal JObject required,info,resource,typeProps;
   internal Vector3 origin;internal Quaternion rotation;
   internal Curve rate,rateScale,burstScale,meshPreRotation;internal JArray bursts;internal Vector4[] color,misc;
   internal readonly List<Module> modules=new List<Module>();internal HashSet<int> spawnModules;
  }
  sealed class SystemData {internal string name;internal Emitter[] emitters;}
  sealed class Particle {
   internal GerrodOrbit cpuOrbit;
   internal Quaternion meshRotation=Quaternion.identity,meshPreRotation=Quaternion.identity; internal double born;internal float life,rotation,rotationRate,orbitRandom,gpuOrbitRandom;
   internal float gpuDragNormalized,gpuVectorFieldNormalized,gpuResilienceNormalized;
   internal Vector4 startColor=Vector4.one;internal Vector3 meshRotationTurns,meshRotationRate;
   internal Vector3 position,velocity,size,random,acceleration;internal float drag;
   internal CrowFxPose birthPose;internal Vector4 dynamic=Vector4.one;internal bool flipU,flipV;
   internal WitchFlightRibbonMotion.Endpoint ribbon;
   internal bool gpuStateReady;internal Vector3 gpuPosition,gpuVelocity;internal float gpuAge;
  }
  sealed class RuntimeEmitter {
   internal Emitter data;internal readonly List<Particle> parts=new List<Particle>();internal float spriteDisplayScale=1;
   internal GameObject go;internal Mesh mesh;internal MeshRenderer renderer;internal int born;
   internal double cursor=-1e-9,rateCredit;internal bool finished;
   internal float ribbonSignedSizeX;internal bool ribbonSignedSizeCached;
   internal float emitterClock,tickEmitterTime;internal int loopCount;internal readonly HashSet<int> burstFired=new HashSet<int>();
   internal Particle trailSource;internal float gpuOffset;
   internal uint gpuRandomState;internal bool gpuRandomReady;internal float emitterInstRandom;
   internal WitchFlightRibbonMotion.MovementState movement;
   internal WitchFlightRibbonMotion.RibbonSettings ribbonSettings;
   internal readonly List<Vector3> vertices=new List<Vector3>();internal readonly List<Color> colors=new List<Color>();
   internal readonly List<Vector2> uv0=new List<Vector2>(),uv1=new List<Vector2>(),clock=new List<Vector2>();
   internal readonly List<Vector4> parameters=new List<Vector4>(),basis=new List<Vector4>();internal readonly List<int> triangles=new List<int>();
  }
  internal struct GpuStepPlan {internal float fixDelta,varDelta,offset;internal int fixIterations,varIterations;}
  internal static GpuStepPlan PlanGpuSteps(bool useFixed,float delta,float offset) {
   const float fixedDelta=1f/30f,tolerance=.1f;const int maxIterations=3;
   var plan=new GpuStepPlan{fixDelta=fixedDelta,varDelta=delta+offset,varIterations=1};
   // ParticleGpuSimulation.cpp:3449-3507. The false gate swaps the
   // varying pass into the persistent pass; it is a single full-delta step.
   if(!useFixed){plan.fixDelta=plan.varDelta;plan.fixIterations=1;plan.varDelta=fixedDelta;plan.varIterations=0;return plan;}
   plan.fixIterations=(int)Math.Floor(plan.varDelta/fixedDelta);plan.varDelta-=plan.fixIterations*fixedDelta;
   float secondsInFix=plan.fixIterations*fixedDelta,relativeVar=plan.varDelta/fixedDelta;
   if(plan.fixIterations>0&&relativeVar<tolerance){secondsInFix+=plan.varDelta;plan.varDelta=0;plan.varIterations=0;}
   else if(1-relativeVar<tolerance){secondsInFix+=plan.varDelta;plan.fixIterations++;plan.varDelta=0;plan.varIterations=0;}
   else if(plan.fixIterations>0){float transferred=tolerance*fixedDelta;plan.varDelta-=transferred;secondsInFix+=transferred;}
   if(plan.fixIterations>0){plan.fixIterations=Math.Min(plan.fixIterations,maxIterations);plan.fixDelta=secondsInFix/plan.fixIterations;}
   plan.offset=plan.varDelta;return plan;
  }
  internal static Func<string,Material> MaterialResolver;
  // A caller can own source data/materials without changing the installed skill library.
  internal sealed class Library {
   readonly Dictionary<string,SystemData> data;
   internal Library(string json){data=ParseData(json);}
   internal void Warm(Func<string,Material> material){foreach(var e in data.Values.SelectMany(s=>s.emitters).Where(e=>e.enabled)){material(e.material);if(e.type=="Mesh")SiegridMeshData.Get((string)e.typeProps?["Mesh"]?["ObjectName"]);}}
   internal NewSpiritCascade Create(string name,CrowFxPose pose,int layer,int order,float lateness,Func<string,Material> material){
    if(!data.TryGetValue(name,out var sd))throw new InvalidDataException("Unknown owned FX system "+name);
    return CreateCore(name,pose,null,layer,order,lateness,false,false,false,sd,material);
   }
   internal NewSpiritCascade CreateFollowing(string name,CrowFxPose pose,Func<CrowFxPose> follow,int layer,int order,float lateness,Func<string,Material> material,bool automatic=true){
    if(!data.TryGetValue(name,out var sd))throw new InvalidDataException("Unknown owned FX system "+name);
    return CreateCore(name,pose,follow,layer,order,lateness,automatic,false,false,sd,material);
   }
  }
  Func<string,Material> ownedMaterialResolver;
  static readonly Dictionary<string,SystemData> systems=new Dictionary<string,SystemData>();
  static readonly HashSet<NewSpiritCascade> live=new HashSet<NewSpiritCascade>();
  static int instanceSequence;internal static uint? AuditRandomSeed=null;
  static uint globalRandomState=unchecked((uint)Environment.TickCount);
  static readonly HashSet<string> moduleTypes=new HashSet<string>{"ParticleModuleAttractorPointGravity","ParticleModuleColor","ParticleModuleMeshRotationRate","ParticleModuleLocationPrimitiveCylinder","ParticleModuleMeshRotation","ParticleModuleLifetime","ParticleModuleSize","ParticleModuleVelocity","ParticleModuleLocation","ParticleModuleLocationPrimitiveSphere","ParticleModuleRotation","ParticleModuleRotationRate","ParticleModuleColorOverLife","ParticleModuleSizeMultiplyLife","ParticleModuleAccelerationConstant","ParticleModuleAccelerationDrag","ParticleModuleOrbit","ParticleModuleParameterDynamic","ParticleModulePivotOffset","ParticleModuleSpawnPerUnit","ParticleModuleTrailSource","ParticleModuleSizeScaleBySpeed","ParticleModuleSubUV"};
  RuntimeEmitter[] emitters;Func<CrowFxPose> sampler;CrowFxPose pose;double elapsed;float startClock;bool automatic,stopped,dead;SystemData source;uint randomState;
  internal int OmittedDistortionEmitters {get;private set;}
  internal string SourceSystem {get{return source==null?"":source.name;}}
  internal double Elapsed {get{return elapsed;}}
  internal int TotalBorn {get{return emitters==null?0:emitters.Sum(e=>e.born);}}
  internal int LiveParticleCount {get{return emitters==null?0:emitters.Sum(e=>e.parts.Count);}}
  internal int[] EmitterBornSnapshot {get{return emitters==null?new int[0]:emitters.Select(e=>e.born).ToArray();}}
  internal static int LiveSystemCount {get{return live.Count;}}
  // Opt-in for short finite emitters: a slow host frame must not skip their
  // entire spawn window. Other skills retain their existing frame stepping.
  internal float MaximumStep;
  internal void SetSpriteDisplayScale(string emitter,float scale){
   if(scale<=0||float.IsNaN(scale)||float.IsInfinity(scale))throw new ArgumentOutOfRangeException(nameof(scale));
   foreach(var r in emitters)if(r.data.name==emitter)r.spriteDisplayScale=scale;RenderCurrent();
  }
  static float F(JToken j,string key,float d=0) {return j?[key]==null?d:j[key].Value<float>();}
  static int I(JToken j,string key,int d=0) {return j?[key]==null?d:j[key].Value<int>();}
  static bool B(JToken j,string key,bool d=false) {return j?[key]==null?d:j[key].Value<bool>();}
  static string S(JToken j,string key,string d="") {return j?[key]==null?d:j[key].Value<string>();}
  static Vector3 V(JToken j,Vector3 d=default(Vector3)) {return j==null?d:new Vector3(F(j,"X",d.x),F(j,"Y",d.y),F(j,"Z",d.z));}
  static Vector4 V4(JToken j,Vector4 d=default(Vector4)) {return j==null?d:new Vector4(F(j,"X",d.x),F(j,"Y",d.y),F(j,"Z",d.z),F(j,"W",d.w));}
  static Curve ReadCurve(JToken j) {return j==null?null:new Curve(j);}
  float Scalar(Curve c,float time,float fallback=0) {return c==null?fallback:c.At(time,c.operation==2?Random01():.5f);}
  static float GlobalScalar(Curve c,float time,float fallback=0) {return c==null?fallback:c.At(time,c.operation==2?GlobalRandom01():.5f);}
  int BurstCount(int high,int low) {return low<0||high<=low?high:low+(int)(Random01()*(high-low+1));}
  Vector3 Vector(Curve c,float time,Vector3 fallback) {return c==null?fallback:c.V(time,c.operation==2?Random3():Vector3.one*.5f);}
  static Vector4[] Samples(JToken j) {return j==null?null:j.Select(x=>new Vector4(x[0].Value<float>(),x[1].Value<float>(),x[2].Value<float>(),x[3].Value<float>())).ToArray();}
  internal static int SourceLocationTransfers {get;private set;}
  NewSpiritGroundFxMask groundMask;
  internal void ClipGround(Vector3 foot,float units){groundMask=new NewSpiritGroundFxMask(foot,units);RenderCurrent();}
  internal static void LoadData(string json){var parsed=ParseData(json);systems.Clear();foreach(var s in parsed)systems.Add(s.Key,s.Value);}
  static Dictionary<string,SystemData> ParseData(string json) {
   var root=JObject.Parse(json);if(I(root,"version")!=1)throw new InvalidDataException("Unsupported Crow FX schema");
   var parsed=new Dictionary<string,SystemData>();
   foreach(var js in root["systems"]) {
    var list=new List<Emitter>();
    // Serialized LODs are alternatives for the same emitter, not extra layers.
    // Use the highest detail source LOD in this fixed side-view presentation.
    foreach(var je in js["emitters"].Where(e=>I(e,"lodIndex")==0)) {
     var r=(JObject)je["required"];var sp=je["spawn"] as JObject;var g=je["gpu"] as JObject;var td=je["typeData"] as JObject;
     var e=new Emitter{name=S(je,"name"),type=S(je,"type"),index=I(je,"index"),enabled=B(je,"enabled",true),required=r,
      material=S(r,"material"),local=B(r,"local"),killDeactivate=B(r,"killOnDeactivate"),killComplete=B(r,"killOnCompleted"),duration=F(r,"duration",1),delay=F(r,"delay"),loops=I(r,"loops"),alignment=S(r,"screenAlignment","PSA_Square"),sort=S(r,"sortMode"),
      rate=ReadCurve(sp?["rate"]),rateScale=ReadCurve(sp?["rateScale"]),burstScale=ReadCurve(sp?["burstScale"]),bursts=(JArray)sp?["bursts"],info=g?["emitterInfo"] as JObject,resource=g?["resourceData"] as JObject,color=Samples(g?["colorSamples"]),misc=Samples(g?["miscSamples"]),typeProps=td?["props"] as JObject};
     e.meshPreRotation=ReadCurve(td?["curves"]?["RollPitchYawRange"]);
     if(e.duration<=0||e.delay<0||e.loops<0)throw new InvalidDataException("Invalid Crow emitter clock");
     var requiredProps=r["sourceProperties"];e.origin=V(requiredProps?["EmitterOrigin"]);var emitterRotation=requiredProps?["EmitterRotation"];
     e.rotation=CrowFxPose.Rotator(F(emitterRotation,"Pitch"),F(emitterRotation,"Yaw"),F(emitterRotation,"Roll"));
     var indices=g?["spawnModuleIndices"];if(indices!=null)e.spawnModules=new HashSet<int>(indices.Values<int>());
     // The shipping scheduler is gated by LocalVectorField.bUseFixDT. The
     // current Crow export has no true flag; do not enable fixed steps merely
     // because the global CVar defaults to 1/30. Preserve the false default.
     e.gpuUseFixedStep=B(e.info?["LocalVectorField"],"bUseFixDT");
     foreach(var jm in je["modules"]) {
      var m=new Module{type=S(jm,"type"),index=I(jm,"index"),enabled=B(jm,"enabled",true)&&B(jm["props"],"bEnabled",true),props=(JObject)jm["props"]};
      // GPU ColorScaleOverLife is compiled into the original colorSamples LUT.
      // Applying its module curve again would multiply it twice. CPU support is
      // deliberately not inferred from the GPU compiled representation.
      if(m.enabled&&!moduleTypes.Contains(m.type)&&m.type!="ParticleModuleLocationEmitter"&&m.type!="ParticleModuleMeshRotationRateOverLife"&&!(e.type=="GPU"&&m.type=="ParticleModuleColorScaleOverLife"))throw new InvalidDataException("Unsupported new spirit module "+m.type);
      foreach(var p in ((JObject)jm["curves"]).Properties())m.curves[p.Name]=new Curve(p.Value);
      e.modules.Add(m);
     }
     if(e.type!="GPU") {
      var orbits=e.modules.Where(m=>m.enabled&&m.type=="ParticleModuleOrbit").ToArray();
      if(orbits.Length>1)throw new InvalidDataException("Gerrod CPU orbit chaining is not exported");
      foreach(var orbit in orbits)foreach(string option in new[]{"OffsetOptions","RotationOptions","RotationRateOptions"}) {
       var value=orbit.props[option];
       if(!B(value,"bProcessDuringSpawn",true)||B(value,"bProcessDuringUpdate")||B(value,"bUseEmitterTime"))
        throw new InvalidDataException("Gerrod CPU orbit requires native spawn-only options");
      }
     }
     if(e.type!="GPU"&&e.type!="Sprite"&&e.type!="Ribbon"&&e.type!="Mesh")throw new InvalidDataException("Unsupported Crow emitter type "+e.type);
     if(e.type=="GPU"&&(e.info==null||e.resource==null||e.color==null||e.misc==null))throw new InvalidDataException("Missing cooked Crow GPU data");
     var spu=e.modules.FirstOrDefault(m=>m.enabled&&m.type=="ParticleModuleSpawnPerUnit");e.processBursts=spu==null||B(spu.props,"bProcessBurstList",true);
     e.maxTrail=I(e.typeProps,"MaxParticleInTrailCount",500);list.Add(e);
    }
    var sd=new SystemData{name=S(js,"name"),emitters=list.ToArray()};parsed.Add(sd.name,sd);
   }
   return parsed;
  }
  internal static string DataAudit() {return "systems="+systems.Count+" emitters="+systems.Values.Sum(s=>s.emitters.Length)+" gpu="+systems.Values.Sum(s=>s.emitters.Count(e=>e.type=="GPU"))+" modules="+systems.Values.Sum(s=>s.emitters.Sum(e=>e.modules.Count))+" disabled="+systems.Values.Sum(s=>s.emitters.Sum(e=>e.modules.Count(m=>!m.enabled)));}
  internal static void Warm() {
   if(systems.Count!=0)return;
   string path=Path.Combine(Path.GetDirectoryName(typeof(NewSpiritCascade).Assembly.Location),"skin","spirits","fx","spirits-fx.json");
   LoadData(File.ReadAllText(path));

   ModLog.Info("Groa Cascade "+DataAudit());
  }
  internal static void ClearAll() {foreach(var fx in live.ToArray())if(fx!=null)fx.Stop(true);live.Clear();}
  internal static void WarmRenderResources() {
   Warm();
   // Decode textures and create private materials before an attack notification.
   // Reuse the same immutable geometry later for every emitted mesh particle.
   var emitters=systems.Values.SelectMany(s=>s.emitters).Where(e=>e.enabled).ToArray();
   foreach(string key in emitters.Select(e=>e.material).Distinct())ResolveMaterial(key);
   foreach(string mesh in emitters.Where(e=>e.type=="Mesh").Select(e=>(string)e.typeProps?["Mesh"]?["ObjectName"]).Distinct())SiegridMeshData.Get(mesh);
  }
  internal static void ReleaseResources() {ClearAll();systems.Clear();}
  internal static NewSpiritCascade Create(string systemName,CrowFxPose eventPose,Func<CrowFxPose> followSampler,int sortingLayerId,int sortingOrder,float lateness=0,bool automatic=true,bool colorLayersOnly=false) {
   return CreateCore(systemName,eventPose,followSampler,sortingLayerId,sortingOrder,lateness,automatic,colorLayersOnly,false);
  }
  internal static NewSpiritCascade CreateOnNotify(string systemName,CrowFxPose eventPose,int sortingLayerId,int sortingOrder,float frameSeconds) {
   return CreateCore(systemName,eventPose,null,sortingLayerId,sortingOrder,Mathf.Max(0,frameSeconds),false,false,true);
  }
  static NewSpiritCascade CreateCore(string systemName,CrowFxPose eventPose,Func<CrowFxPose> followSampler,int sortingLayerId,int sortingOrder,float lateness,bool automatic,bool colorLayersOnly,bool firstFrame,SystemData ownedSystem=null,Func<string,Material> ownedMaterial=null) {
   var sd=ownedSystem;if(sd==null){Warm();if(!systems.TryGetValue(systemName,out sd))throw new InvalidDataException("Unknown Crow FX "+systemName);}
   var go=new GameObject("GerrodSourceFX-"+systemName);var fx=go.AddComponent<NewSpiritCascade>();
   fx.source=sd;fx.pose=eventPose;fx.sampler=followSampler;fx.automatic=automatic;fx.startClock=Time.time-lateness;fx.ownedMaterialResolver=ownedMaterial;
   fx.randomState=AuditRandomSeed??unchecked((uint)Environment.TickCount^(uint)(++instanceSequence)*0x9E3779B9u);
   var built=new List<RuntimeEmitter>();fx.emitters=new RuntimeEmitter[0];live.Add(fx);
   try {
    foreach(var emitter in sd.emitters){
     if(colorLayersOnly&&emitter.material=="MI_Yugami100"){fx.OmittedDistortionEmitters++;continue;}
     built.Add(fx.MakeEmitter(emitter,sortingLayerId,sortingOrder));fx.emitters=built.ToArray();
    }
    // Shipping PSC first ticks once with this world's complete frame delta.
    // Do not pre-spawn time-zero bursts or split that initial simulation tick.
    if(firstFrame)fx.Advance(lateness,eventPose);
    else{fx.Advance(0,eventPose);if(lateness>0)fx.AdvanceInitial(lateness,eventPose,followSampler==null?eventPose:followSampler());}return fx;
   }catch{fx.Stop(true);throw;}
  }
  static Material ResolveMaterial(string key){
   if(MaterialResolver==null)throw new InvalidOperationException("Gerrod original material resolver is not installed; refusing a substitute material");
   var m=MaterialResolver(key);if(m==null)throw new InvalidDataException("Gerrod original material missing: "+key);return m;
  }
  RuntimeEmitter MakeEmitter(Emitter e,int layer,int order) {
   var r=new RuntimeEmitter{data=e};if(e.type=="GPU")EnsureGpuRandom(r);try {r.go=new GameObject("SiegridEmitter-"+e.index+"-"+e.name);r.go.transform.SetParent(transform,false);
   r.mesh=new Mesh{name="CrowCascade-"+source.name+"-"+e.index};r.mesh.MarkDynamic();r.go.AddComponent<MeshFilter>().sharedMesh=r.mesh;
   r.renderer=r.go.AddComponent<MeshRenderer>();r.renderer.sharedMaterial=ownedMaterialResolver!=null?ownedMaterialResolver(e.material):ResolveMaterial(e.material);r.renderer.sortingLayerID=layer;r.renderer.sortingOrder=order;
   RegisterRenderer(r);
   if(e.type=="Ribbon") {
    r.movement=new WitchFlightRibbonMotion.MovementState();r.ribbonSettings=new WitchFlightRibbonMotion.RibbonSettings{MaxParticleInTrailCount=e.maxTrail,TangentSpawningScalar=F(e.typeProps,"TangentSpawningScalar",20),SpawnInitialParticle=B(e.typeProps,"bSpawnInitialParticle",true)};
    var m=e.modules.FirstOrDefault(x=>x.enabled&&x.type=="ParticleModuleSpawnPerUnit");if(m!=null){r.ribbonSettings.UnitScalar=F(m.props,"UnitScalar",100);r.ribbonSettings.MaxFrameDistance=F(m.props,"MaxFrameDistance",100);r.ribbonSettings.SpawnPerUnit=m.Get("SpawnPerUnit")?.At(0)??10;}
   }
   return r;}catch{if(r.mesh!=null)Destroy(r.mesh);if(r.go!=null)Destroy(r.go);throw;}
  }
  void LateUpdate() {if(dead||!automatic)return;CrowFxPose p=pose;if(sampler!=null){try{p=sampler();}catch(MissingReferenceException){sampler=null;Stop(false);}}Advance(Math.Max(elapsed,Time.time-startClock),p);}
  internal void AdvanceInitial(double late,CrowFxPose eventPose,CrowFxPose currentPose) {
   if(late<0||double.IsNaN(late)||double.IsInfinity(late))throw new ArgumentOutOfRangeException("late");
   if(elapsed>1e-8)throw new InvalidOperationException("Crow initial replay already advanced");
   pose=eventPose;int steps=Math.Max(1,(int)Math.Ceiling(late*60));for(int i=1;i<=steps;i++)Advance(late*i/steps,CrowFxPose.Lerp(eventPose,currentPose,i/(float)steps));
  }
  internal void AdvanceBy(double delta,CrowFxPose currentPose) {Advance(elapsed+delta,currentPose);}
  internal void Advance(double time,CrowFxPose currentPose,bool draw=true) {
   if(MaximumStep>0&&time-elapsed>MaximumStep){
    double from=elapsed;CrowFxPose prior=pose;int count=(int)Math.Ceiling((time-from)/MaximumStep);
    for(int i=1;i<=count&&!dead;i++)AdvanceStep(from+(time-from)*i/count,CrowFxPose.Lerp(prior,currentPose,i/(float)count),draw&&i==count);
   }else AdvanceStep(time,currentPose,draw);
  }
  void AdvanceStep(double time,CrowFxPose currentPose,bool draw) {
   if(dead)return;if(double.IsNaN(time)||double.IsInfinity(time)||time<elapsed-1e-8)throw new ArgumentOutOfRangeException("time");
   double old=elapsed;float dt=(float)Math.Max(0,time-old);CrowFxPose prior=pose;
   foreach(var r in emitters) {
    if(!r.data.enabled)continue;StepExisting(r,dt,time,currentPose);if(!stopped)Emit(r,old,time,prior,currentPose);
    // Native UpdateOrbitData is after spawning and advances newly born particles
    // by the whole emitter tick too; it does not use their partial velocity step.
    foreach(var p in r.parts)if(p.cpuOrbit!=null)p.cpuOrbit.Step(dt);
   }
   elapsed=time;pose=currentPose;if(draw)RenderCurrent();
   if((stopped||emitters.All(e=>!e.data.enabled||e.finished))&&LiveParticleCount==0){dead=true;Destroy(gameObject);}
  }
  internal void RenderCurrent(){if(!dead)foreach(var r in emitters)Render(r,pose);}
  // One-shot source effects own their remaining emission and particle lifetimes.
  // Deactivate kills these emitters immediately, even with Stop(false).
  internal void ReleaseToCompletion(){if(dead)return;sampler=null;automatic=true;startClock=Time.time-(float)elapsed;}
  internal void Stop(bool immediate=false,float tailLateness=0) {
   if(dead)return;stopped=true;sampler=null;automatic=true;startClock=Time.time-(float)elapsed-tailLateness;
   foreach(var r in emitters){if(immediate||r.data.killDeactivate)r.parts.Clear();r.finished=true;}
   if(immediate){dead=true;Destroy(gameObject);return;}if(tailLateness>0)AdvanceBy(tailLateness,pose);
  }
  static void RegisterRenderer(RuntimeEmitter r){if(r.data.material=="MI_Yugami100")GerrodDistortion.Register(r.renderer);else CrowHdrComposite.Register(r.renderer,true);}
  void OnDestroy() {live.Remove(this);if(emitters!=null)foreach(var r in emitters){if(r.data.material=="MI_Yugami100")GerrodDistortion.Unregister(r.renderer);else CrowHdrComposite.Unregister(r.renderer);if(r.mesh!=null)Destroy(r.mesh);}}
  void Emit(RuntimeEmitter r,double from,double to,CrowFxPose oldPose,CrowFxPose nowPose) {
   var e=r.data;if(e.type=="GPU"){EmitGpu(r,from,to,oldPose,nowPose);return;}
   if(e.type=="Ribbon"){EmitRibbon(r,from,to,oldPose,nowPose);r.cursor=to;return;}
   float dt=(float)Math.Max(0,to-from);if(dt<=0||r.cursor>=to)return;
   bool firstTick=r.cursor<0;r.cursor=to;
   // Native nonlegacy clocks advance and finish their loop before Spawn(dt).
   // Clipping dt to the final emission boundary emits one extra rate particle.
   r.emitterClock+=dt;float duration=e.duration+e.delay;
   if(r.emitterClock>=duration){r.loopCount++;r.emitterClock-=duration;r.burstFired.Clear();}
   r.tickEmitterTime=r.emitterClock-e.delay;r.finished=e.loops>0&&r.loopCount>=e.loops;
   if(r.tickEmitterTime<0||(r.finished&&!firstTick))return;
   float tickTime=r.tickEmitterTime;
   // CPU spawning keeps source rate-then-burst ordering and float credit.
   float rate=Mathf.Max(0,GlobalScalar(e.rate,tickTime)*GlobalScalar(e.rateScale,tickTime,1));
   float credit=(float)r.rateCredit,amount=credit+rate*dt;int count=(int)Math.Floor(amount);r.rateCredit=amount-count;
   if(rate>0)for(int n=0;n<count;n++){
    double at=from+(n+1-credit)/rate;
    BirthAt(r,at,from,to,oldPose,nowPose,(count-n)/(float)count,tickTime);
   }
   if(e.processBursts&&e.bursts!=null)for(int i=0;i<e.bursts.Count;i++){
    var burst=e.bursts[i];if(r.burstFired.Contains(i)||F(burst,"time")>tickTime)continue;r.burstFired.Add(i);
    int total=BurstCount(I(burst,"count"),I(burst,"countLow",-1));
    total=Math.Max(0,(int)Math.Round(total*GlobalScalar(e.burstScale,tickTime,1),MidpointRounding.AwayFromZero));
    for(int n=0;n<total;n++)BirthAt(r,to,from,to,nowPose,nowPose,1,tickTime);
   }
  }
  void EmitGpu(RuntimeEmitter r,double from,double to,CrowFxPose oldPose,CrowFxPose nowPose) {
   if(r.cursor>=to)return;var e=r.data;float dt=(float)Math.Max(0,to-from);r.cursor=to;
   // Shipping 1426DA1E0 advances this float clock, processes at most one loop,
   // then subtracts delay for the spawn gate. It does not clip a tick to the
   // finite emission interval. Exact/overshoot final ticks do not spawn.
   r.emitterClock+=dt;float duration=e.duration+e.delay;
   if(r.emitterClock>=duration){r.loopCount++;r.emitterClock-=duration;r.burstFired.Clear();}
   r.tickEmitterTime=r.emitterClock-e.delay;r.finished=e.loops>0&&r.loopCount>=e.loops;
   if(r.finished||r.tickEmitterTime<0)return;
   if(e.processBursts&&e.bursts!=null)for(int i=0;i<e.bursts.Count;i++) {
    var burst=e.bursts[i];if(r.burstFired.Contains(i)||F(burst,"time")>r.tickEmitterTime)continue;r.burstFired.Add(i);
    int high=I(burst,"count"),low=I(burst,"countLow",-1),count=BurstCount(high,low);
    count=Math.Max(0,(int)Math.Round(count*GlobalScalar(e.burstScale,r.tickEmitterTime,1),MidpointRounding.AwayFromZero));
    for(int n=0;n<count;n++)BirthAt(r,to,from,to,oldPose,nowPose,(count-n)/(float)count);
   }
   // Shipping 1426D94DD..958F samples both distributions at current emitter
   // time and accumulates Rate*the original full Tick delta in SpawnFraction.
   // Native Rate/RateScale getters pass a null stream. Their op2 paths use
   // shared global FMath randomness (low23), not component FRandomStream.
   float rateScale=GlobalScalar(e.rateScale,r.tickEmitterTime,1);
   float rate=Mathf.Max(0,GlobalScalar(e.rate,r.tickEmitterTime)*rateScale);
   float credit=(float)r.rateCredit,amount=credit+rate*dt;int spawnCount=(int)Math.Floor(amount);r.rateCredit=amount-spawnCount;
   if(rate>0)for(int n=0;n<spawnCount;n++){double at=from+(n+1-credit)/rate;BirthAt(r,at,from,to,oldPose,nowPose,(spawnCount-n)/(float)spawnCount);}
  }
  void BirthAt(RuntimeEmitter r,double at,double from,double to,CrowFxPose oldPose,CrowFxPose nowPose,float batchFraction,double sampleTime=double.NaN) {
   float f=to>from?(float)((at-from)/(to-from)):1;CrowFxPose birth=CrowFxPose.Lerp(oldPose,nowPose,Mathf.Clamp01(f));
   if(r.data.type=="GPU") {
    // GPU BuildNewParticles uses this tick's EmitterToSimulation and sampled
    // emitter time for the entire batch; only world origin interpolates by
    // i/SpawnCount. In particular, do not slerp projectile roll at birth.
    birth=nowPose;if(!r.data.local)birth.position=nowPose.position+(oldPose.position-nowPose.position)*batchFraction;
   }
   var p=Spawn(r,at,birth,r.data.type=="GPU"?r.tickEmitterTime:sampleTime);float partial=(float)Math.Max(0,to-at);
   if(r.data.type=="GPU") {
    // Shipping BuildNewParticles 1426BD7CB..BD880 injects a birth packet:
    // StartTime*BaseVelocity is the only partial-frame position compensation.
    // Drag, acceleration and orbit-velocity are not simulated before injection.
    p.position+=p.velocity*partial;p.gpuPosition=p.position;p.gpuVelocity=p.velocity;p.gpuAge=partial;p.gpuStateReady=true;
   }else if(partial>0)Integrate(r,p,partial,(float)(to-p.born),nowPose);
   if(to-p.born<=p.life+1e-7)r.parts.Add(p);
  }
  static float EmitterTime(Emitter e,double time) {return (float)Math.Max(0,(time%(e.duration+e.delay))-e.delay);}
  Particle Spawn(RuntimeEmitter r,double born,CrowFxPose at,double sampleTime=double.NaN) {
   var e=r.data;float t=double.IsNaN(sampleTime)?EmitterTime(e,born):(float)sampleTime;var p=new Particle{born=born,life=1,size=Vector3.one,birthPose=at,random=Vector3.one*.5f};
   if(e.type=="GPU")EnsureGpuRandom(r);
   if(e.type=="Mesh"){
    // Mesh type data stores pre-rotation in degrees, separate from particle turns.
    var degrees=Vector(e.meshPreRotation,0,Vector3.zero);
    p.meshPreRotation=CrowFxPose.Rotator(degrees.y,degrees.z,degrees.x);
   }
   Quaternion emitterToSimulation=e.local?e.rotation:at.rotation*e.rotation;
   Vector3 simulationOrigin=e.local?e.origin:at.Origin+at.rotation*e.origin;
   Vector3 localPosition=Vector3.zero,localVelocity=Vector3.zero;
   foreach(var m in e.modules) {
    if(!m.enabled)continue;
    bool spawn=e.type!="GPU"||e.spawnModules==null||e.spawnModules.Contains(m.index);
    if(spawn)switch(m.type) {
     case "ParticleModuleLifetime":p.life=Mathf.Max(.0001f,Scalar(m.Get("Lifetime"),t,1));break;
     case "ParticleModuleSize":p.size=Vector(m.Get("StartSize"),t,Vector3.one);ApplyUvFlip(e,p);break;
     case "ParticleModuleLocation":localPosition+=Vector(m.Get("StartLocation"),t,Vector3.zero);break;
     case "ParticleModuleVelocity": {
      Vector3 v=Vector(m.Get("StartVelocity"),t,Vector3.zero);
      // Native EmitterToSimulation contains rotation/translation, no owner scale.
      v=B(m.props,"bInWorldSpace")?(e.local?Quaternion.Inverse(at.rotation)*v:v):emitterToSimulation*v;
      float radial=Scalar(m.Get("StartVelocityRadial"),t);
      if(localPosition.sqrMagnitude>1e-12)v+=(emitterToSimulation*localPosition).normalized*radial;
      if(B(m.props,"bApplyOwnerScale"))v=Vector3.Scale(v,at.scale);localVelocity+=v;break;
     }
     case "ParticleModuleLocationPrimitiveSphere": {
      // Shipping SpawnEx samples StartLocation before the three axis draws.
      Vector3 start=Vector(m.Get("StartLocation"),t,Vector3.zero);
      Vector3 direction=SphereDirection(m);float radius=Scalar(m.Get("StartRadius"),t);
      Vector3 offset=SphereOffset(direction,radius,B(m.props,"SurfaceOnly"));
      localPosition+=offset+start;
      if(B(m.props,"Velocity"))localVelocity+=emitterToSimulation*offset*Scalar(m.Get("VelocityScale"),t,1);break;
     }
     case "ParticleModuleLocationPrimitiveCylinder": {
      Vector3 start=Vector(m.Get("StartLocation"),t,Vector3.zero);
      float radius=Scalar(m.Get("StartRadius"),t),height=Scalar(m.Get("StartHeight"),t)*.5f;
      int h=S(m.props,"HeightAxis")=="PMLPC_HEIGHTAXIS_X"?0:S(m.props,"HeightAxis")=="PMLPC_HEIGHTAXIS_Y"?1:2;
      int a=h==0?1:0,b=h==2?1:2;Vector3 direction;
      int attempt=0;do {direction=SphereDirection(m);attempt++;}while(direction[a]*direction[a]+direction[b]*direction[b]>1&&attempt<51);
      Vector3 offset=CylinderOffset(direction,radius,height,h,B(m.props,"SurfaceOnly"));localPosition+=start+offset;
      if(B(m.props,"Velocity")){if(B(m.props,"RadialVelocity"))offset[h]=0;localVelocity+=emitterToSimulation*offset*Scalar(m.Get("VelocityScale"),t,1);}break;
     }
     case "ParticleModuleMeshRotation": {
      Vector3 turns=Vector(m.Get("StartRotation"),t,Vector3.zero);p.meshRotationTurns=turns;
      p.meshRotation=emitterToSimulation;break;
     }
     case "ParticleModuleMeshRotationRate":p.meshRotationRate+=Vector(m.Get("StartRotationRate"),t,Vector3.zero);break;
     case "ParticleModuleColor":{var rgb=Vector(m.Get("StartColor"),t,Vector3.one);p.startColor=new Vector4(rgb.x,rgb.y,rgb.z,Scalar(m.Get("StartAlpha"),t,1));break;}
     case "ParticleModuleRotation":p.rotation+=Scalar(m.Get("StartRotation"),t);break;
     case "ParticleModuleRotationRate":p.rotationRate+=Scalar(m.Get("StartRotationRate"),t);break;
     case "ParticleModuleOrbit": {
      if(e.type=="GPU")break;
      Vector3 offset=Vector(m.Get("OffsetAmount"),0,Vector3.zero);
      Vector3 rotation=Vector(m.Get("RotationAmount"),0,Vector3.zero);
      Vector3 rate=Vector(m.Get("RotationRateAmount"),0,Vector3.zero);
      p.cpuOrbit=new GerrodOrbit(new GerrodOrbit.V3(offset.x,offset.y,offset.z),new GerrodOrbit.V3(rotation.x,rotation.y,rotation.z),new GerrodOrbit.V3(rate.x,rate.y,rate.z));break;
     }
    }
    if(e.type!="GPU") {
     if(m.type=="ParticleModuleAccelerationConstant")p.acceleration+=V(m.props?["Acceleration"]);
     if(m.type=="ParticleModuleAccelerationDrag")p.drag=Scalar(m.Get("DragCoefficientRaw"),t);
    }
   }
   if(e.type=="Ribbon") {
    // FParticleRibbonEmitterInstance caches signed Size.X for the first live
    // particle on a trail and overwrites later particles with that value.
    // UV flip draws still happen for every particle before this native cache.
    if(!r.ribbonSignedSizeCached){r.ribbonSignedSizeX=p.flipU?-p.size.x:p.size.x;r.ribbonSignedSizeCached=true;}
    p.size.x=r.ribbonSignedSizeX;p.size.y=p.size.x;
   }
   p.position=simulationOrigin+emitterToSimulation*localPosition;p.velocity=localVelocity;
   foreach(var module in e.modules.Where(m=>m.enabled&&m.type=="ParticleModuleLocationEmitter")){
    var sourceEmitter=emitters.FirstOrDefault(x=>x.data.name==S(module.props,"EmitterName"));
    if(sourceEmitter==null||sourceEmitter.parts.Count==0)continue;
    var selected=sourceEmitter.parts[Math.Min(sourceEmitter.parts.Count-1,(int)(Random01()*sourceEmitter.parts.Count))];
    Vector3 position=sourceEmitter.data.local?at.Origin+at.rotation*selected.position:selected.position;
    p.position=e.local?Quaternion.Inverse(at.rotation)*(position-at.Origin):position;
    if(B(module.props,"InheritSourceVelocity")){var velocity=sourceEmitter.data.local?at.rotation*selected.velocity:selected.velocity;if(e.local)velocity=Quaternion.Inverse(at.rotation)*velocity;p.velocity+=velocity*F(module.props,"InheritSourceVelocityScale",1);}
    if(B(module.props,"InheritSourceRotation"))p.rotation+=selected.rotation*F(module.props,"InheritSourceRotationScale",1);
    SourceLocationTransfers++;
   }
   if(e.type=="GPU") {
    // BuildNewParticles draws RandomOrbit after SpawnModules. The initial
    // position uses that raw float; later simulation reads the 8-bit A channel.
    p.orbitRandom=GpuRandom01(r);p.gpuOrbitRandom=QuantizeUnorm8(p.orbitRandom);
    // BuildNewParticles adds cooked spawn orbit AFTER the module's world
    // transform, not as an emitter-local vector before its rotation.
    p.position+=V(e.info?["OrbitOffsetBase"])+V(e.info?["OrbitOffsetRange"])*p.orbitRandom;
    p.acceleration=V(e.resource?["ConstantAcceleration"]);
    // These normalized GPU tables each consume one draw, even when constant.
    // Packet order is VectorFieldScale, DragCoefficient, then Resilience.
    p.gpuVectorFieldNormalized=QuantizeUnorm8(PackedScalar(e.info?["VectorFieldScale"],t,GpuRandom01(r)));
    p.gpuDragNormalized=QuantizeUnorm8(PackedScalar(e.info?["DragCoefficient"],t,GpuRandom01(r)));
    p.gpuResilienceNormalized=QuantizeUnorm8(PackedScalar(e.info?["Resilience"],t,GpuRandom01(r)));
    p.drag=F(e.resource,"DragCoefficientBias")+F(e.resource,"DragCoefficientScale")*p.gpuDragNormalized;
    p.rotationRate*=F(e.info,"InvRotationRateScale",1)*F(e.resource,"RotationRateScale",1);
   }
   p.dynamic=Dynamic(e,p,0,t);r.born++;return p;
  }
  void ApplyUvFlip(Emitter e,Particle p) {
   string mode=S(e.required?["sourceProperties"],"UVFlippingMode");
   // Native ParticleModuleSize::SpawnEx samples UV flips immediately after
   // StartSize, using the component/module stream. RandomFlipUV is correlated.
   if(mode.EndsWith("RandomFlipUVIndependent")){p.flipU=Random01()>.5f;p.flipV=Random01()>.5f;}
   else if(mode.EndsWith("RandomFlipUV"))p.flipU=p.flipV=Random01()>.5f;
   else if(mode.EndsWith("RandomFlipUOnly"))p.flipU=Random01()>.5f;
   else if(mode.EndsWith("RandomFlipVOnly"))p.flipV=Random01()>.5f;
   else if(mode.EndsWith("FlipUV"))p.flipU=p.flipV=true;
   else if(mode.EndsWith("FlipUOnly"))p.flipU=true;
   else if(mode.EndsWith("FlipVOnly"))p.flipV=true;
  }
  Vector3 SphereDirection(Module m) {
   // Shipping GenerateDirection consumes exactly one fraction per axis. A
   // one-sided axis uses +/-U directly, rather than abs(2U-1).
   Vector3 d=Random3();
   string[] axes={"X","Y","Z"};for(int i=0;i<3;i++) {
    bool positive=B(m.props,"Positive_"+axes[i],true),negative=B(m.props,"Negative_"+axes[i],true);
    d[i]=positive?(negative?2*d[i]-1:d[i]):(negative?-d[i]:0);
   }
   return d;
  }
  // Reference UE Cylinder::SpawnEx: rejection sampling, cap/surface rule,
  // then component-wise radial clamp. Source Groa height is zero on the Y axis.
  internal static Vector3 CylinderOffset(Vector3 d,float radius,float height,int h,bool surface) {
   int a=h==0?1:0,b=h==2?1:2;float len=Mathf.Sqrt(d[a]*d[a]+d[b]*d[b]);
   Vector3 n=d;if(len>1e-8f){n[a]/=len;n[b]/=len;}
   Vector3 p=Vector3.zero;p[h]=d[h]*height;
   bool cap=Mathf.Abs(Mathf.Abs(p[h])-height)<1e-4f;
   p[a]=(surface&&!cap?n[a]:d[a])*radius;p[b]=(surface&&!cap?n[b]:d[b])*radius;
   p[a]=Mathf.Clamp(p[a],-Mathf.Abs(n[a])*radius,Mathf.Abs(n[a])*radius);
   p[b]=Mathf.Clamp(p[b],-Mathf.Abs(n[b])*radius,Mathf.Abs(n[b])*radius);p[h]=Mathf.Clamp(p[h],-height,height);return p;
  }
  internal static Vector3 SphereOffset(Vector3 direction,float radius,bool surface) {
   // SpawnEx 14270F9C2..FACF keeps a normalized copy, optionally normalizes
   // the sample, then clamps each sample axis to +/-abs(copy.axis)*radius.
   // The tiny-vector branch retains the original vector. No radial draw.
   Vector3 normalized=direction.sqrMagnitude>1e-8f?direction.normalized:direction;
   Vector3 offset=(surface?normalized:direction)*radius;
   for(int i=0;i<3;i++){float bound=Mathf.Abs(normalized[i])*radius;offset[i]=offset[i]<-bound?-bound:(offset[i]<bound?offset[i]:bound);}
   return offset;
  }
  internal static float QuantizeUnorm8(float value) {
   // ParticleAttributes is B8G8R8A8. Keep CPU spawn data separate from this
   // upload/storage value. Exact hardware midpoint behavior is not asserted.
   return Mathf.Floor(Mathf.Clamp01(value)*255f+.5f)/255f;
  }
  internal static float RibbonEdgeOffset(float signedSizeX,bool positiveSide) {return signedSizeX*(positiveSide?1f:-1f);}
  void StepExisting(RuntimeEmitter r,float dt,double time,CrowFxPose current) {
   if(r.data.type=="GPU"){StepGpuExisting(r,dt,time);return;}
   for(int i=r.parts.Count-1;i>=0;i--) {
    var p=r.parts[i];float age=(float)(time-p.born);
    if(age>p.life+1e-7){r.parts.RemoveAt(i);continue;}
    if(dt>0)Integrate(r,p,dt,age,current);
   }
  }
  void StepGpuExisting(RuntimeEmitter r,float dt,double time) {
   if(dt<=0)return;var plan=PlanGpuSteps(r.data.gpuUseFixedStep,dt,r.gpuOffset);r.gpuOffset=plan.offset;
   for(int i=r.parts.Count-1;i>=0;i--) {
    var p=r.parts[i];if(time-p.born>p.life+1e-7){r.parts.RemoveAt(i);continue;}
    if(!p.gpuStateReady){p.gpuPosition=p.position;p.gpuVelocity=p.velocity;p.gpuAge=(float)Math.Max(0,time-dt-p.born);p.gpuStateReady=true;}
    p.position=p.gpuPosition;p.velocity=p.gpuVelocity;float age=p.gpuAge;
    IntegrateGpuBatch(r,p,plan.fixDelta,plan.fixIterations,ref age);
    // Only the fixed pass is persistent. The varying pass is a render preview
    // from that state, so its residual must not be integrated twice next tick.
    p.gpuPosition=p.position;p.gpuVelocity=p.velocity;p.gpuAge=age;
    IntegrateGpuBatch(r,p,plan.varDelta,plan.varIterations,ref age);
   }
  }
  void IntegrateGpuBatch(RuntimeEmitter r,Particle p,float dt,int iterations,ref float age) {
   // Shipping PS initializes Force once per invocation, before NumIterations.
   // Drag therefore accumulates across iterations, but not across fix/var passes.
   Vector3 force=p.acceleration;var e=r.data;
   for(int i=0;i<iterations;i++) {
    age+=dt;force-=p.drag*p.velocity;var gravity=PointAttraction(e,p);var total=force+gravity;p.position+=dt*(p.velocity+.5f*total*dt);p.velocity+=total*dt;
    float relative=age/p.life,rnd=p.gpuOrbitRandom;
    Vector3 offset=V(e.resource?["OrbitOffsetBase"])+V(e.resource?["OrbitOffsetRange"])*rnd;
    Vector3 freq=V(e.resource?["OrbitFrequencyBase"])+V(e.resource?["OrbitFrequencyRange"])*rnd;
    Vector3 phase=V(e.resource?["OrbitPhaseBase"])+V(e.resource?["OrbitPhaseRange"])*rnd;
    Vector3 angle=phase+freq*relative;
    Vector3 orbit=new Vector3(offset.x*(freq.z*Mathf.Cos(angle.z)-freq.y*Mathf.Sin(angle.y)),offset.y*(freq.x*Mathf.Cos(angle.x)-freq.z*Mathf.Sin(angle.z)),offset.z*(freq.y*Mathf.Cos(angle.y)-freq.x*Mathf.Sin(angle.x)));
    p.position+=orbit*dt;
   }
  }
  Vector3 PointAttraction(Emitter e,Particle p){
   if(!e.modules.Any(m=>m.enabled&&m.type=="ParticleModuleAttractorPointGravity"))return Vector3.zero;
   Vector3 point=V(e.info?["PointAttractorPosition"]);if(!e.local)point=pose.Origin+pose.rotation*point;
   var delta=point-p.position;float radiusSq=F(e.info,"PointAttractorRadiusSq"),distanceSq=delta.sqrMagnitude;
   if(distanceSq<=1e-6f||distanceSq>radiusSq)return Vector3.zero;
   float strength=e.info?["PointAttractorStrength"]?["Table"]?["Values"]?[0]?.Value<float>()??0;
   // Practical host inverse-square attraction using the cooked mass/radius.
   // Near-center softening prevents a singular integration; shader parity unproven.
   return delta.normalized*(strength/Mathf.Max(distanceSq,radiusSq*.01f));
  }
  void Integrate(RuntimeEmitter r,Particle p,float dt,float age,CrowFxPose current) {
   if(r.data.type=="Ribbon") {
    // Crow has only initial velocity: do not borrow the witch's velocity-over-
    // life multiplier, and integrate every shared ribbon endpoint exactly once.
    p.position+=p.velocity*dt;p.ribbon.Position=ToRibbon(p.position);p.ribbon.RelativeTime=age/p.life;return;
   }
   // UE reference ParticleSimulationShader.usf:157-171,558-588: explicit
   // half-acceleration position step, then velocity; not analytic drag.
   var e=r.data;Vector3 a=p.acceleration-p.drag*p.velocity;
   p.position+=dt*(p.velocity+.5f*a*dt);p.velocity+=a*dt;
   if(e.type=="GPU") {
    float relative=age/p.life,rnd=p.gpuOrbitRandom;
    Vector3 offset=V(e.resource?["OrbitOffsetBase"])+V(e.resource?["OrbitOffsetRange"])*rnd;
    Vector3 freq=V(e.resource?["OrbitFrequencyBase"])+V(e.resource?["OrbitFrequencyRange"])*rnd;
    Vector3 phase=V(e.resource?["OrbitPhaseBase"])+V(e.resource?["OrbitPhaseRange"])*rnd;
    // Reference shader 644-652 uses normalized age and correlated RandomOrbit.
    Vector3 angle=phase+freq*relative;
    Vector3 orbit=new Vector3(offset.x*(freq.z*Mathf.Cos(angle.z)-freq.y*Mathf.Sin(angle.y)),offset.y*(freq.x*Mathf.Cos(angle.x)-freq.z*Mathf.Sin(angle.z)),offset.z*(freq.y*Mathf.Cos(angle.y)-freq.x*Mathf.Sin(angle.x)));
    p.position+=orbit*dt;
   }
  }
  static Vector4 Sample(Vector4[] values,float t,Vector4 fallback) {
   if(values==null||values.Length==0)return fallback;float f=Mathf.Clamp01(t)*(values.Length-1);int i=(int)f;return Vector4.LerpUnclamped(values[i],values[Math.Min(i+1,values.Length-1)],f-i);
  }
  static float PackedScalar(JToken distribution,float time,float random) {
   var table=distribution?["Table"] as JObject;if(table==null)return 0;
   var values=table["Values"] as JArray;if(values==null||values.Count==0)return 0;
   int stride=I(table,"EntryStride",1);if(stride<=0||values.Count%stride!=0)throw new InvalidDataException("Invalid Gerrod packed scalar stride");
   int count=I(table,"EntryCount",values.Count/stride);if(count<=0||count*stride!=values.Count)throw new InvalidDataException("Invalid Gerrod packed scalar count");float x=Mathf.Clamp((time-F(table,"TimeBias"))*F(table,"TimeScale"),0,count-1);int a=(int)x,b=Math.Min(a+1,count-1);
   int sub=I(table,"SubEntryStride");float av=values[a*stride].Value<float>(),bv=values[b*stride].Value<float>();
   if(sub>0){av=Mathf.LerpUnclamped(av,values[a*stride+sub].Value<float>(),random);bv=Mathf.LerpUnclamped(bv,values[b*stride+sub].Value<float>(),random);}
   return Mathf.LerpUnclamped(av,bv,x-a);
  }
  static Vector4 Dynamic(Emitter e,Particle p,float relative,float emitterTime) {
   Vector4 v=Vector4.one;foreach(var m in e.modules)if(m.enabled&&m.type=="ParticleModuleParameterDynamic") {
    var definitions=m.props?["DynamicParams"] as JArray;
    for(int i=0;i<4;i++) {var definition=definitions!=null&&i<definitions.Count?definitions[i]:null;
     string method=S(definition,"ValueMethod","EDPV_UserSet");float value;
     if(method=="EDPV_UserSet")value=m.Get("DynamicParams."+i+".ParamValue")?.At(B(definition,"bUseEmitterTime")?emitterTime:relative,p.random.x)??1;
     else if(method=="EDPV_VelocityX")value=p.velocity.x;else if(method=="EDPV_VelocityY")value=p.velocity.y;else if(method=="EDPV_VelocityZ")value=p.velocity.z;else if(method=="EDPV_VelocityMag")value=p.velocity.magnitude;
     else throw new InvalidDataException("Unsupported Crow dynamic method "+method);
     v[i]=B(definition,"bSpawnTimeOnly")&&relative>0?p.dynamic[i]:value;
    }
   }return v;
  }
  static WitchFlightRibbonMotion.V3 ToRibbon(Vector3 v) {return new WitchFlightRibbonMotion.V3(v.x,v.y,v.z);}
  static Vector3 FromRibbon(WitchFlightRibbonMotion.V3 v) {return new Vector3(v.X,v.Y,v.Z);}
  void EmitRibbon(RuntimeEmitter r,double from,double to,CrowFxPose oldPose,CrowFxPose nowPose) {
   if(to<=from)return;var e=r.data;
   // A new native trail gets a fresh CurrentSizes entry after its last live
   // particle has expired. One emitter here owns one active trail at a time.
   if(r.parts.Count==0)r.ribbonSignedSizeCached=false;
   if(e.loops>0&&from>=(e.duration+e.delay)*e.loops){r.finished=true;return;}
   var sourceModule=e.modules.FirstOrDefault(m=>m.enabled&&m.type=="ParticleModuleTrailSource");
   string sourceName=S(sourceModule?.props,"SourceName","TrailBase");
   var sourceEmitter=emitters.FirstOrDefault(x=>x.data.name==sourceName);
   if(sourceEmitter==null)throw new InvalidDataException("Crow ribbon source missing "+sourceName);
   bool newSource=r.trailSource==null;
   if(r.trailSource!=null&&(!sourceEmitter.parts.Contains(r.trailSource)||(to-r.trailSource.born)/r.trailSource.life>1))r.trailSource=null;
   if(r.trailSource==null&&sourceEmitter.parts.Count>0) {
    string selection=S(sourceModule?.props,"SelectionMethod","EPSSM_Sequential");
    if(selection!="EPSSM_Random")throw new InvalidDataException("Unsupported Crow trail source selection "+selection);
    r.trailSource=sourceEmitter.parts[Math.Min(sourceEmitter.parts.Count-1,(int)(Random01()*sourceEmitter.parts.Count))];newSource=true;
   }
   if(r.trailSource==null) {r.movement.ResetSource(ToRibbon(nowPose.Origin),0);return;}
   // Shipping ResolveSourcePoint caches the selected physical particle until
   // it disappears or RelativeTime>1. It adds SimulationToWorld.GetOrigin()
   // without rotating the particle Location (TrailBase is local at zero).
   Vector3 sourcePosition=r.trailSource.position+(sourceEmitter.data.local?nowPose.Origin:Vector3.zero);
   if(!r.movement.Ready||newSource)r.movement.ResetSource(ToRibbon(sourcePosition),(float)to);
   r.movement.ObserveSource(ToRibbon(sourcePosition),(float)to);
   var plan=r.movement.Plan((float)(to-from),(float)to,r.parts.Count,r.ribbonSettings);
   if(plan.Count<=0)return;
   int overflow=Math.Max(0,r.parts.Count+plan.Count-e.maxTrail);if(overflow>0)r.parts.RemoveRange(0,Math.Min(overflow,r.parts.Count));
   plan.Count=Math.Min(plan.Count,e.maxTrail-r.parts.Count);
   for(int i=0;i<plan.Count;i++) {
    var sample=plan.Sample(i);var p=Spawn(r,to-sample.PartialSeconds,nowPose);
    // Ribbon StartVelocity is sampled at the current tick's emitter time for
    // the entire movement batch, rather than the individual partial birth time.
    var vm=e.modules.FirstOrDefault(m=>m.enabled&&m.type=="ParticleModuleVelocity");
    var lm=e.modules.FirstOrDefault(m=>m.enabled&&m.type=="ParticleModuleLocation");
    Vector3 vel=Vector(vm?.Get("StartVelocity"),EmitterTime(e,to),Vector3.zero);
    Vector3 offset=Vector(lm?.Get("StartLocation"),EmitterTime(e,to),Vector3.zero);
    p.velocity=nowPose.rotation*vel;p.position=FromRibbon(sample.Position)+nowPose.rotation*offset+p.velocity*sample.PartialSeconds;
    p.ribbon=new WitchFlightRibbonMotion.Endpoint{Id=r.born,Lifetime=p.life,RelativeTime=sample.PartialSeconds/p.life,TrailSpawnTime=sample.TrailSpawnTime,Position=ToRibbon(p.position),Velocity=ToRibbon(p.velocity),BaseVelocity=ToRibbon(p.velocity),SpawnedTessellationPoints=sample.SpawnedTessellationPoints};
    if(sample.PartialSeconds<=p.life)r.parts.Add(p);
   }
   plan.CommitSuccessfulMovementSpawn();
  }
  void Render(RuntimeEmitter r,CrowFxPose current) {
   // Retry after a missing or replaced host camera; registration is idempotent.
   RegisterRenderer(r);
   r.vertices.Clear();r.colors.Clear();r.uv0.Clear();r.uv1.Clear();r.clock.Clear();r.parameters.Clear();r.basis.Clear();r.triangles.Clear();
   if(r.data.type=="Ribbon")RenderRibbon(r,current);else {
    IEnumerable<Particle> order=r.parts;
    if(r.data.sort=="PSORTMODE_ViewProjDepth")order=r.parts.OrderByDescending(p=>(r.data.local?current.rotation*p.position:p.position).x);
    foreach(var p in order){if(r.data.type=="Mesh")RenderSourceMesh(r,p,current);else RenderSprite(r,p,current);}
   }
   r.mesh.Clear();if(r.vertices.Count==0)return;
   if(groundMask!=null)groundMask.Apply(r.vertices,r.colors,r.uv0,r.uv1,r.parameters,r.clock,r.triangles,r.basis);
   r.mesh.SetVertices(r.vertices);r.mesh.SetColors(r.colors);r.mesh.SetUVs(0,r.uv0);r.mesh.SetUVs(1,r.uv1);r.mesh.SetUVs(2,r.parameters);r.mesh.SetUVs(3,r.clock);r.mesh.SetTriangles(r.triangles,0);r.mesh.RecalculateBounds();
   if(r.basis.Count==r.vertices.Count)r.mesh.SetUVs(4,r.basis);
  }
  static bool GpuUsesSquareXY(string alignment) {return alignment=="PSA_FacingCameraPosition"||alignment=="PSA_Square"||alignment=="PSA_FacingCameraDistanceBlend";}
   void Attributes(RuntimeEmitter r,Particle p,CrowFxPose current,out Color color,out Vector2 size,out float rotation,out float subimage,out Vector4 dynamic) {
   var e=r.data;bool squareGpuXY=e.type=="GPU"&&GpuUsesSquareXY(e.alignment);float age=(float)Math.Max(0,elapsed-p.born),relative=Mathf.Clamp01(age/p.life);Vector3 s=p.size;Vector4 c=p.startColor;subimage=0;
   if(e.type=="GPU") {
    // Constant cooked curves omit their samples and retain the value in Bias.
    // Shield rocks and Gargoyle sparks use this path (Bias=40 and 60).
    c=Sample(e.color,relative,Vector4.one);var misc=Sample(e.misc,relative,V4(e.resource?["MiscBias"]));
    Vector3 inv=V(e.info?["InvMaxSize"],Vector3.one);
    // BuildNewParticles applies a Square-flag size-payload Y=X branch;
    // cooked size-curve and SizeBySpeed XY channels independently after that override; the
    // owner LocalToWorldScale binding remains a separate step below.
    Vector2 norm=new Vector2(Mathf.Abs(s.x)*inv.x,Mathf.Abs(s.y)*inv.y);if(squareGpuXY)norm.y=norm.x;
    s.x=norm.x*misc.x;s.y=norm.y*misc.y;subimage=misc.z;
    Vector4 speed=V4(e.resource?["SizeBySpeed"],new Vector4(0,0,1,1));float magnitude=p.velocity.magnitude;
    s.x*=Mathf.Min(Mathf.Max(speed.x*magnitude,1),speed.z);s.y*=Mathf.Min(Mathf.Max(speed.y*magnitude,1),speed.w);
   } else foreach(var m in e.modules)if(m.enabled)switch(m.type) {
    case "ParticleModuleColorOverLife": {
     Vector3 rgb=m.Get("ColorOverLife")?.V(relative,p.random)??Vector3.one;c=new Vector4(rgb.x,rgb.y,rgb.z,m.Get("AlphaOverLife")?.At(relative,p.random.x)??1);break;
    }
    case "ParticleModuleSizeMultiplyLife": {
     Vector3 mul=m.Get("LifeMultiplier")?.V(relative,p.random)??Vector3.one;
     if(B(m.props,"MultiplyX",true))s.x*=mul.x;if(B(m.props,"MultiplyY",true))s.y*=mul.y;if(B(m.props,"MultiplyZ",true))s.z*=mul.z;break;
    }
    case "ParticleModuleSizeScaleBySpeed": {
     Vector3 scale=V(m.props?["SpeedScale"],Vector3.one),max=V(m.props?["MaxScale"],Vector3.one);float speed=p.velocity.magnitude;
     s.x*=Mathf.Min(Mathf.Max(speed*scale.x,1),max.x);s.y*=Mathf.Min(Mathf.Max(speed*scale.y,1),max.y);break;
    }
    case "ParticleModuleSubUV":subimage=m.Get("SubImageIndex")?.At(relative,p.random.x)??0;break;
   }
   color=new Color(c.x,c.y,c.z,c.w);
   // EL Shipping GPU draw uploads PSC scale without abs. ScreenAlignment
   // numeric <= 1 (FacingCameraPosition=0, Square=1) duplicates X into both axes; the
   // Rectangle (2) and Velocity (3) retain X/Y; FacingCameraDistanceBlend (6) uses X/X.
   // This enum branch is shared with GPU payload XY normalization above.
   float scaleY=squareGpuXY?current.scale.x:current.scale.y;
   size=new Vector2(s.x*current.scale.x*current.units,s.y*scaleY*current.units);
   rotation=p.rotation+p.rotationRate*age;
   dynamic=Dynamic(e,p,relative,e.type=="GPU"?r.tickEmitterTime:EmitterTime(e,elapsed));
  }
  void RenderSourceMesh(RuntimeEmitter r,Particle p,CrowFxPose current) {
   Attributes(r,p,current,out var color,out var unused,out float turns,out float image,out var dynamic);
   float relative=Mathf.Clamp01((float)(elapsed-p.born)/p.life);Vector3 size=p.size;
   foreach(var m in r.data.modules)if(m.enabled&&m.type=="ParticleModuleSizeMultiplyLife"){
    var mul=m.Get("LifeMultiplier")?.V(relative,p.random)??Vector3.one;
    if(B(m.props,"MultiplyX",true))size.x*=mul.x;if(B(m.props,"MultiplyY",true))size.y*=mul.y;if(B(m.props,"MultiplyZ",true))size.z*=mul.z;
   }
   var e=r.data;float meshAge=(float)Math.Max(0,elapsed-p.born);
   Vector3 turns3=p.meshRotationTurns+p.meshRotationRate*meshAge;
   // Deterministic host integration of the original lifetime rotation curve.
   // Only new skills use this branch; accepted spirit renderers are separate.
   foreach(var mod in e.modules)if(mod.enabled&&mod.type=="ParticleModuleMeshRotationRateOverLife"){
    var curve=mod.Get("RotRate");if(curve==null)continue;Vector3 integrated=Vector3.zero;int steps=Math.Max(1,(int)Math.Ceiling(meshAge*120));
    for(int k=0;k<steps;k++)integrated+=curve.V(meshAge*(k+.5f)/steps/p.life,p.random)*(meshAge/steps);
    turns3=p.meshRotationTurns+(B(mod.props,"bScaleRotRate")?Vector3.Scale(p.meshRotationRate,integrated):integrated);
   }
   var authored= p.meshRotation*CrowFxPose.Rotator(turns3.y*360,turns3.z*360,turns3.x*360);
   var rotation=e.local?current.rotation*authored:authored;
   var geometry=SiegridMeshData.Get((string)e.typeProps?["Mesh"]?["ObjectName"]);
   Vector3 center=e.local?current.Origin+current.rotation*Vector3.Scale(current.scale,p.position):p.position;
   int h=I(e.required?["sourceProperties"],"SubImages_Horizontal",1),v=I(e.required?["sourceProperties"],"SubImages_Vertical",1);
   int frame=Mathf.Clamp((int)Math.Floor(image),0,h*v-1),next=Math.Min(frame+1,h*v-1);float fraction=image-Mathf.Floor(image);int start=r.vertices.Count;
   for(int i=0;i<geometry.Vertices.Length;i++){
    // Local particles: particle scale/rotation, then component scale/rotation.
    // Nonuniform component scaling cannot commute through particle rotation.
    Vector3 vertex=e.local
      ?current.rotation*Vector3.Scale(current.scale,authored*Vector3.Scale(p.meshPreRotation*geometry.Vertices[i],size))
      :rotation*Vector3.Scale(p.meshPreRotation*geometry.Vertices[i],Vector3.Scale(size,current.scale));
    r.vertices.Add(current.Project(center+vertex));r.colors.Add(color);
    Vector2 uv=geometry.UV[i];float u=p.flipU?1-uv.x:uv.x,w=p.flipV?1-uv.y:uv.y;
    // Raw native mip blocks retain source UV orientation; PNG-style V inversion is incorrect here.
    r.uv0.Add(new Vector2((frame%h+u)/h,(frame/h+w)/v));r.uv1.Add(new Vector2((next%h+u)/h,(next/h+w)/v));r.parameters.Add(dynamic);r.clock.Add(new Vector2(fraction,Time.time));
   }
   foreach(int i in geometry.Indices)r.triangles.Add(start+i);
  }
  void RenderSprite(RuntimeEmitter r,Particle p,CrowFxPose current) {
   Attributes(r,p,current,out var color,out var size,out float turns,out float image,out var dynamic);
   size*=r.spriteDisplayScale;
   var e=r.data;Vector3 simulated=p.position;
   if(p.cpuOrbit!=null){var o=p.cpuOrbit.Offset;simulated+=new Vector3(o.X,o.Y,o.Z);}
   Vector3 sourcePosition=e.local?current.Origin+current.rotation*simulated:simulated;
   bool distortion=e.material=="MI_Yugami100";
   Vector3 center=(e.local?current:p.birthPose).Project(sourcePosition);bool gpu=e.type=="GPU";Vector2 right=Vector2.right,up=gpu||distortion?Vector2.down:Vector2.up;
   // CPU Square source packing duplicates X. Apply only the newly restored
   // distortion sprite until the other CPU families are independently audited.
   if(distortion&&e.alignment=="PSA_Square")size.y=size.x;
   if(e.alignment=="PSA_Velocity") {
    Vector3 velocity=e.local?current.rotation*p.velocity:p.velocity;Vector2 direction=new Vector2(velocity.y,velocity.z);
    if(direction.sqrMagnitude>1e-12){var dir=direction.normalized;up=gpu?-dir:dir;right=new Vector2(dir.y,-dir.x);}
   }
   float radians=turns*Mathf.PI*2,cs=Mathf.Cos(radians),sn=Mathf.Sin(radians);Vector2 rotatedRight=right*cs+up*sn,rotatedUp=-right*sn+up*cs;
   Vector2 pivot=new Vector2(-.5f,-.5f);
   if(e.type=="GPU") {var v=V(e.resource?["PivotOffset"],new Vector3(-.5f,-.5f,0));pivot=new Vector2(v.x,v.y);}
   else {var m=e.modules.FirstOrDefault(x=>x.enabled&&x.type=="ParticleModulePivotOffset");if(m!=null){var v=V(m.props?["PivotOffset"]);pivot+=new Vector2(v.x,v.y);}}
   int h=I(e.required?["sourceProperties"],"SubImages_Horizontal",1),vcount=I(e.required?["sourceProperties"],"SubImages_Vertical",1);
   int frame=Mathf.Clamp((int)Math.Floor(image),0,h*vcount-1),next=Math.Min(frame+1,h*vcount-1);float frac=image-Mathf.Floor(image);int start=r.vertices.Count;
   // Linear selects an integral SubUV image; only Linear_Blend mixes frames.
   if(e.material=="MI_Flame01"&&S(e.required?["sourceProperties"],"InterpolationMethod")=="PSUVIM_Linear"){next=frame;frac=0;}
   for(int i=0;i<4;i++) {
    float x=i==1||i==2?1:0,y=i>=2?1:0;Vector2 offset=rotatedRight*((x+pivot.x)*size.x)+rotatedUp*((y+pivot.y)*size.y);
    r.vertices.Add(center+new Vector3(offset.x,offset.y,0));r.colors.Add(color);
    float u=p.flipU?1-x:x;float v=gpu||distortion?y:1-y;float w=p.flipV?1-v:v;
    r.uv0.Add(AtlasUv(u,w,frame,h,vcount));r.uv1.Add(AtlasUv(u,w,next,h,vcount));r.parameters.Add(dynamic);r.clock.Add(new Vector2(frac,Time.time));
    if(distortion)r.basis.Add(new Vector4(rotatedRight.x,rotatedRight.y,rotatedUp.x,rotatedUp.y));
   }
   if(gpu||distortion){r.triangles.Add(start);r.triangles.Add(start+1);r.triangles.Add(start+2);r.triangles.Add(start);r.triangles.Add(start+2);r.triangles.Add(start+3);}else Quad(r,start);
  }
  static Vector2 AtlasUv(float u,float v,int frame,int h,int rows) {return new Vector2((frame%h+u)/h,(frame/h+v)/rows);}
  // Host billboards use BL,BR,TR,TL in XY and are viewed from -Z.
  // Clockwise front faces retain the original one-sided liquid/dust materials.
  static void Quad(RuntimeEmitter r,int n) {r.triangles.Add(n);r.triangles.Add(n+2);r.triangles.Add(n+1);r.triangles.Add(n);r.triangles.Add(n+3);r.triangles.Add(n+2);}
  void RenderRibbon(RuntimeEmitter r,CrowFxPose current) {
   if(r.parts.Count<2)return;
   var newest=r.parts.AsEnumerable().Reverse().ToArray();var endpoints=newest.Select(p=>p.ribbon).ToArray();
   WitchFlightRibbonMotion.RecalculateTangents(endpoints);
   float total=0;for(int i=1;i<newest.Length;i++)total+=(newest[i].position-newest[i-1].position).magnitude;
   float distance=0;Vector3 previous=newest[0].position;bool first=true;int lastPair=-1;
   for(int segment=0;segment<newest.Length-1;segment++) {
    var a=newest[segment];var b=newest[segment+1];int count=WitchFlightRibbonMotion.RenderingInterpolationCount(a.ribbon,b.ribbon,r.ribbonSettings);
    for(int step=first?-1:0;step<count;step++) {
     float alpha;Vector3 sourceCenter;
     if(step<0){alpha=1;sourceCenter=a.position;first=false;}
     else {var sample=WitchFlightRibbonMotion.RenderInterval(a.ribbon,b.ribbon,count,step);alpha=sample.WeightTowardNewer;sourceCenter=FromRibbon(sample.Position);}
     Attributes(r,a,current,out var ca,out var sa,out float ignoredA,out float imageA,out var da);
     Attributes(r,b,current,out var cb,out var sb,out float ignoredB,out float imageB,out var db);
     Color c=Color.LerpUnclamped(cb,ca,alpha);Vector4 dp=Vector4.LerpUnclamped(db,da,alpha);float width=Mathf.LerpUnclamped(sb.x,sa.x,alpha);
     Vector3 tangent=Vector3.LerpUnclamped(FromRibbon(b.ribbon.Tangent),FromRibbon(a.ribbon.Tangent),alpha);
     Vector2 direction=new Vector2(tangent.y,tangent.z);if(direction.sqrMagnitude<1e-12)direction=new Vector2(a.position.y-b.position.y,a.position.z-b.position.z);
     Vector2 side=direction.sqrMagnitude>1e-12?new Vector2(-direction.y,direction.x).normalized:Vector2.up;
     distance+=(sourceCenter-previous).magnitude;previous=sourceCenter;float u=total>1e-6?distance/total:0;CrowFxPose drawPose=CrowFxPose.Lerp(b.birthPose,a.birthPose,alpha);Vector3 center=drawPose.Project(sourceCenter);int pair=r.vertices.Count;
     for(int i=0;i<2;i++) {float offset=RibbonEdgeOffset(width,i!=0);r.vertices.Add(center+new Vector3(side.x*offset,side.y*offset,0));r.colors.Add(c);r.uv0.Add(new Vector2(u,i));r.uv1.Add(new Vector2(u,i));r.parameters.Add(dp);r.clock.Add(new Vector2(0,Time.time));}
     if(lastPair>=0){r.triangles.Add(lastPair);r.triangles.Add(pair);r.triangles.Add(pair+1);r.triangles.Add(lastPair);r.triangles.Add(pair+1);r.triangles.Add(lastPair+1);}lastPair=pair;
    }
   }
  }
  void EnsureGpuRandom(RuntimeEmitter r) {
   if(r.gpuRandomReady)return;
   // Original GPU packet interpolation has a stream per emitter (+0x288),
   // separate from component SpawnModules (+0x648). Shipping Init consumes
   // one component fraction, truncates it to integer seed (normally zero),
   // then consumes the first GPU fraction for EmitterInstRandom (+0x294).
   // Init tail-calls 1426C8DB0, whose entry consumes a second GPU fraction
   // for LocalVF rotation even when no LocalVF is present.
   r.gpuRandomState=(uint)(int)Random01();r.emitterInstRandom=Fraction(ref r.gpuRandomState);Fraction(ref r.gpuRandomState);r.gpuRandomReady=true;
  }
  float GpuRandom01(RuntimeEmitter r) {EnsureGpuRandom(r);return Fraction(ref r.gpuRandomState);}
  static float Fraction(ref uint state) {state=unchecked(state*0x0BB38435u+0x3619636Bu);return (state>>9)/8388608f;}
  static float GlobalRandom01() {globalRandomState=unchecked(globalRandomState*0x0BB38435u+0x3619636Bu);return (globalRandomState&0x7FFFFFu)/8388608f;}
  float Random01() {return Fraction(ref randomState);}
  Vector3 Random3() {return new Vector3(Random01(),Random01(),Random01());}
 }
}
