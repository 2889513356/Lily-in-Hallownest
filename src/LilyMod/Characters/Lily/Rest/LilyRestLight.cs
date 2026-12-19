using System;
using System.IO;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod {
 public partial class LilyActor {
  LilyRestLight restLight;bool restLightAttempted;
  void UpdateRestLight(){
   bool requested=AtRest&&PlayerData.instance!=null&&PlayerData.instance.atBench&&!restExitRequested;
   bool valid=isActiveAndEnabled&&_renderer!=null&&_renderer.enabled&&!_renderer.forceRenderingOff&&!SpiritSummonSuspended&&!SpiritSummonDead&&GameManager.instance!=null&&GameManager.instance.IsGameplayScene();
   if(restLight!=null&&(!valid||restLight.SceneHandle!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle))ReleaseRestLight();
   if(requested&&valid&&restLight==null&&!restLightAttempted){
    restLightAttempted=true;try{restLight=new LilyRestLight(_renderer);}catch(Exception e){ModLog.Error("Rest light unavailable: "+e);}
   }
   restLight?.Tick(requested,valid,Time.deltaTime);
  }
  void ReleaseRestLight(){restLight?.Dispose();restLight=null;restLightAttempted=false;}
 }

 // Rest-only halo around the seat. The body is masked out, never brightened.
 // Source T_Hahen_G / T_BallSoft_G textures; no healing, input or save hooks.
 internal sealed class LilyRestLight:IDisposable {
  const int Resolution=256,MaxMotes=64;
  readonly MeshRenderer body;readonly MeshFilter source;
  AssetBundle bundle;Shader shader,maskShader,motesShader;Material capture,display,moteMaterial,haloMaterial;
  RenderTexture mask;CommandBuffer commands;
  GameObject glowObject,moteObject,haloObject;Mesh quad,moteMesh,haloMesh;MeshRenderer glowRenderer,moteRenderer,haloRenderer;
  Texture2D moteTexture,haloTexture;
  readonly List<Material> bodyMaterials=new List<Material>(2);
  readonly List<Vector3> vertices=new List<Vector3>(MaxMotes*4),haloVertices=new List<Vector3>(MaxMotes*4);
  readonly List<Vector2> uv=new List<Vector2>(MaxMotes*4);
  readonly List<Color> colors=new List<Color>(MaxMotes*4),haloColors=new List<Color>(MaxMotes*4);
  readonly List<int> triangles=new List<int>(MaxMotes*6);
  readonly List<Mote> motes=new List<Mote>(MaxMotes);readonly System.Random random=new System.Random(8107);
  Vector4 lastRect;Vector3 seatGround;float unit=1,amount,age,spawnRemainder;bool disposed,wasRequested;
  sealed class Mote {internal Vector3 origin;internal Vector2 velocity;internal float age,life,size,phase,rotation,spin;}
  internal float Amount=>amount;internal float Age=>age;internal int ParticleCount=>motes.Count;
  internal readonly int SceneHandle=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
  internal bool Visible=>glowRenderer!=null&&glowRenderer.enabled;
  internal LilyRestLight(MeshRenderer owner){body=owner;source=owner.GetComponent<MeshFilter>();try{
   using(var stream=typeof(LilyRestLight).Assembly.GetManifestResourceStream("LilyMod.ellilyrest")){if(stream==null)throw new IOException("Rest light shader resource missing");using(var memory=new MemoryStream()){stream.CopyTo(memory);bundle=AssetBundle.LoadFromMemory(memory.ToArray());}}
   if(!bundle)throw new IOException("Rest light bundle unavailable");shader=bundle.LoadAsset<Shader>("Assets/LilyRestLight.shader");maskShader=bundle.LoadAsset<Shader>("Assets/LilyRestMask.shader");motesShader=bundle.LoadAsset<Shader>("Assets/LilyRestMotes.shader");if(!shader||!shader.isSupported||!maskShader||!maskShader.isSupported||!motesShader||!motesShader.isSupported)throw new IOException("Rest light shader unsupported");
   capture=MaterialFor(0);display=MaterialFor(2);moteMaterial=MaterialFor(3);haloMaterial=MaterialFor(3);
   mask=Buffer("mask");display.SetTexture("_Mask",mask);display.SetColor("_Color",new Color(1f,.94f,.78f,1));
   commands=new CommandBuffer{name="Lily seat halo body exclusion"};
   glowObject=new GameObject("LilyRestSeatHalo");quad=NewMesh("Lily seat halo");quad.vertices=new Vector3[4];quad.uv=new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up};quad.triangles=new[]{0,1,2,0,2,3};glowObject.AddComponent<MeshFilter>().sharedMesh=quad;glowRenderer=RendererFor(glowObject,display);
   moteObject=new GameObject("LilyRestMotes");moteMesh=NewMesh("Lily rest motes");moteObject.AddComponent<MeshFilter>().sharedMesh=moteMesh;moteRenderer=RendererFor(moteObject,moteMaterial);
   haloObject=new GameObject("LilyRestMoteHalos");haloMesh=NewMesh("Lily rest mote halos");haloObject.AddComponent<MeshFilter>().sharedMesh=haloMesh;haloRenderer=RendererFor(haloObject,haloMaterial);
   moteTexture=Texture("companion_native_hahen_g.png");haloTexture=Texture("companion_native_ballsoft_g.png");moteMaterial.mainTexture=moteTexture;haloMaterial.mainTexture=haloTexture;
   moteMaterial.SetTexture("_Mask",mask);haloMaterial.SetTexture("_Mask",mask);
   ModLog.Info("Lily seat halo ready: bench anchor, body excluded, restrained peripheral motes");
  }catch{Dispose();throw;}}
  Material MaterialFor(int pass)=>new Material(pass<2?maskShader:pass==2?shader:motesShader){name="Lily rest light pass "+pass};
  static Mesh NewMesh(string name){var m=new Mesh{name=name};m.MarkDynamic();return m;}
  MeshRenderer RendererFor(GameObject go,Material material){go.layer=body.gameObject.layer;var r=go.AddComponent<MeshRenderer>();r.sharedMaterial=material;r.enabled=false;r.shadowCastingMode=ShadowCastingMode.Off;r.receiveShadows=false;r.lightProbeUsage=LightProbeUsage.Off;r.reflectionProbeUsage=ReflectionProbeUsage.Off;return r;}
  static RenderTexture Buffer(string name){var rt=new RenderTexture(Resolution,Resolution,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.Linear){name="Lily rest "+name,filterMode=FilterMode.Bilinear,wrapMode=TextureWrapMode.Clamp,useMipMap=false};if(!rt.Create()){UnityEngine.Object.Destroy(rt);throw new IOException("Rest render target unavailable");}return rt;}
  static Texture2D Texture(string name){string path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","fx",name);var t=new Texture2D(2,2,TextureFormat.RGBA32,false,true);try{if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(path)))throw new IOException(path);t.filterMode=FilterMode.Bilinear;t.wrapMode=TextureWrapMode.Clamp;return t;}catch{UnityEngine.Object.Destroy(t);throw;}}
  float Random(float min,float max)=>Mathf.Lerp(min,max,(float)random.NextDouble());
  internal void Tick(bool requested,bool valid,float delta){
   if(disposed)return;if(!valid||!body||!source||!source.sharedMesh){Reset();return;}
   if(requested&&!wasRequested)AnchorSeat();wasRequested=requested;
   float dt=Mathf.Clamp(delta,0,.25f);age+=dt;amount=Mathf.MoveTowards(amount,requested?1:0,dt/(requested?.65f:.35f));
   if(!requested)spawnRemainder=0;else{spawnRemainder+=dt*6;while(spawnRemainder>=1){spawnRemainder-=1;if(motes.Count<MaxMotes)Spawn();}}
   for(int i=motes.Count-1;i>=0;i--){motes[i].age+=dt;if(motes[i].age>=motes[i].life)motes.RemoveAt(i);}
   if(amount<=0){Reset();return;}
   RefreshGlow();RefreshMotes();
  }
  void AnchorSeat(){
   var hero=HeroController.SilentInstance;var p=hero!=null?hero.transform.position:body.bounds.center;seatGround=new Vector3(p.x,body.bounds.min.y,p.z);
   var hits=Physics2D.RaycastAll(new Vector2(p.x,p.y+1),Vector2.down,9,1<<8);float nearest=float.PositiveInfinity;
   foreach(var hit in hits)if(hit.collider!=null&&!hit.collider.isTrigger&&hit.normal.y>=.5f&&hit.distance<nearest){nearest=hit.distance;seatGround.y=hit.point.y;}
   unit=LilyActor.Instance!=null?Mathf.Max(.1f,LilyActor.Instance.SpiritSkeletonUnit/.0042f):1;age=0;motes.Clear();spawnRemainder=0;
  }
  void Spawn(){float side=random.Next(2)==0?-1:1;motes.Add(new Mote{origin=seatGround+new Vector3(side*Random(1.05f,2.05f)*unit,Random(.15f,1.6f)*unit,0),velocity=new Vector2(side*Random(.015f,.055f),Random(.10f,.23f))*unit,life=Random(1.3f,2.4f),size=Random(.035f,.075f)*unit,phase=Random(0,6.283185f),rotation=Random(0,6.283185f),spin=Random(-.6f,.6f)});}
  void Sort(MeshRenderer r){r.gameObject.layer=body.gameObject.layer;r.sortingLayerID=body.sortingLayerID;r.sortingOrder=body.sortingOrder;}
  void RefreshGlow(){
   var mesh=source.sharedMesh;float w=5.4f*unit,h=3.7f*unit;
   var rect=new Vector4(seatGround.x-w*.5f,seatGround.y-.3f*unit,1/w,1/h);if(lastRect!=rect){quad.vertices=new[]{new Vector3(rect.x,rect.y,0),new Vector3(rect.x+w,rect.y,0),new Vector3(rect.x+w,rect.y+h,0),new Vector3(rect.x,rect.y+h,0)};quad.RecalculateBounds();lastRect=rect;}
   commands.Clear();commands.SetRenderTarget(mask);commands.ClearRenderTarget(false,true,Color.clear);body.GetSharedMaterials(bodyMaterials);
   for(int i=0;i<Math.Min(mesh.subMeshCount,bodyMaterials.Count);i++){var material=bodyMaterials[i];if(!material||!material.mainTexture)continue;var block=new MaterialPropertyBlock();block.SetTexture("_MainTex",material.mainTexture);block.SetVector("_Rect",rect);commands.DrawMesh(mesh,body.transform.localToWorldMatrix,capture,i,0,block);}
   Graphics.ExecuteCommandBuffer(commands);
   display.SetFloat("_Weight",Mathf.SmoothStep(0,1,amount)*(.93f+.07f*Mathf.Sin(age*1.8f)));display.SetFloat("_Age",age);moteMaterial.SetVector("_Rect",rect);haloMaterial.SetVector("_Rect",rect);
   glowObject.transform.position=new Vector3(0,0,body.transform.position.z+.003f);Sort(glowRenderer);glowRenderer.enabled=true;
  }
  void RefreshMotes(){
   vertices.Clear();haloVertices.Clear();uv.Clear();colors.Clear();haloColors.Clear();triangles.Clear();
   foreach(var p in motes){float t=p.age/p.life;float alpha=Mathf.SmoothStep(0,1,Mathf.Min(t/.15f,(1-t)/.35f))*amount*(.26f+.05f*Mathf.Sin(p.phase+p.age*3));float x=p.origin.x+p.velocity.x*p.age+Mathf.Sin(p.phase+p.age*1.8f)*.045f*unit,y=p.origin.y+p.velocity.y*p.age;float angle=p.rotation+p.spin*p.age;var a=new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*p.size*.5f;var b=new Vector2(-a.y,a.x);int start=vertices.Count;
    foreach(var d in new[]{-a-b,a-b,a+b,-a+b}){vertices.Add(new Vector3(x+d.x,y+d.y,body.transform.position.z+.0025f));haloVertices.Add(new Vector3(x+d.x*3,y+d.y*3,body.transform.position.z+.0027f));colors.Add(new Color(1,.94f,.78f,alpha));haloColors.Add(new Color(1,.90f,.67f,alpha*.16f));}
    uv.AddRange(new[]{Vector2.zero,Vector2.right,Vector2.one,Vector2.up});triangles.AddRange(new[]{start,start+1,start+2,start,start+2,start+3});
   }
   Fill(moteMesh,vertices,colors);Fill(haloMesh,haloVertices,haloColors);Sort(moteRenderer);Sort(haloRenderer);moteRenderer.enabled=haloRenderer.enabled=motes.Count>0;
  }
  void Fill(Mesh mesh,List<Vector3> points,List<Color> tint){mesh.Clear();mesh.SetVertices(points);mesh.SetUVs(0,uv);mesh.SetColors(tint);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();}
  void Reset(){amount=spawnRemainder=0;wasRequested=false;motes.Clear();if(glowRenderer)glowRenderer.enabled=false;if(moteRenderer)moteRenderer.enabled=false;if(haloRenderer)haloRenderer.enabled=false;}
  public void Dispose(){if(disposed)return;disposed=true;Reset();if(commands!=null){commands.Release();commands=null;}if(mask){mask.Release();UnityEngine.Object.Destroy(mask);}foreach(var o in new UnityEngine.Object[]{glowObject,moteObject,haloObject,quad,moteMesh,haloMesh,capture,display,moteMaterial,haloMaterial,moteTexture,haloTexture})if(o)UnityEngine.Object.Destroy(o);if(bundle)bundle.Unload(true);bundle=null;}
 }
}
