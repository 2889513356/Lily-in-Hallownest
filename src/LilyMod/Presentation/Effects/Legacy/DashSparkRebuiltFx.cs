using System;
using System.IO;
using UnityEngine;
namespace LilyMod {
 public sealed class DashSparkRebuiltFx : MonoBehaviour {
  struct Spark { internal float born,flashStart,life,body,angle,spin; internal Vector3 position; }
  float lastFlashPeak=-1000f;
  readonly Spark[] sparks=new Spark[DashSparkProfile.Capacity];
  readonly Vector3[] vertices=new Vector3[DashSparkProfile.Capacity*4];
  readonly Color[] colors=new Color[DashSparkProfile.Capacity*4];
  readonly Vector2[] uv=new Vector2[DashSparkProfile.Capacity*4];
  readonly int[] indices=new int[DashSparkProfile.Capacity*6];
  static AssetBundle bundle; static Material material; static Texture2D texture;
  Transform owner; MeshRenderer sorting,renderer; Mesh mesh; System.Random rng;
  Vector3 previousAnchor,startAnchor; float started,previousTime,nextBirth,endAt,facing; int count,births,id;
  static int sequence;
  internal int BirthCount=>births; internal int LiveCount=>count;
  static void Load() {
   if(material!=null)return;
   string root=Path.GetDirectoryName(typeof(DashSparkRebuiltFx).Assembly.Location);
   bundle=AssetBundle.LoadFromFile(Path.Combine(root,"eldashsparkrebuilt"));
   var shader=bundle!=null?bundle.LoadAsset<Shader>("Assets/Effects/ELDashSparkRebuilt.shader"):null;
   if(shader==null||!shader.isSupported)throw new InvalidOperationException("Independent dash sparkle shader unavailable");
   // Linear packed source mask + soft light. Mipmaps prevent subpixel ray shimmer.
   texture=new Texture2D(2,2,TextureFormat.RGBA32,true,true);
   LilyActor.LoadPngStatic(texture,File.ReadAllBytes(Path.Combine(root,"skin/fx/movement_dash_spark_hdr.png")));
   texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Trilinear;texture.Apply(true,true);
   material=new Material(shader){name="DashSparkRebuilt-NoPulse",mainTexture=texture};
  }
  public static DashSparkRebuiltFx Create(Transform owner,MeshRenderer sorting,float facing) {
   try {Load();} catch(Exception e) {ModLog.Warn("DashSparkRebuilt disabled: "+e.Message);return null;}
   var go=new GameObject("EL-DashSparkRebuilt");go.layer=owner.gameObject.layer;
   var fx=go.AddComponent<DashSparkRebuiltFx>();fx.Initialize(owner,sorting,facing,++sequence);
   return fx;
  }
  internal void Initialize(Transform anchor,MeshRenderer source,float direction,int seed) {
   owner=anchor;sorting=source;facing=direction>=0?1:-1;id=seed; rng=new System.Random(seed*7919+37);
   started=Time.time;endAt=DashSparkProfile.MaxEmission;previousTime=0;previousAnchor=anchor.position;startAnchor=anchor.position;
   nextBirth=DashSparkProfile.Delay+Random01()*DashSparkProfile.InitialJitter;
   mesh=new Mesh(){name="DashSparkBatch"};mesh.MarkDynamic();
   gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;renderer=gameObject.AddComponent<MeshRenderer>();renderer.sharedMaterial=material;
   for(int i=0;i<DashSparkProfile.Capacity;i++){int v=i*4,k=i*6;uv[v]=new Vector2(0,0);uv[v+1]=new Vector2(1,0);uv[v+2]=new Vector2(1,1);uv[v+3]=new Vector2(0,1);indices[k]=v;indices[k+1]=v+1;indices[k+2]=v+2;indices[k+3]=v;indices[k+4]=v+2;indices[k+5]=v+3;}
   mesh.vertices=vertices;mesh.uv=uv;mesh.colors=colors;mesh.triangles=indices;
   if(id<=8)ModLog.Info("DashSparkRebuilt start v=9 peakInterval=0.025 sizeMultiplier=0.805 appendedGoldTail=0.80 rate=62.5 id="+id+" mvid="+typeof(DashSparkRebuiltFx).Module.ModuleVersionId);
  }
  float Random01(){return (float)rng.NextDouble();}
  public void EndEmission(){EndEmissionAt(Mathf.Max(0,Time.time-started));}
  internal void EndEmissionAt(float elapsed){endAt=Mathf.Min(endAt,elapsed);if(id<=8)ModLog.Info("DashSparkRebuilt stop id="+id+" end="+endAt.ToString("F4")+" births="+births);}
  void LateUpdate(){if(owner==null){Destroy(gameObject);return;}Advance(Time.time-started,owner.position);}
  internal void Advance(float elapsed,Vector3 anchor) {
   float stop=Mathf.Min(elapsed,endAt);
   while(nextBirth<stop && count<DashSparkProfile.Capacity) {
    float lerp=elapsed>previousTime?Mathf.Clamp01((nextBirth-previousTime)/(elapsed-previousTime)):1;
    Vector3 origin=Vector3.Lerp(previousAnchor,anchor,lerp);
    // Original dash: the emitter follows the character while each short-lived spark stays
    // where it was born, so the lit region advances from the dash start toward the front.
    // Host fit: interpolate the birth base along the travelled path by emission progress.
    float progress=Mathf.Clamp01((nextBirth-DashSparkProfile.Delay)/Mathf.Max(.001f,DashSparkProfile.TravelWindow-DashSparkProfile.Delay));
    Vector3 trail=Vector3.Lerp(startAnchor,origin,progress);
    var p=new Spark{born=nextBirth,life=Mathf.Lerp(DashSparkProfile.MinLife,DashSparkProfile.MaxLife,Random01()),
     position=trail+new Vector3(-1.2f*Random01()*facing,2f*Random01(),-.025f),
     body=Mathf.Lerp(.40f,.80f,Random01())*DashSparkProfile.SizeMultiplier,angle=0,spin=Mathf.Lerp(-.33f,.33f,Random01())*360};
    p.flashStart=DashSparkProfile.FlashStart(p.born,p.life,lastFlashPeak);
    lastFlashPeak=p.flashStart+p.life*DashSparkProfile.PeakFraction;
    sparks[count++]=p;births++;
    // Continuous schedule, not per-frame batches or a shared flash phase.
    nextBirth+=DashSparkProfile.BirthInterval(Random01());
   }
   for(int i=count-1;i>=0;i--)if(elapsed-sparks[i].flashStart>=DashSparkProfile.TotalLife(sparks[i].life))sparks[i]=sparks[--count];
   for(int i=0;i<DashSparkProfile.Capacity;i++){
    int v=i*4;if(i>=count){for(int j=0;j<4;j++){vertices[v+j]=Vector3.zero;colors[v+j]=Color.clear;}continue;}
    var p=sparks[i];float age=elapsed-p.flashStart;
    if(age<0){for(int j=0;j<4;j++){vertices[v+j]=Vector3.zero;colors[v+j]=Color.clear;}continue;}
    float scale,light;DashSparkProfile.EvaluateAge(age,p.life,out scale,out light);
    float half=p.body*scale; // 2x transparent padding: body itself is half the full quad.
    var rot=Quaternion.Euler(0,0,p.angle+p.spin*age);
    var centre=p.position+new Vector3(0,-.5f*9.8f*.02f*age*age,0);
    if(sorting!=null)centre.z=sorting.transform.position.z-.025f;
    vertices[v]=centre+rot*new Vector3(-half,-half,0);vertices[v+1]=centre+rot*new Vector3(half,-half,0);
    vertices[v+2]=centre+rot*new Vector3(half,half,0);vertices[v+3]=centre+rot*new Vector3(-half,half,0);
    float dot=DashSparkProfile.DotWeight(age,p.life);
    var c=new Color(light,dot,0,1);for(int j=0;j<4;j++)colors[v+j]=c;
   }
   if(sorting!=null){renderer.sortingLayerID=sorting.sortingLayerID;renderer.sortingOrder=sorting.sortingOrder;}
   mesh.vertices=vertices;mesh.colors=colors;mesh.RecalculateBounds();previousAnchor=anchor;previousTime=elapsed;
   if(elapsed>=endAt && count==0){if(id<=8)ModLog.Info("DashSparkRebuilt complete id="+id+" births="+births);Destroy(gameObject);}
  }
  void OnDisable(){if(renderer!=null)renderer.enabled=false;}
  void OnDestroy(){if(mesh!=null)Destroy(mesh);}
  internal static void ReleaseResources(){if(material!=null)Destroy(material);if(texture!=null)Destroy(texture);material=null;texture=null;if(bundle!=null)bundle.Unload(false);bundle=null;}
 }
}
