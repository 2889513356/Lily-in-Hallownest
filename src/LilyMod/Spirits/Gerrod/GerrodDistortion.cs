using System;using System.Collections.Generic;using UnityEngine;using UnityEngine.Rendering;
namespace LilyMod {
 // Independent Gerrod distortion transport. Source signed accumulation and
 // resolve are retained; HK scene depth/foreground and lens adaptation are not
 // equivalent to the source perspective scene and remain explicitly scoped.
 internal sealed class GerrodDistortion:MonoBehaviour {
  static GerrodDistortion instance;
  readonly List<MeshRenderer> sources=new List<MeshRenderer>();
  Camera camera;CommandBuffer commands;Material resolve;int scene,offsets;
  internal static int ActiveSources=>instance==null?0:instance.sources.Count;
  internal static int RenderedFrames {get;private set;}
  internal static bool DiagnosticBypass=false;
  internal static void Register(MeshRenderer renderer){
   if(renderer==null)return;
   if(instance==null){var cam=Camera.main;if(cam==null)return;instance=cam.gameObject.AddComponent<GerrodDistortion>();instance.Initialize(cam);}
   if(!instance.sources.Contains(renderer))instance.sources.Add(renderer);
   // This material writes encoded vectors, never normal scene color.
   renderer.forceRenderingOff=true;
  }
  internal static void Unregister(MeshRenderer renderer){if(instance!=null)instance.sources.Remove(renderer);}
  void Initialize(Camera target){
   camera=target;resolve=new Material(GerrodMaterial.LoadShader("Assets/ELGerrodDistortionResolve.shader"));
   scene=Shader.PropertyToID("_GerrodRefractionScene");offsets=Shader.PropertyToID("_GerrodDistortion");
   commands=new CommandBuffer{name="Gerrod source distortion accumulation/resolve"};
   Camera.onPreCull+=Prepare;
  }
  void Prepare(Camera target){
   if(target!=Camera.main)return;
   if(camera!=null)camera.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,commands);
   camera=target;
   // Last among this event's buffers: includes the already composed color FX.
   camera.AddCommandBuffer(CameraEvent.BeforeImageEffects,commands);commands.Clear();
   sources.RemoveAll(x=>x==null);if(DiagnosticBypass||sources.Count==0)return;
   var draws=new List<MeshRenderer>();
   foreach(var r in sources){r.forceRenderingOff=true;var f=r.GetComponent<MeshFilter>();if(r.enabled&&r.gameObject.activeInHierarchy&&f!=null&&f.sharedMesh!=null&&f.sharedMesh.vertexCount>0&&(camera.cullingMask&(1<<r.gameObject.layer))!=0)draws.Add(r);}
   if(draws.Count==0)return;
   int w=camera.pixelWidth,h=camera.pixelHeight;
   commands.GetTemporaryRT(scene,w,h,0,FilterMode.Bilinear,RenderTextureFormat.Default);
   commands.GetTemporaryRT(offsets,w,h,0,FilterMode.Bilinear,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
   commands.Blit(BuiltinRenderTextureType.CameraTarget,scene);
   commands.SetRenderTarget(offsets);commands.ClearRenderTarget(false,true,Color.clear);
   commands.SetViewProjectionMatrices(camera.worldToCameraMatrix,GL.GetGPUProjectionMatrix(camera.projectionMatrix,true));
   commands.SetGlobalVector("_GerrodViewSize",new Vector4(w,h,1f/w,1f/h));
   foreach(var r in draws)commands.DrawMesh(r.GetComponent<MeshFilter>().sharedMesh,r.localToWorldMatrix,r.sharedMaterial,0,0);
   commands.SetGlobalTexture("_GerrodDistortion",offsets);
   commands.Blit(scene,BuiltinRenderTextureType.CameraTarget,resolve,0);
   commands.SetViewProjectionMatrices(camera.worldToCameraMatrix,camera.projectionMatrix);
   commands.ReleaseTemporaryRT(offsets);commands.ReleaseTemporaryRT(scene);RenderedFrames++;
  }
  internal static void Shutdown(){if(instance!=null)Destroy(instance);instance=null;}
  void OnDestroy(){Camera.onPreCull-=Prepare;if(commands!=null){if(camera!=null)camera.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,commands);commands.Release();commands=null;}if(resolve!=null)Destroy(resolve);sources.Clear();if(instance==this)instance=null;}
 }
}
