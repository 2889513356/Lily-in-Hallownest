using System;
using Newtonsoft.Json;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
namespace LilyMod {
 // Captured material/bloom/LUT on an isolated flight buffer. Not whole-scene UE parity.
 public sealed class WitchFlightComposite : MonoBehaviour {
  [Serializable] public class Vec {public float x,y,z,w;public Vector4 Value=>new Vector4(x,y,z,w);}
  [Serializable] public class Pass {public int width,height,textureWidth,textureHeight,kind;public string input,output,second;public Vec bounds,extent,secondBounds,pixelScale,sampleStep,sourceScale;public Vec[] offsets,weights;}
  [Serializable] public class Config {public Pass[] passes;}
  static WitchFlightComposite instance;static bool failed;
  internal static bool Active=>instance!=null&&instance.ready;
  internal static void Shutdown(){if(instance!=null){var old=instance;old.Release();DisposeObject(old);}failed=false;}
  static void DisposeObject(UnityEngine.Object value){if(value==null)return;if(Application.isPlaying)Destroy(value);else DestroyImmediate(value);}
  Camera target;CommandBuffer commands;Material composite;Texture3D lut;Config config;
  readonly List<MeshRenderer> renderers=new List<MeshRenderer>();
  readonly Dictionary<MeshRenderer,long> registrationOrder=new Dictionary<MeshRenderer,long>();long nextOrder;
  readonly Dictionary<Material,Material> clones=new Dictionary<Material,Material>();
  readonly List<Material> bloomMaterials=new List<Material>();
  MaterialPropertyBlock block;
  readonly int scene=Shader.PropertyToID("_WitchSceneCopyRT"),work=Shader.PropertyToID("_WitchHDRWorkRT"),padded=Shader.PropertyToID("_WitchPaddedRT");
  int[] bloomIds;int[] inputIds,secondIds;bool ready;
  internal static void Register(MeshRenderer renderer){
   if(renderer==null||failed)return;
   try {
    if(instance==null){var camera=Camera.main;if(camera==null)return;instance=camera.gameObject.AddComponent<WitchFlightComposite>();instance.Initialize(camera);}
    if(!instance.ready)return;
    if(instance.registrationOrder.ContainsKey(renderer))return;
    instance.GetMaterial(renderer.sharedMaterial);instance.registrationOrder.Add(renderer,instance.nextOrder++);instance.renderers.Add(renderer);renderer.forceRenderingOff=true;
   }catch(Exception e){failed=true;if(instance!=null){var old=instance;old.Release();DisposeObject(old);}ModLog.Warn("Witch flight HDR disabled safely: "+e.Message);}
  }
  internal static void Unregister(MeshRenderer renderer){if(instance!=null){instance.renderers.Remove(renderer);if(!ReferenceEquals(renderer,null))instance.registrationOrder.Remove(renderer);}if(renderer!=null)renderer.forceRenderingOff=false;}
  Material GetMaterial(Material source){
   if(clones.TryGetValue(source,out var mat))return mat;
   mat=new Material(source);mat.name=source.name+"-HDR";mat.SetFloat("_HostDisplay",0);mat.SetInt("_SrcAlphaBlend",0);mat.SetInt("_DstAlphaBlend",source.GetInt("_DstBlend"));clones.Add(source,mat);return mat;
  }
  // JsonUtility leaves fields empty for this dynamically loaded mod assembly.
  // Use the game's existing managed serializer; the captured JSON is unchanged.
  internal static Config ParseConfig(string json){
   var result=JsonConvert.DeserializeObject<Config>(json);
   if(result==null||result.passes==null||result.passes.Length!=18)
    throw new InvalidOperationException("bloom pass configuration: "+(result==null?"null config":result.passes==null?"null passes":"count="+result.passes.Length));
   return result;
  }
  void Initialize(Camera camera){
   if(!SystemInfo.SupportsRenderTextureFormat(RenderTextureFormat.ARGBHalf)||!SystemInfo.supports3DTextures)throw new InvalidOperationException("HDR/3D textures unsupported");
   target=camera;block=new MaterialPropertyBlock();var shader=WitchNativeMaterial.LoadAsset<Shader>("Assets/Effects/ELWitchComposite.shader");var bloomShader=WitchNativeMaterial.LoadAsset<Shader>("Assets/Effects/ELWitchBloom.shader");
   if(shader==null||!shader.isSupported||bloomShader==null||!bloomShader.isSupported)throw new InvalidOperationException("composite shader missing");
   var raw=WitchNativeMaterial.LoadAsset<TextAsset>("Assets/Effects/WitchCapturedLut.bytes").bytes;
   if(raw.Length!=32*32*32*4)throw new InvalidOperationException("LUT size");
   var colors=new Color[32768];for(int i=0;i<colors.Length;i++){uint v=BitConverter.ToUInt32(raw,i*4);colors[i]=new Color((v&1023)/1023f,((v>>10)&1023)/1023f,((v>>20)&1023)/1023f,1);}
   lut=new Texture3D(32,32,32,TextureFormat.RGBAFloat,false);lut.filterMode=FilterMode.Bilinear;lut.wrapMode=TextureWrapMode.Clamp;lut.SetPixels(colors);lut.Apply(false,true);
   composite=new Material(shader);composite.SetTexture("_CapturedLut",lut);composite.SetFloat("_UseBloom",1);
   config=ParseConfig(WitchNativeMaterial.LoadAsset<TextAsset>("Assets/Effects/WitchCapturedBloom.json").text);
   int n=config.passes.Length;bloomIds=new int[n];inputIds=new int[n];secondIds=new int[n];var resources=new Dictionary<string,int>();resources[config.passes[0].input]=padded;
   for(int k=0;k<n;k++){var p=config.passes[k];if(p.weights.Length>32||p.offsets.Length<p.weights.Length)throw new InvalidOperationException("bloom kernel size");
    bloomIds[k]=Shader.PropertyToID("_WitchBloomRT"+k);inputIds[k]=resources[p.input];secondIds[k]=string.IsNullOrEmpty(p.second)?-1:resources[p.second];resources[p.output]=bloomIds[k];
    var m=new Material(bloomShader);bloomMaterials.Add(m);m.SetInt("_Kind",p.kind);m.SetInt("_Count",p.weights.Length);m.SetVector("_Bounds",p.bounds.Value);m.SetVector("_SecondBounds",p.secondBounds.Value);m.SetVector("_Extent",p.extent.Value);m.SetVector("_PixelScale",p.pixelScale.Value);m.SetVector("_Step",p.sampleStep.Value);m.SetVector("_SourceScale",p.sourceScale.Value);m.SetVector("_Viewport",new Vector4(p.width,p.height,p.textureWidth,p.textureHeight));
    var offsets=new Vector4[32];var weights=new Vector4[32];for(int j=0;j<p.weights.Length;j++){offsets[j]=p.offsets[j].Value;weights[j]=p.weights[j].Value;}m.SetVectorArray("_Offsets",offsets);m.SetVectorArray("_Weights",weights);m.SetFloat("_HasSecond",secondIds[k]>=0?1:0);
   }
   commands=new CommandBuffer{name="Witch isolated HDR capture composite"};target.AddCommandBuffer(CameraEvent.BeforeImageEffects,commands);Camera.onPreCull+=Prepare;ready=true;
   ModLog.Info("Witch flight HDR active: captured LUT and 18 bloom passes; isolated foreground, no UE whole-scene/depth parity; performance pending");
  }
  void Prepare(Camera camera){
   if(camera!=target||!ready)return;
   try{PrepareFrame(camera);}catch(Exception e){failed=true;Release();ModLog.Warn("Witch flight HDR frame disabled safely: "+e.Message);}
  }
  void PrepareFrame(Camera camera){
   commands.Clear();renderers.RemoveAll(r=>{if(r!=null)return false;if(!ReferenceEquals(r,null))registrationOrder.Remove(r);return true;});
   bool any=false;foreach(var r in renderers)if(r.enabled&&r.gameObject.activeInHierarchy)any=true;if(!any)return;
   // Alpha compositing is order-dependent. Keep equal-depth entries in a fixed
   // registration order; List.Sort alone permutes ties on every camera render.
   renderers.Sort((a,b)=>{int depth=b.transform.position.z.CompareTo(a.transform.position.z);return depth!=0?depth:registrationOrder[a].CompareTo(registrationOrder[b]);});
   commands.GetTemporaryRT(scene,-1,-1,0,FilterMode.Bilinear,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
   commands.GetTemporaryRT(work,-1,-1,0,FilterMode.Bilinear,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);
   commands.Blit(BuiltinRenderTextureType.CameraTarget,scene);commands.SetRenderTarget(work);commands.ClearRenderTarget(false,true,new Color(0,0,0,1));
   // CB.DrawMesh + Blit preserves this work texture's Y orientation. The
   // render-texture flip here mirrored off-centre world positions vertically.
   commands.SetViewProjectionMatrices(camera.worldToCameraMatrix,GL.GetGPUProjectionMatrix(camera.projectionMatrix,false));
   foreach(var r in renderers){if(!r.enabled||!r.gameObject.activeInHierarchy)continue;var filter=r.GetComponent<MeshFilter>();if(filter==null||filter.sharedMesh==null)continue;block.Clear();r.GetPropertyBlock(block);commands.DrawMesh(filter.sharedMesh,r.transform.localToWorldMatrix,GetMaterial(r.sharedMaterial),0,0,block);}
   commands.GetTemporaryRT(padded,1920,1200,0,FilterMode.Bilinear,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);commands.Blit(work,padded,composite,1);
   for(int k=0;k<bloomIds.Length;k++){var p=config.passes[k];commands.GetTemporaryRT(bloomIds[k],p.textureWidth,p.textureHeight,0,FilterMode.Bilinear,RenderTextureFormat.ARGBHalf,RenderTextureReadWrite.Linear);if(secondIds[k]>=0)commands.SetGlobalTexture("_Second",secondIds[k]);commands.Blit(inputIds[k],bloomIds[k],bloomMaterials[k]);}
   commands.SetGlobalTexture("_WitchScene",scene);commands.SetGlobalTexture("_CapturedBloom",bloomIds[bloomIds.Length-1]);commands.Blit(work,BuiltinRenderTextureType.CameraTarget,composite,0);
   commands.SetViewProjectionMatrices(camera.worldToCameraMatrix,GL.GetGPUProjectionMatrix(camera.projectionMatrix,camera.targetTexture!=null));
   for(int k=bloomIds.Length-1;k>=0;k--)commands.ReleaseTemporaryRT(bloomIds[k]);commands.ReleaseTemporaryRT(padded);commands.ReleaseTemporaryRT(work);commands.ReleaseTemporaryRT(scene);
  }
  void Release(){ready=false;Camera.onPreCull-=Prepare;if(commands!=null){if(target!=null)target.RemoveCommandBuffer(CameraEvent.BeforeImageEffects,commands);commands.Release();commands=null;}foreach(var r in renderers)if(r!=null)r.forceRenderingOff=false;renderers.Clear();registrationOrder.Clear();nextOrder=0;foreach(var m in clones.Values)DisposeObject(m);clones.Clear();foreach(var m in bloomMaterials)DisposeObject(m);bloomMaterials.Clear();DisposeObject(composite);DisposeObject(lut);composite=null;lut=null;if(instance==this)instance=null;}
  void OnDisable(){Release();}void OnDestroy(){Release();}
 }
}
