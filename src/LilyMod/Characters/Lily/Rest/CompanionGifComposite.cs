using System;
using UnityEngine;
using UnityEngine.Rendering;
namespace LilyMod
{
 public sealed class CompanionGifComposite : MonoBehaviour
 {
  Camera target; Material composite; MeshRenderer[] layers; CommandBuffer commands;
  readonly int scene=Shader.PropertyToID("_ELCompanionSceneCopy"), work=Shader.PropertyToID("_ELCompanionWork");
  public void Initialize(Camera camera,Shader shader,MeshRenderer[] renderers)
  {
   if(camera==null || shader==null || !shader.isSupported || !SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf))throw new InvalidOperationException("Companion GIF composite unsupported");
   Release();target=camera;layers=renderers;composite=new Material(shader);commands=new CommandBuffer{name="EL Companion GIF linear composition"};
   foreach(var r in layers){r.sharedMaterial.SetFloat("_HostDisplay",0);r.forceRenderingOff=true;}
   target.AddCommandBuffer(CameraEvent.BeforeImageEffects,commands);Camera.onPreCull+=Prepare;
   Debug.Log("EL_COMPANION_GIF camera="+target.name+" colorspace="+QualitySettings.activeColorSpace+" HDR="+target.allowHDR+" target="+(target.targetTexture!=null?target.targetTexture.format.ToString():"backbuffer")+"; linear composition then display, no per-particle tonemap");
  }
  void Prepare(Camera camera)
  {
   if(camera!=target || commands==null)return;commands.Clear();
   bool any=false;foreach(var r in layers)if(r!=null&&r.enabled&&r.gameObject.activeInHierarchy)any=true;
   if(!any)return;
   commands.GetTemporaryRT(scene,-1,-1,0,FilterMode.Point,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
   commands.GetTemporaryRT(work,-1,-1,0,FilterMode.Point,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
   commands.Blit(BuiltinRenderTextureType.CameraTarget,scene);
   commands.Blit(scene,work,composite,0);commands.SetRenderTarget(work);
   commands.SetViewProjectionMatrices(camera.worldToCameraMatrix,GL.GetGPUProjectionMatrix(camera.projectionMatrix,false));
   foreach(var r in layers)if(r!=null&&r.enabled&&r.gameObject.activeInHierarchy)
   {
    var filter=r.GetComponent<MeshFilter>();if(filter!=null&&filter.sharedMesh!=null)commands.DrawMesh(filter.sharedMesh,r.transform.localToWorldMatrix,r.sharedMaterial,0,0);
   }
   commands.SetGlobalTexture("_ELCompanionScene",scene);
   commands.Blit(work,BuiltinRenderTextureType.CameraTarget,composite,1);
   commands.ReleaseTemporaryRT(work);commands.ReleaseTemporaryRT(scene);
  }
  void OnDisable(){Release();}
  void OnDestroy(){Release();}
  void Release()
  {
   Camera.onPreCull-=Prepare;
   if(commands!=null){if(target!=null)target.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,commands);commands.Release();commands=null;}
   if(layers!=null)foreach(var r in layers)if(r!=null)r.forceRenderingOff=false;
   if(composite!=null)Destroy(composite);composite=null;target=null;
  }
 }
}
