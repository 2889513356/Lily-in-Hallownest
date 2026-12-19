using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
namespace LilyMod {
 // Groa and Gerrod own this separate renderer; accepted shared spirits keep their original pipeline.
 internal sealed class OriginalSpiritReturnPose:MonoBehaviour {
  internal const float Duration=.5f;
  static readonly Dictionary<int,OriginalSpiritReturnPose> poses=new Dictionary<int,OriginalSpiritReturnPose>();
  readonly List<Mesh> owned=new List<Mesh>();
  readonly List<Material> materials=new List<Material>();
  MeshRenderer source;int key;float age;bool done;
  internal static void Clear(MeshRenderer body){if(body==null)return;int id=body.GetInstanceID();if(poses.TryGetValue(id,out var p)){poses.Remove(id);if(p!=null)p.Finish();}}
  internal static void Begin(MeshRenderer body,Vector3 origin,float face,string sourceId){
   if(body==null||!body.enabled||!body.gameObject.activeInHierarchy)return;
   var filter=body.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null||filter.sharedMesh.vertexCount==0)return;
   Clear(body);var root=new GameObject("EL_OriginalReturn_"+sourceId);root.layer=body.gameObject.layer;
   try{
    var scene=body.gameObject.scene;if(scene.name=="DontDestroyOnLoad")scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
    if(scene.IsValid()&&scene.isLoaded&&scene!=root.scene)UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,scene);
    root.transform.SetPositionAndRotation(body.transform.position,body.transform.rotation);
    var p=root.AddComponent<OriginalSpiritReturnPose>();p.source=body;p.key=body.GetInstanceID();poses[p.key]=p;
    p.Build(body,filter.sharedMesh,face);
    if(p.materials.Count==0){p.Finish();return;}
    if(LilyPlugin.AttackFx)KnightSpiritTransitionFx.Emit(origin,body,false);
   }catch(Exception e){root.SetActive(false);Destroy(root);ModLog.Error("Original spirit return: "+e);}
  }
  void Build(MeshRenderer body,Mesh mesh,float face){
   var matrix=transform.worldToLocalMatrix*body.localToWorldMatrix;var points=mesh.vertices;
   for(int i=0;i<points.Length;i++)points[i]=matrix.MultiplyPoint3x4(points[i]);
   var colors=mesh.colors;if(colors.Length!=points.Length){colors=new Color[points.Length];for(int i=0;i<colors.Length;i++)colors[i]=Color.white;}
   var bounds=mesh.bounds;var min=matrix.MultiplyPoint3x4(bounds.min);var max=matrix.MultiplyPoint3x4(bounds.max);
   var mapping=new Vector4(Mathf.Min(min.x,max.x),Mathf.Min(min.y,max.y),1f/Mathf.Max(Mathf.Abs(max.x-min.x),.00001f),1f/Mathf.Max(Mathf.Abs(max.y-min.y),.00001f));
   var mats=body.sharedMaterials;
   for(int s=0;s<mesh.subMeshCount&&s<mats.Length;s++){
    var src=mats[s];if(src==null||src.mainTexture==null||mesh.GetIndexCount(s)==0)continue;
    var part=materials.Count==0?gameObject:new GameObject("EL_OriginalReturnPart");if(part!=gameObject){part.layer=gameObject.layer;part.transform.SetParent(transform,false);}
    var copy=new Mesh{name="Original return pose",indexFormat=mesh.indexFormat};owned.Add(copy);
    copy.vertices=points;copy.uv=mesh.uv;copy.colors=colors;copy.SetIndices(mesh.GetIndices(s),mesh.GetTopology(s),0);copy.RecalculateBounds();
    part.AddComponent<MeshFilter>().sharedMesh=copy;var draw=part.AddComponent<MeshRenderer>();
    var mat=new Material(GerrodMaterial.LoadShader("Assets/ELSpiritReturn.shader")){name="Original source dissolve",mainTexture=src.mainTexture};materials.Add(mat);
    mat.SetTexture("_Flow",GerrodMaterial.LoadReturnTexture("ELSpiritFlow"));mat.SetTexture("_Cloud",GerrodMaterial.LoadReturnTexture("ELSpiritCloud"));
    mat.SetVector("_ObjectBounds",mapping);mat.SetFloat("_MirrorX",face>0?1:0);mat.renderQueue=src.renderQueue;
    draw.sharedMaterial=mat;draw.sortingLayerID=body.sortingLayerID;draw.sortingOrder=body.sortingOrder;draw.shadowCastingMode=ShadowCastingMode.Off;draw.receiveShadows=false;
   }
   Apply();
  }
  void Apply(){float d=Mathf.Clamp01(age/Duration);foreach(var m in materials){m.SetFloat("_DissolveValue",d);m.SetFloat("_SourceTime",Time.time);float c=.25f*(1-d);m.SetVector("_Color",new Vector4(c,c,c,1));}}
  void Update(){if(done)return;if(source==null){Finish();return;}age+=Time.deltaTime;if(age>=Duration){Finish();return;}Apply();}
  void Finish(){if(done)return;done=true;if(poses.TryGetValue(key,out var v)&&ReferenceEquals(v,this))poses.Remove(key);gameObject.SetActive(false);Destroy(gameObject);}
  void OnDestroy(){if(poses.TryGetValue(key,out var v)&&ReferenceEquals(v,this))poses.Remove(key);foreach(var m in materials)if(m!=null)Destroy(m);foreach(var m in owned)if(m!=null)Destroy(m);}
 }
}
