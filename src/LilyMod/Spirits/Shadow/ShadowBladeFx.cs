using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
namespace LilyMod {
 internal sealed class ShadowBladeFx:MonoBehaviour {
  sealed class Pass { public Mesh Mesh; public MeshRenderer Renderer; public ShadowBladeData.Layer Data; public float Life; public Texture2D Texture; public Material Material; public Color[] Pixels; public MaterialPropertyBlock Props; }
  sealed class Samples { public float[] Shape,Noise; public int[] Active; public int Width,Height; }
  static readonly List<Samples> samples=new List<Samples>();
  static readonly List<Texture2D> masks=new List<Texture2D>(), noises=new List<Texture2D>();
  static readonly List<Material[]> cached=new List<Material[]>();
  static AssetBundle nativeBundle;
  static Shader native;
  static readonly int NoiseId=Shader.PropertyToID("_NoiseTex"), ColorId=Shader.PropertyToID("_ParticleColor"), ParamsId=Shader.PropertyToID("_BladeParams"), LayerId=Shader.PropertyToID("_LayerIndex");
  static Shader LoadNative() {
   try {
    using(var resource=typeof(ShadowBladeFx).Assembly.GetManifestResourceStream("LilyMod.Assets.elexecutionerblade"))
    using(var bytes=new MemoryStream()) {
     if(resource==null)throw new InvalidDataException("Embedded executioner shader missing");
     resource.CopyTo(bytes);nativeBundle=AssetBundle.LoadFromMemory(bytes.ToArray());
    }
    if(nativeBundle==null)throw new InvalidDataException("Cannot open executioner shader bundle");
    foreach(var s in nativeBundle.LoadAllAssets<Shader>())if(s.name=="EL/ExecutionerBladeDissolve" && s.isSupported)return s;
    throw new InvalidDataException("Executioner shader unavailable on this renderer");
   }catch(Exception ex){if(nativeBundle)nativeBundle.Unload(true);nativeBundle=null;ModLog.Warn("Executioner blade using sprite fallback: "+ex.Message);return null;}
  }
  static readonly Vector2[] Uvs={new Vector2(0,0),new Vector2(1,0),new Vector2(1,1),new Vector2(0,1)};
  static readonly int[] Triangles={0,1,2,0,2,3};
  readonly List<Pass> passes=new List<Pass>();float born;
  static float At(FxCurve c,float t,float fallback=0,int axis=0)=>c==null?fallback:c.At(t,.5f,axis);
  internal static void Warm() {
   if(cached.Count==ShadowBladeData.Layers.Length)return;
   string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","shadow");
   ReleaseResources();
   native=LoadNative();var shader=native?native:Shader.Find("Sprites/Default");
   if(shader==null)throw new Exception("Missing shadow blade sprite shader");
   try { foreach(var layer in ShadowBladeData.Layers) {
    var frames=new Material[1];cached.Add(frames);
    var mask=new Texture2D(2,2);var noise=new Texture2D(2,2);
    try {
    if(!LilyActor.LoadPngStatic(mask,File.ReadAllBytes(Path.Combine(dir,layer.Material=="MI_Axe01"?"t_axe01.png":"t_axe02.png"))))throw new Exception("Axe mask decode");
    if(!LilyActor.LoadPngStatic(noise,File.ReadAllBytes(Path.Combine(dir,layer.Material=="MI_Axe01"?"t_noise100_dis.png":"t_dissolve01.png"))))throw new Exception("Axe dissolve mask decode: "+layer.Name);
    mask.wrapMode=TextureWrapMode.Clamp;noise.wrapMode=TextureWrapMode.Repeat;
    mask.filterMode=noise.filterMode=FilterMode.Bilinear;
    if(native){
     // Each concurrent cast supplies its own continuous HDR, opacity, dissolve and world-time pan via MPB.
     frames[0]=new Material(shader){name="Executioner / "+layer.Name,mainTexture=mask};
     frames[0].SetTexture(NoiseId,noise);frames[0].SetFloat(LayerId,cached.Count-1);
    }else{
    // Read native textures once; never cross the Unity API per pixel per frame.
    var s=new Samples{Width=noise.width,Height=noise.height,Shape=new float[mask.width*mask.height],Noise=new float[noise.width*noise.height]};
    var active=new List<int>();
    for(int y=0;y<mask.height;y++)for(int x=0;x<mask.width;x++) {
     int index=y*mask.width+x;
     s.Shape[index]=mask.GetPixelBilinear((x+.5f)/mask.width,(y+.5f)/mask.height).a;
     // Preserve RGB even at zero alpha: bilinear filtering interpolates both.
     active.Add(index);
    }
    var raw=noise.GetPixels();for(int j=0;j<raw.Length;j++)s.Noise[j]=raw[j].a;
    s.Active=active.ToArray();samples.Add(s);
    frames[0]=new Material(shader);
    }
    masks.Add(mask);noises.Add(noise);
    } catch { Destroy(mask);Destroy(noise);throw; }
   } } catch { ReleaseResources();throw; }
  }
  internal static void ReleaseResources() {
   foreach(var frames in cached)foreach(var material in frames)if(material!=null) {
    Destroy(material);
   }
   cached.Clear();
   foreach(var texture in masks)Destroy(texture);
   foreach(var texture in noises)Destroy(texture);
   masks.Clear();noises.Clear();samples.Clear();native=null;if(nativeBundle)nativeBundle.Unload(true);nativeBundle=null;
  }
  internal static void Spawn(Vector3 location,float face,float units,ShadowData.Effect cue,MeshRenderer sorting,float initialAge=0) {
   Warm();var go=new GameObject("EL-ShadowBlade");go.layer=sorting.gameObject.layer;
   go.transform.position=location;go.transform.localScale=new Vector3(face*cue.ScaleX*units,cue.ScaleZ*units,1);
   go.transform.rotation=Quaternion.Euler(0,0,face*cue.Pitch);
   var fx=go.AddComponent<ShadowBladeFx>();fx.born=Time.time-Mathf.Max(0,initialAge);
   // Sort the three transparent passes inside their own group, preserving the actor’s sorting band in the room.
   var group=go.AddComponent<UnityEngine.Rendering.SortingGroup>();group.sortingLayerID=sorting.sortingLayerID;group.sortingOrder=sorting.sortingOrder;
   foreach(var layer in ShadowBladeData.Layers) {
    int index=fx.passes.Count;
    var child=new GameObject("EL-"+layer.Name+"-"+layer.Material);child.layer=go.layer;child.transform.SetParent(go.transform,false);
    var mesh=new Mesh{name="Executioner / "+layer.Name};child.AddComponent<MeshFilter>().sharedMesh=mesh;
    var renderer=child.AddComponent<MeshRenderer>();renderer.sortingLayerID=sorting.sortingLayerID;renderer.sortingOrder=index;renderer.enabled=false;
    renderer.receiveShadows=false;renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
    var size=layer.Size.V(0,.5f);float x=size.x*ShadowBladeData.MeshWidth*.5f,h=size.z*ShadowBladeData.MeshHeight*.5f,c=size.z*ShadowBladeData.MeshOriginZ;
    mesh.vertices=new[]{new Vector3(-x,c-h,0),new Vector3(x,c-h,0),new Vector3(x,c+h,0),new Vector3(-x,c+h,0)};
    mesh.uv=Uvs;mesh.triangles=Triangles;mesh.RecalculateBounds();
    var pass=new Pass{Mesh=mesh,Renderer=renderer,Data=layer,Life=At(layer.Life,0)};
    if(native){renderer.sharedMaterial=cached[index][0];pass.Props=new MaterialPropertyBlock();}
    fx.passes.Add(pass);
   }
   Destroy(go,2f);
  }
  void LateUpdate() {
   bool alive=false;float age=Time.time-born;
   for(int i=0;i<passes.Count;i++) {
    var p=passes[i];float local=age-p.Data.Delay;bool visible=local>=0 && local<p.Life;p.Renderer.enabled=visible;
    if(local<p.Life)alive=true;if(!visible)continue;
    float t=local/p.Life;
    // The bottom-pivoted source plane rotates in local space; parent mirroring and pitch are applied only once.
    float turns=p.Data.RotationRate==null?0:p.Data.RotationRate.Integral(0,t,.5f,1)*p.Life;
    p.Renderer.transform.localRotation=Quaternion.Euler(0,0,360*(At(p.Data.Rotation,0,0,1)+turns));
    var rgb=p.Data.Color.V(t,.5f);float alpha=At(p.Data.Alpha,t,1);
    float panX=At(p.Data.PanX,t)*Time.time,panY=At(p.Data.PanY,t)*Time.time;
    float dissolve=At(p.Data.Dissolve,t),edge=Mathf.Max(.01f,At(p.Data.Edge,t,1));
    if(p.Props!=null){
     // SetVector preserves the source intensities (e.g. Main is initially 250,20,10); no 8-bit sprite tint.
     p.Props.SetVector(ColorId,new Vector4(rgb.x,rgb.y,rgb.z,alpha));p.Props.SetVector(ParamsId,new Vector4(dissolve,edge,panX,-panY));
     p.Renderer.SetPropertyBlock(p.Props);continue;
    }
    var color=new Color(rgb.x,rgb.y,rgb.z,alpha);p.Mesh.colors=new[]{color,color,color,color};
    if(p.Texture==null) {
     p.Texture=new Texture2D(masks[i].width,masks[i].height,TextureFormat.RGBA32,false);
     p.Texture.wrapMode=TextureWrapMode.Clamp;p.Texture.filterMode=FilterMode.Bilinear;
     p.Pixels=new Color[p.Texture.width*p.Texture.height];
     p.Material=new Material(cached[i][0]){mainTexture=p.Texture};p.Renderer.sharedMaterial=p.Material;
    }
    int w=p.Texture.width,h=p.Texture.height;
    var s=samples[i];
    foreach(int index in s.Active) {
     int x=index%w,y=index/w;
     float u=(x+.5f)/w,v=(y+.5f)/h;
     float noise=BladePresentation.RepeatBilinear(s.Noise,s.Width,s.Height,u+panX,v-panY);
     float coverage=BladePresentation.ShadowDissolve(noise,dissolve,edge);
     p.Pixels[index]=new Color(1-coverage,1-coverage,1-coverage,s.Shape[index]*coverage);
    }
    p.Texture.SetPixels(p.Pixels);p.Texture.Apply(false,false);
   }
   if(!alive)Destroy(gameObject);
  }
  void OnDestroy(){foreach(var p in passes){if(p.Mesh!=null)Destroy(p.Mesh);if(p.Material!=null)Destroy(p.Material);if(p.Texture!=null)Destroy(p.Texture);}}
 }
}
