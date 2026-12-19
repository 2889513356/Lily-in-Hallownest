using System.IO;
using UnityEngine;
namespace LilyMod {
 public partial class LilyActor {
  GameObject auraObject;
  MeshRenderer auraRenderer;
  Material auraMaterial;
  Texture2D auraTexture;
  Mesh auraMesh;
  LilyCompanionFx companionFx;
  bool auraAttempted;
  void UpdateLilyAura() {
   UpdateRestLight();
   if(!auraAttempted) {
    auraAttempted=true;
    string path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","fx","t_lilylight.png");
    if(!File.Exists(path)){ModLog.Warn("Lily aura texture missing");return;}
    var shader=Shader.Find("Sprites/Default");
    if(shader==null){ModLog.Warn("Lily aura shader unavailable");return;}
    auraTexture=new Texture2D(2,2,TextureFormat.RGBA32,false);
    if(!LoadPngStatic(auraTexture,File.ReadAllBytes(path))) {
     Destroy(auraTexture);auraTexture=null;ModLog.Warn("Lily aura texture decode failed");return;
    }
    // User-requested 2.5x alpha compensation; retain original warm-white RGB.
    var pixels=auraTexture.GetPixels();
    for(int i=0;i<pixels.Length;i++)pixels[i].a=Mathf.Clamp01(pixels[i].a*2.5f);
    auraTexture.SetPixels(pixels);
    auraTexture.wrapMode=TextureWrapMode.Clamp;
    auraTexture.filterMode=FilterMode.Bilinear;
    auraTexture.Apply(false,true);
    auraMaterial=new Material(shader){mainTexture=auraTexture};
    auraObject=new GameObject("LilyAmbientLight");
    auraObject.layer=gameObject.layer;
    auraObject.transform.SetParent(transform,false);
    auraMesh=new Mesh();
    auraMesh.vertices=new[]{new Vector3(-.5f,-.5f,0),new Vector3(.5f,-.5f,0),new Vector3(.5f,.5f,0),new Vector3(-.5f,.5f,0)};
    auraMesh.uv=new[]{new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
    auraMesh.colors=new[]{Color.white,Color.white,Color.white,Color.white};
    auraMesh.triangles=new[]{0,1,2,0,2,3};auraMesh.RecalculateBounds();
    auraObject.AddComponent<MeshFilter>().sharedMesh=auraMesh;
    auraRenderer=auraObject.AddComponent<MeshRenderer>();auraRenderer.sharedMaterial=auraMaterial;
    ModLog.Info("Lily FakeLight: original T_LilyLight RGBA; translucent adaptation active");
   }
   if(auraRenderer==null)return;
   auraRenderer.enabled=_renderer!=null && _renderer.enabled && !CS("dead") && !CS("hazardDeath");
   // EL 三个伴随灵光：由原版 SpiritCompanionComponent / ZenithCompanionCharacter
   // 的装备、切组、施放与追随逻辑驱动。
   if(companionFx==null && LilyPlugin.AmbientFx)companionFx=LilyCompanionFx.Create(auraRenderer);
   if(companionFx!=null){
    Bounds body=_renderer!=null?_renderer.bounds:new Bounds(transform.position,new Vector3(1f,1.5f,0f));
    companionFx.Tick(body,auraRenderer,LilyPlugin.AmbientFx && auraRenderer.enabled);
   }
   if(!auraRenderer.enabled)return;
   auraRenderer.sortingLayerID=_renderer.sortingLayerID;
   auraRenderer.sortingOrder=_renderer.sortingOrder;
   // Source Plane is 100cm, FakeLight scale=5; use movement-world conversion.
   // DT_SpineData_p0000 row 1 binds MI_LilyLight1 (initial warm-white Lily).
   // Confirmed source speeds: alpha=.5, scale=.3. Cycles/second interpretation
   // remains an adaptation: cooked material expression wiring is unavailable.
   float pulse=(Mathf.Sin(Time.time*Mathf.PI*2f*.5f)+1f)*.5f;
   float scalePulse=(Mathf.Sin(Time.time*Mathf.PI*2f*.3f)+1f)*.5f;
   float diameter=500f*.02f*Mathf.Lerp(.95f,1f,scalePulse);
   auraObject.transform.localScale=new Vector3(diameter,diameter,1);
   // Follow visual ledge correction, rather than the temporarily separated collision path.
   Vector3 center=_renderer.bounds.center;
   auraObject.transform.position=new Vector3(center.x,center.y,transform.position.z+.01f);
   auraMaterial.color=new Color(.98568f,1f,.827573f,Mathf.Lerp(.6f,1f,pulse));
  }
  void ReleaseLilyAura() {
   ReleaseRestLight();
   if(companionFx!=null){Destroy(companionFx.gameObject);companionFx=null;}
   if(auraObject!=null)Destroy(auraObject);
   if(auraMesh!=null)Destroy(auraMesh);
   if(auraMaterial!=null)Destroy(auraMaterial);
   if(auraTexture!=null)Destroy(auraTexture);
   auraObject=null;auraRenderer=null;auraMesh=null;auraMaterial=null;auraTexture=null;auraAttempted=false;
  }
 }
}
