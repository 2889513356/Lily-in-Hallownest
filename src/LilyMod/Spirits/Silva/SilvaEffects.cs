using System;
using System.IO;
using System.Collections.Generic;
using Newtonsoft.Json;
using UnityEngine;
using Object=UnityEngine.Object;
namespace LilyMod {
// Independent of combo lifetime. A later cast cannot move the previous cast's world particles.
[DefaultExecutionOrder(350)] internal sealed class SilvaEffects : MonoBehaviour {
 internal static void PlayRelease(SilvaEvent cue,Transform spiritRoot,Transform logicalFeet,int facing,float worldUnitsPerSourceUnit,int sortingLayerID,int bodyOrder,float lateness=0){
  if(cue==null||cue.Kind!=SilvaEventKind.Particle||!logicalFeet)return;
  Spawn(cue.SourceKey,spiritRoot,facing,worldUnitsPerSourceUnit,sortingLayerID,bodyOrder,cue.Offset,cue.RotationEuler,cue.Scale,cue.SortLayer,lateness,logicalFeet.position,cue.AttachToBone?logicalFeet:null);
 }
 internal static void PlayCharge(SilvaChargeSpec charge,Transform pawnRoot,int facing,float worldUnitsPerSourceUnit,int sortingLayerID,int bodyOrder,float lateness=0){
  if(charge!=null)Spawn(charge.ChargeEffectKey,pawnRoot,facing,worldUnitsPerSourceUnit,sortingLayerID,bodyOrder,SilvaVec3.Zero,SilvaVec3.Zero,SilvaVec3.One,null,lateness);
 }
 sealed class Table {public float[] v; public int d,s,u; public float k,b; public FxCurve Decode()=>new FxCurve(d,s,u,k,b,v);}
 sealed class Layer {
  public string name,tex,noise,mesh;public float duration,delay,rate,speedX,speedY,accel; public int burst,tiles; public bool local,flip,align,plane,posX,radVel;
  public Dictionary<string,Table> curves; [JsonIgnore] public readonly Dictionary<string,FxCurve> C=new Dictionary<string,FxCurve>();
  public FxCurve Curve(string key){C.TryGetValue(key,out var c);return c;}
  public float Val(string key,float t,float rnd=0.5f,float fallback=0,int a=0){return C.TryGetValue(key,out var c)?c.At(t,rnd,a):fallback;}
  public Vector3 Vec(string key,float t,float rnd,float fallback=0){return C.TryGetValue(key,out var c)?c.V(t,rnd):new Vector3(fallback,fallback,fallback);}
 }
 sealed class Dot { public Vector3 position,velocity,size,spin,orbit,orbitStart,orbitRate,detached; public float rnd,life,born,turn,spinRate,meshRate,drag;public bool flipU,flipV; }
 sealed class Batch {
  public Layer l;public int sent;public Mesh mesh;public MeshRenderer render; public readonly List<Dot> dots=new List<Dot>();
  public readonly List<Vector3> verts=new List<Vector3>();public readonly List<Color> col=new List<Color>();public readonly List<Vector2> uv=new List<Vector2>(),uv2=new List<Vector2>();public readonly List<Vector4> dyn=new List<Vector4>();public readonly List<int> tri=new List<int>();
 }
 static Dictionary<string,Layer[]> systems; static AssetBundle bundle;static Shader shader;static readonly Dictionary<string,Material> materials=new Dictionary<string,Material>();static readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
 internal static string AssetRoot=Path.Combine(Path.GetDirectoryName(typeof(SilvaEffects).Assembly.Location),"skin","silva","fx");static bool warned;static int id;
 // Load the tables, bundle, textures and materials while equipping the spirit.
 // Spawn then only creates transient meshes; decoding PNGs must not delay the hammer frame.
 internal static void Preload(){try{Warm();foreach(var layers in systems.Values)foreach(var l in layers)if(l.name!="Distortion")Mat(l);}catch(Exception e){Warn(e);}}
 static void Warn(Exception e){if(!warned){warned=true;ModLog.Warn("Silva effect could not start: "+e);}}
 static void Warm(){if(systems!=null)return;var data=JsonConvert.DeserializeObject<Dictionary<string,Layer[]>>(File.ReadAllText(Path.Combine(AssetRoot,"cascade.json")));
  foreach(var group in data.Values)foreach(var layer in group){foreach(var kv in layer.curves)layer.C.Add(kv.Key,kv.Value.Decode());layer.curves=null;}
  bundle=AssetBundle.LoadFromFile(Path.Combine(AssetRoot,"elsilvacascade"));if(!bundle)throw new IOException("elsilvacascade");shader=bundle.LoadAsset<Shader>("Assets/ELSilvaCascade.shader");if(!shader||!shader.isSupported)throw new IOException("SilvaCascade unsupported");systems=data;
 }
 internal static Shader LoadShader(string path){Warm();var found=bundle.LoadAsset<Shader>(path);if(!found||!found.isSupported)throw new IOException(path+" unsupported");return found;}
 static Texture2D Texture(string key){if(textures.TryGetValue(key,out var t))return t;t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(Path.Combine(AssetRoot,key+".png")))){Object.Destroy(t);throw new IOException(key);}t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;t.name=key;t.Apply(false,true);textures.Add(key,t);return t;}
 static Material Mat(Layer l){var key=l.tex+"/"+l.noise;if(materials.TryGetValue(key,out var m))return m;m=new Material(shader){name="Silva/"+key,mainTexture=Texture(l.tex)}; if(!string.IsNullOrEmpty(l.noise)){m.SetTexture("_NoiseTex",Texture(l.noise));m.SetFloat("_IsArc",1);}materials.Add(key,m);return m;}
 internal static void ReleaseResources(){SilvaHdrComposite.Shutdown();foreach(var m in materials.Values)if(m)Object.Destroy(m);materials.Clear();foreach(var t in textures.Values)if(t)Object.Destroy(t);textures.Clear();if(bundle)bundle.Unload(false);bundle=null;shader=null;systems=null;warned=false;}
 static void Spawn(string key,Transform owner,int facing,float units,int sortLayer,int order,SilvaVec3 off,SilvaVec3 rot,SilvaVec3 scale,string sort,float late,Vector3? detachedOrigin=null,Transform attachmentRoot=null){
  if(!LilyPlugin.AttackFx||!owner||units<=0)return;GameObject go=null;
  try{Warm();var layers=systems[key.ToLowerInvariant()];go=new GameObject("SilvaFx/"+key);go.layer=owner.gameObject.layer;var fx=go.AddComponent<SilvaEffects>();fx.follow=attachmentRoot?attachmentRoot:(detachedOrigin.HasValue?null:owner);fx.offset=new Vector3(off.X*(facing<0?-1:1),off.Z,0)*units;fx.origin=(detachedOrigin??owner.position)+fx.offset;fx.started=Time.time-Mathf.Max(0,late);fx.units=units;
   var turn=Quaternion.Euler(0,0,rot.X);float mirror=Mathf.Cos(rot.Y*Mathf.Deg2Rad)*(facing<0?-1:1);fx.basis=Matrix4x4.Scale(new Vector3(mirror,1,1))*Matrix4x4.Rotate(turn)*Matrix4x4.Scale(new Vector3(scale.X,scale.Z,1));fx.zbias=sort!=null&&sort.EndsWith("::EnemyBack",StringComparison.Ordinal)?.012f:(sort!=null&&sort.Contains("AboveEnemyBelowPlayer")?.001f:-.012f);
   fx.rng=new System.Random(unchecked(++id*486187739));float tail=0;for(int j=0;j<layers.Length;j++){var l=layers[j];if(l.name=="Distortion"){
    // The project compositor accepts the same export-layout profile as Silva. Register the exact data under Silva's own key.
    if(!DistortionData.All.ContainsKey(key))DistortionData.All.Add(key,new DistortionData.Profile{Duration=l.duration,Delay=l.delay,Rate=l.rate,Burst=l.burst,Life=l.Curve("life"),Size=l.Curve("size"),Velocity=l.Curve("vel"),Location=l.Curve("loc"),Envelope=l.Curve("dp0")});
    var ownerRenderer=owner.GetComponentInChildren<Renderer>();if(ownerRenderer)DistortionFx.Spawn(key,fx.origin,new Vector3(mirror*scale.X*units,scale.Z*units,1),Quaternion.Euler(0,0,rot.X*mirror),ownerRenderer,late,attachmentRoot);continue;}
    var child=new GameObject(l.name);child.layer=go.layer;child.transform.SetParent(go.transform,false);var b=new Batch{l=l,mesh=new Mesh{name="Silva/"+l.name},render=child.AddComponent<MeshRenderer>()};b.mesh.MarkDynamic();child.AddComponent<MeshFilter>().sharedMesh=b.mesh;b.render.sharedMaterial=Mat(l);b.render.sortingLayerID=sortLayer;b.render.sortingOrder=order;b.render.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;b.render.receiveShadows=false;fx.batches.Add(b);
    SilvaHdrComposite.Register(b.render);var life=l.Curve("life");tail=Mathf.Max(tail,l.delay+l.duration+Mathf.Max(life.At(0,0),life.At(0,1)));}
   fx.end=tail+.025f;fx.Step(Mathf.Max(0,late));if(id<=14)ModLog.Info("Silva FX "+key+" units="+units.ToString("F5")+" basis="+mirror+" source="+sort+" draws="+fx.batches.Count);
  }catch(Exception e){if(go)Object.Destroy(go);Warn(e);}
 }
 Transform follow;Vector3 origin,offset;Matrix4x4 basis;float units,started,end,zbias;System.Random rng;readonly List<Batch> batches=new List<Batch>();
 float Rand()=>(float)rng.NextDouble();Vector3 RVec(Layer l,string key,float t){var c=l.Curve(key);return c==null?Vector3.zero:new Vector3(c.At(t,Rand(),0),c.At(t,Rand(),1),c.At(t,Rand(),2));}
 void LateUpdate(){if(!LilyPlugin.AttackFx){Destroy(gameObject);return;}float age=Time.time-started;if(age>end){Destroy(gameObject);return;}Step(Mathf.Max(0,age));}
 internal void Step(float time){if(follow)origin=follow.position+offset;transform.position=origin;for(int i=0;i<batches.Count;i++){var b=batches[i];var l=b.l;float age=time-l.delay; if(age<0)continue;
  int total=l.burst+(int)Math.Floor(Math.Min(age,l.duration)*l.rate+.0001f);while(b.sent<total){int n=b.sent++;float rel=n<l.burst?0:(n-l.burst+1)/l.rate; Add(b,l.delay+rel,rel);}
  b.verts.Clear();b.uv.Clear();b.uv2.Clear();b.dyn.Clear();b.col.Clear();b.tri.Clear();for(int j=0;j<b.dots.Count;){var p=b.dots[j];var elapsed=time-p.born;if(elapsed>=p.life){b.dots.RemoveAt(j);continue;}Draw(b,p,elapsed,i);j++;}
  b.render.enabled=b.verts.Count>0;if(!b.render.enabled)continue;b.mesh.Clear();b.mesh.SetVertices(b.verts);b.mesh.SetUVs(0,b.uv);b.mesh.SetUVs(1,b.uv2);b.mesh.SetUVs(2,b.dyn);b.mesh.SetColors(b.col);b.mesh.SetTriangles(b.tri,0,true);
 }}
 void Add(Batch b,float born,float rel){var l=b.l;var p=new Dot{rnd=Rand(),born=born,detached=origin}; p.life=Mathf.Max(.001f,l.Val("life",rel,Rand()));p.size=l.Vec("size",rel,Rand());p.velocity=RVec(l,"vel",rel);p.position=RVec(l,"loc",rel);p.spin=RVec(l,"startMesh",rel);p.turn=l.Val("spin",rel,Rand());p.spinRate=l.Val("spinRate",rel,Rand());p.meshRate=l.Val("rateMesh",rel,p.rnd,0,1);p.drag=l.Val("drag",rel,p.rnd);p.orbit=RVec(l,"orbit",rel);p.orbitStart=RVec(l,"orbitRot",rel);p.orbitRate=RVec(l,"orbitRate",rel);
  if(l.Curve("rad")!=null){float a=Rand()*2*Mathf.PI;float z=2*Rand()-1,r=Mathf.Sqrt(1-z*z);var v=new Vector3(r*Mathf.Cos(a),r*Mathf.Sin(a),z);if(l.plane){v.y=0;v.Normalize();}if(l.posX)v.x=Mathf.Abs(v.x);v*=l.Val("rad",rel,Rand());p.position+=v+RVec(l,"radLoc",rel);if(l.radVel)p.velocity+=v*l.Val("radSpeed",rel,Rand());}
  p.flipU=l.flip&&Rand()<.5f;p.flipV=l.flip&&Rand()<.5f;b.dots.Add(p);}
 static readonly Vector2[] corners={Vector2.zero,Vector2.right,Vector2.one,Vector2.up};
 void Draw(Batch b,Dot p,float age,int idx){var l=b.l;float u=age/p.life;var rgb=l.Vec("col",u,p.rnd,1);var color=new Color(rgb.x,rgb.y,rgb.z,l.Val("alpha",u,p.rnd,1));var k=l.Vec("sizeLife",u,p.rnd,1);bool isMesh=l.mesh.Length!=0,arc=l.mesh=="S_VerticalPlane_OS01";float w=p.size.x*k.x*(isMesh?100:l.speedX),h=(isMesh?p.size.z*k.z*100:p.size.y*k.y*l.speedY);
  float t=p.drag>1e-4f?(1-Mathf.Exp(-p.drag*age))/p.drag:age;var pos=p.position+p.velocity*t+new Vector3(0,0,.5f*l.accel*age*age);if(p.orbit.sqrMagnitude>.0001f)pos+=Quaternion.Euler((p.orbitStart+p.orbitRate*age)*360f)*p.orbit;
  var xy=basis.MultiplyVector(new Vector3(pos.x,pos.z,0))*units+(!l.local?p.detached-origin:Vector3.zero);xy.z+=zbias-idx*.0001f;
  float angle=isMesh?p.spin.y+p.meshRate*age:p.turn+p.spinRate*age;var rate=l.Curve("rateOver");if(rate!=null)angle+=p.life*rate.Integral(0,u,p.rnd,1);
  if(isMesh&&!arc)angle=p.spin.x; // Charge S_VerticalPlane uses source randomized roll around the billboard normal.
  if(l.align)angle=Mathf.Atan2(p.velocity.z+l.accel*age,p.velocity.x)/(2*Mathf.PI)-.25f;float sn=Mathf.Sin(angle*2*Mathf.PI),cs=Mathf.Cos(angle*2*Mathf.PI);
  var sub=Mathf.Clamp(l.Val("sub",u,p.rnd),0,l.tiles*l.tiles-1);int f=(int)sub,g=Math.Min(f+1,l.tiles*l.tiles-1);float inv=1f/l.tiles;
  var dyn=new Vector4(l.Val("dp0",u,p.rnd),l.Val("dp1",u,p.rnd,1),sub-f,0);int start=b.verts.Count;for(int i=0;i<4;i++){var c=corners[i];float x=(c.x-.5f)*w,y=(c.y-(arc?0f:.5f))*h;b.verts.Add(xy+basis.MultiplyVector(new Vector3(cs*x-sn*y,sn*x+cs*y,0))*units);b.col.Add(color);b.dyn.Add(dyn);float a=p.flipU?1-c.x:c.x,bb=p.flipV?1-c.y:c.y;b.uv.Add(new Vector2((f%l.tiles+a)*inv,1-(f/l.tiles+1-bb)*inv));b.uv2.Add(new Vector2((g%l.tiles+a)*inv,1-(g/l.tiles+1-bb)*inv));}b.tri.Add(start);b.tri.Add(start+1);b.tri.Add(start+2);b.tri.Add(start+2);b.tri.Add(start+3);b.tri.Add(start);
 }
 void OnDestroy(){foreach(var b in batches){SilvaHdrComposite.Unregister(b.render);if(b.mesh)Destroy(b.mesh);}}
} }

