using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 // Visual-only background deformation. One composite for all overlapping waves.
 internal sealed class DistortionFx : MonoBehaviour {
  const int Capacity=48;
  static DistortionFx instance;
  static Material material; static Mesh quad; static AssetBundle bundle; static bool attempted;
  public static bool Enabled=true;
  public static float Strength=2f; // Host peak pixels at 1080p, not an EL projection coefficient.
  sealed class Emitter {
   public DistortionData.Profile Data; public Vector3 Origin,Scale,FollowOffset; public Quaternion Rotation; public Transform Follow;
   public float Started,Next,HostGain=1f; public bool BurstDone,CompositeAfterFx;
  }
  struct Particle {
   public Vector3 Start,Velocity; public Vector2 Size,Phase,Basis;
   public float Birth,Life,HostGain; public bool CompositeAfterFx; public FxCurve Envelope;
  }
  readonly List<Emitter> emitters=new List<Emitter>(16);
  readonly List<Particle> particles=new List<Particle>(Capacity);
  readonly Vector4[] poses=new Vector4[Capacity], shapes=new Vector4[Capacity], phases=new Vector4[Capacity];
  MeshRenderer surface; MaterialPropertyBlock props;
  int diagnostics,drawDiagnostics,activeWaves,sourceOrder;
  void OnWillRenderObject(){
   var camera=Camera.current;if(camera==null || surface==null || !surface.enabled || drawDiagnostics>=8)return;
   drawDiagnostics++;
   ModLog.Info("Space-wave DRAW camera="+camera.name+" target="+(camera.targetTexture!=null?camera.targetTexture.name:"screen")+" pixels="+camera.pixelWidth+"x"+camera.pixelHeight+" waves="+activeWaves+" bounds="+surface.bounds+" sorting="+surface.sortingLayerName+"/"+surface.sortingOrder+" strength="+Strength+" gain=4 normalPeak=0.25299437");
  }
  static bool Warm(){
   if(attempted)return material!=null;attempted=true;
   try{
    bundle=AssetBundle.LoadFromFile(Path.Combine(Path.GetDirectoryName(typeof(DistortionFx).Assembly.Location),"elrefraction"));
    if(bundle==null)throw new Exception("Missing elrefraction bundle");
    var shader=bundle.LoadAsset<Shader>("Assets/Effects/ELRefraction.shader");
    var noise=bundle.LoadAsset<Texture2D>("Assets/Effects/noise.png");
    if(shader==null || !shader.isSupported || noise==null)throw new Exception("Unsupported refraction shader or missing normal");
    material=new Material(shader){renderQueue=3000};material.SetTexture("_NormalTex",noise);
    quad=new Mesh { name="ELSpaceWaveQuad" };
    quad.vertices=new[]{new Vector3(-.5f,-.5f),new Vector3(.5f,-.5f),new Vector3(.5f,.5f),new Vector3(-.5f,.5f)};
    quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};quad.triangles=new[]{0,1,2,0,2,3};quad.RecalculateBounds();
    ModLog.Info("EL space-wave composite ready: summed offsets, single background sample; host peak pixels="+Strength+" source gain=4 (PS21191), effective="+4f*Strength);return true;
   }catch(Exception e){Release();attempted=true;ModLog.Warn("Refraction disabled safely: "+e.Message);return false;}
  }
  public static void Spawn(string key,Vector3 position,Vector3 units,Quaternion rot,Renderer source,float lateness=0,Transform follow=null){
   if(!Enabled || !LilyPlugin.AttackFx || source==null || Strength<=0)return;
   if(!DistortionData.All.TryGetValue(key,out var data)){ModLog.Warn("Missing refraction profile: "+key);return;}
   if(!Warm())return;
   if(instance==null){
    var go=new GameObject("ELIndependentSpaceWaves");go.layer=source.gameObject.layer;
    instance=go.AddComponent<DistortionFx>();go.AddComponent<MeshFilter>().sharedMesh=quad;
    instance.surface=go.AddComponent<MeshRenderer>();instance.surface.sharedMaterial=material;
    instance.surface.sortingLayerID=source.sortingLayerID;instance.surface.sortingOrder=source.sortingOrder;instance.sourceOrder=source.sortingOrder;
    instance.surface.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;instance.surface.receiveShadows=false;
    instance.props=new MaterialPropertyBlock();instance.surface.enabled=false;
   }
   // Current knight/executioner use the same world sorting band. Do not silently
   // render a different camera layer using a composite owned by the first one.
   if(instance.gameObject.layer!=source.gameObject.layer || instance.surface.sortingLayerID!=source.sortingLayerID || instance.sourceOrder!=source.sortingOrder){
    ModLog.Warn("Space-wave source sorting band mismatch: "+source.name);return;
   }
   var e=new Emitter{Data=data,Origin=position+new Vector3(0,0,.02f),Follow=follow,FollowOffset=follow?position-follow.position:Vector3.zero,Scale=units,Rotation=rot,Started=Time.time-Mathf.Max(0,lateness),Next=data.Delay,HostGain=key=="ps_s5010_a_01"?4f:1f,CompositeAfterFx=key=="ps_s5010_a_01"}; // Host visibility trial, not a recovered UE coefficient.
   instance.emitters.Add(e);instance.EmitDue(e,Time.time);instance.Draw(Time.time);
   if(instance.diagnostics++<12)ModLog.Info("Space-wave spawn "+key+" source="+source.name+" strength="+Strength+" mergedParticles="+instance.particles.Count);
  }
  void EmitDue(Emitter e,float now){
   float age=now-e.Started;var d=e.Data;
   if(!e.BurstDone && age>=d.Delay){
    e.BurstDone=true;for(int i=0;i<d.Burst;i++)Emit(e,e.Started+d.Delay,now);
    e.Next=d.Rate>0?d.Delay+1f/d.Rate:float.PositiveInfinity;
   }
   while(e.BurstDone && e.Next<=age && e.Next<d.Delay+d.Duration){
    Emit(e,e.Started+e.Next,now);e.Next+=1f/d.Rate;
   }
  }
  void Emit(Emitter e,float birth,float now){
   if(particles.Count>=Capacity)return;var d=e.Data;
   float life=d.Life.At(0,UnityEngine.Random.value);if(life<=0 || now-birth>=life)return;
   // Attached world-space systems move their emitter, not particles already born.
   // Losing the source freezes the last origin, including the original spawn offset.
   if(e.Follow)e.Origin=e.Follow.position+e.FollowOffset+new Vector3(0,0,.02f);
   var size=d.Size.V(0,UnityEngine.Random.value);var loc=d.Location.V(0,UnityEngine.Random.value);var vel=d.Velocity.V(0,UnityEngine.Random.value);
   Vector3 Map(Vector3 v)=>e.Rotation*new Vector3(v.x*e.Scale.x,v.z*e.Scale.y,0);
   float spin=UnityEngine.Random.value*360f;
   var basis=e.Rotation*Quaternion.Euler(0,0,spin)*Vector3.right;
   particles.Add(new Particle{Start=e.Origin+Map(loc),Velocity=Map(vel),Size=new Vector2(Mathf.Abs(size.x*e.Scale.x),Mathf.Abs(size.z*e.Scale.y)),
    Phase=new Vector2(UnityEngine.Random.value,UnityEngine.Random.value),Basis=new Vector2(basis.x,basis.y),Birth=birth,Life=life,Envelope=d.Envelope,HostGain=e.HostGain,CompositeAfterFx=e.CompositeAfterFx});
  }
  void LateUpdate(){
   if(surface==null)return;float now=Time.time;
   if(!Enabled || !LilyPlugin.AttackFx || Strength<=0){emitters.Clear();particles.Clear();surface.enabled=false;return;}
   for(int i=particles.Count-1;i>=0;i--)if(now-particles[i].Birth>=particles[i].Life)particles.RemoveAt(i);
   for(int i=emitters.Count-1;i>=0;i--){var e=emitters[i];EmitDue(e,now);if(now-e.Started>=e.Data.Delay+e.Data.Duration)emitters.RemoveAt(i);}
   Draw(now);
  }
  void Draw(float now){
   int count=0;bool afterFx=false;Vector2 min=new Vector2(float.PositiveInfinity,float.PositiveInfinity),max=new Vector2(float.NegativeInfinity,float.NegativeInfinity);float z=float.NegativeInfinity;
   for(int i=0;i<particles.Count;i++){
    var p=particles[i];float age=now-p.Birth;if(age<0 || age>=p.Life || p.Size.x<=0 || p.Size.y<=0)continue;
    float envelope=Mathf.Clamp01(p.Envelope.At(age/p.Life));if(envelope<=0.00001f)continue;
    afterFx|=p.CompositeAfterFx;
    var pos=p.Start+p.Velocity*age;var b=p.Basis;
    var extent=new Vector2(Mathf.Abs(b.x)*p.Size.x+Mathf.Abs(b.y)*p.Size.y,Mathf.Abs(b.y)*p.Size.x+Mathf.Abs(b.x)*p.Size.y)*.5f;
    min=Vector2.Min(min,new Vector2(pos.x,pos.y)-extent);max=Vector2.Max(max,new Vector2(pos.x,pos.y)+extent);z=Mathf.Max(z,pos.z);
    poses[count]=new Vector4(pos.x,pos.y,b.x,b.y);shapes[count]=new Vector4(1f/p.Size.x,1f/p.Size.y,envelope,p.HostGain);phases[count]=new Vector4(p.Phase.x,p.Phase.y,0,0);count++;
   }
   // Grab after the transparent staff particles, otherwise their later draw
   // paints an undistorted arc over the refracted background.
   surface.sortingOrder=sourceOrder+(afterFx?1:0);
   activeWaves=count;surface.enabled=count>0;if(count==0)return;
   transform.position=new Vector3((min.x+max.x)*.5f,(min.y+max.y)*.5f,z);transform.localScale=new Vector3(max.x-min.x,max.y-min.y,1);
   props.SetInt("_ParticleCount",count);props.SetVectorArray("_WavePose",poses);props.SetVectorArray("_WaveShape",shapes);props.SetVectorArray("_WavePhase",phases);
   props.SetFloat("_Strength",Mathf.Clamp(Strength,0,6));props.SetFloat("_SharedTime",now);props.SetFloat("_RadialMask",1);props.SetFloat("_ScrollY",.1f);props.SetFloat("_DepthFade",1);
   // PS 21191 writes 4*fade*screenNormal.xy into the UE distortion accumulation
   // buffer. The host peak-pixel normalization had absorbed that factor, leaving
   // only 4 px of displacement even with Strength=4. Restore the source gain here
   // (wave shape/mask/envelope unchanged) instead of inventing a larger halo.
   props.SetFloat("_OutputGain",4f);surface.SetPropertyBlock(props);
  }
  static void Release(){if(material!=null)Destroy(material);if(quad!=null)Destroy(quad);if(bundle!=null)bundle.Unload(true);material=null;quad=null;bundle=null;attempted=false;}
  void OnDestroy(){if(instance!=this)return;instance=null;emitters.Clear();particles.Clear();Release();}
 }
}
