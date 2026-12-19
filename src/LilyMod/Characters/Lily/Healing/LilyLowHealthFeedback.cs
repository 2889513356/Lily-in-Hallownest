using System;using System.Collections.Generic;using System.IO;using UnityEngine;
namespace LilyMod {
 // WBP_LowHPFeedback owns presentation only. HP/charm/death rules stay native.
 internal sealed class LilyLowHealthFeedback:MonoBehaviour {
  AssetBundle bundle;Material material;Texture2D noise;
  readonly Dictionary<Renderer,bool> native=new Dictionary<Renderer,bool>();
  float alpha,clock,scanAt;int scene=-1;bool ready,failed;
  LilyLowHealthCamera cameraLayer;
  internal float Alpha=>alpha;
  internal float Clock=>clock;
  internal bool Ready=>ready;
  internal static float TargetAlpha(int health,int maximum,int blue)=>maximum<=0?0:Mathf.Clamp01(1-2f*(Mathf.Max(0,health)+Mathf.Max(0,blue))/maximum);
  static byte[] Read(string name){using(var s=typeof(LilyPlugin).Assembly.GetManifestResourceStream(name)){if(s==null)throw new InvalidDataException(name);using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}}}
  void Awake(){
   try{
    bundle=AssetBundle.LoadFromMemory(Read("LilyMod.ellowhealth"));
    var shader=bundle?.LoadAsset<Shader>("assets/ellowhealth.shader");if(shader==null||!shader.isSupported)throw new InvalidDataException("EL low health shader unavailable");
    var bytes=Read("LilyMod.LowHpNoise");if(bytes.Length!=512*512)throw new InvalidDataException("EL noise length");
    var pixels=new Color32[bytes.Length];for(int i=0;i<bytes.Length;i++)pixels[i]=new Color32(bytes[i],bytes[i],bytes[i],255);
    noise=new Texture2D(512,512,TextureFormat.RGBA32,false,true){name="EL_T_Noise11",wrapMode=TextureWrapMode.Repeat,filterMode=FilterMode.Bilinear};noise.SetPixels32(pixels);noise.Apply(false,true);
    material=new Material(shader){name="EL_M_LowHP_Inst",mainTexture=noise};ready=true;
   }catch(Exception e){failed=true;ModLog.Error("EL low health feedback unavailable: "+e);Release();}
  }
  bool Active=>ready&&!failed&&LilyVitals.Active&&GameManager.UnsafeInstance!=null&&GameManager.UnsafeInstance.IsGameplayScene();
  bool Visible=>Active&&!LilyActor.Instance.SpiritSummonDead&&!LilyActor.Instance.SpiritSummonSuspended&&!(SpiritMenu.Instance!=null&&SpiritMenu.Instance.Open)&&!LilyRestMenu.InSessionStatic&&GameCameras.instance!=null&&GameCameras.instance.hudCamera!=null&&GameCameras.instance.hudCamera.gameObject.activeInHierarchy;
  void Update(){
   if(!Active){Reset();return;}
   int next=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;if(scene!=next){Reset();scene=next;scanAt=0;}
   var camera=Camera.main;
   if(camera!=null&&(cameraLayer==null||cameraLayer.gameObject!=camera.gameObject)){
    if(cameraLayer!=null)Destroy(cameraLayer);cameraLayer=camera.gameObject.AddComponent<LilyLowHealthCamera>();cameraLayer.Owner=this;
   }
   var pd=PlayerData.instance;var lily=LilyActor.Instance;
   if(lily.SpiritSummonDead||lily.SpiritSummonSuspended||pd.atBench){alpha=0;clock=0;}
   else if(!GameManager.UnsafeInstance.isPaused){
    float target=TargetAlpha(pd.health,pd.CurrentMaxHealth,pd.healthBlue);
    // Source Blueprint: Lerp(CurrAlpha, clamp(1 - 2*HP/maxHP), WorldDelta*5).
    alpha=Mathf.Clamp01(Mathf.LerpUnclamped(alpha,target,Time.deltaTime*5));clock+=Time.deltaTime;
    if(target==0&&alpha<.0001f)alpha=0;
   }
   if(Time.unscaledTime>=scanAt){scanAt=Time.unscaledTime+.5f;Scan();}
  }
  void Scan(){
   var gc=GameCameras.instance;if(gc!=null&&gc.hudCamera!=null)HideNamed(gc.hudCamera.transform);
   var hero=HeroController.SilentInstance;if(hero!=null)HideNamed(hero.transform);
  }
  void HideNamed(Transform root){foreach(var t in root.GetComponentsInChildren<Transform>(true))
   if(t.name=="Low Health Vignette"||t.name=="Low Health Particles"||t.name=="Low Health Light"||t.name=="Low Health Leak")
    foreach(var r in t.GetComponentsInChildren<Renderer>(true)){if(!native.ContainsKey(r))native.Add(r,r.forceRenderingOff);r.forceRenderingOff=true;}
  }
  void LateUpdate(){if(!Active){Reset();return;}foreach(var p in native)if(p.Key!=null)p.Key.forceRenderingOff=true;}
  internal void DrawWorldOverlay(){
   if(!isActiveAndEnabled||!Visible||alpha<=0)return;
   // Composite after the world camera, before the separate native HUD camera
   // and IMGUI. Graphics.DrawTexture in OnGUI bypassed GUI.depth ordering.
   material.SetFloat("_Alpha",alpha);material.SetFloat("_Clock",clock);
   GL.PushMatrix();try{GL.LoadOrtho();if(!material.SetPass(0))return;GL.Begin(GL.QUADS);
    GL.TexCoord2(0,1);GL.Vertex3(0,0,0);GL.TexCoord2(1,1);GL.Vertex3(1,0,0);
    GL.TexCoord2(1,0);GL.Vertex3(1,1,0);GL.TexCoord2(0,0);GL.Vertex3(0,1,0);GL.End();
   }finally{GL.PopMatrix();}
  }
  void Reset(){alpha=clock=0;scene=-1;foreach(var p in native)if(p.Key!=null)p.Key.forceRenderingOff=p.Value;native.Clear();}
  void OnDisable(){Reset();if(cameraLayer!=null)Destroy(cameraLayer);cameraLayer=null;}
  void Release(){Reset();ready=false;if(material!=null)Destroy(material);if(noise!=null)Destroy(noise);if(bundle!=null)bundle.Unload(false);material=null;noise=null;bundle=null;}
  void OnDestroy(){if(cameraLayer!=null)Destroy(cameraLayer);cameraLayer=null;Release();}
 }
 internal sealed class LilyLowHealthCamera:MonoBehaviour {
  internal LilyLowHealthFeedback Owner;
  void OnPostRender(){if(Owner!=null)Owner.DrawWorldOverlay();}
 }
}
