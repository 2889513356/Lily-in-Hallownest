using System;
using UnityEngine;
using UnityEngine.UI;

namespace LilyMod {
 // Source EVT_Rest: wait .7, fade out .5, companion rest/wait .65,
 // restore/save, then fade in .5. Host save/respawn ownership is unchanged.
 internal sealed class RestBenchTransition:IDisposable {
  internal const float SitDelay=.7f,FadeOut=.5f,BlackHold=.65f,FadeIn=.5f;
  GameObject root,cameraObject;Camera camera;RawImage cover;
  float age,revealAt=-1;bool active;
  internal int Starts {get;private set;}
  internal float Age=>age;
  internal float Alpha {get;private set;}
  internal bool Playing=>active;
  internal bool Revealing=>active&&revealAt>=0;
  internal bool Opaque=>active&&revealAt<0&&age>=SitDelay+FadeOut;
  internal bool ReadyToReveal=>Opaque&&age>=SitDelay+FadeOut+BlackHold;
  internal RestBenchTransition(Transform owner){try{
   cameraObject=new GameObject("LilyRestTransitionCamera");cameraObject.transform.SetParent(owner,false);cameraObject.transform.position=new Vector3(0,0,-25000);
   camera=cameraObject.AddComponent<Camera>();camera.orthographic=true;camera.orthographicSize=540;camera.clearFlags=CameraClearFlags.Depth;camera.cullingMask=1<<5;camera.depth=2000;camera.nearClipPlane=.1f;camera.farClipPlane=30;camera.enabled=false;
   root=new GameObject("LilyRestTransitionCanvas",typeof(RectTransform),typeof(Canvas));root.layer=5;root.transform.SetParent(owner,false);
   var canvas=root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=camera;canvas.planeDistance=10;canvas.sortingOrder=32760;
   var go=new GameObject("RestBlackScreen",typeof(RectTransform),typeof(RawImage));go.layer=5;go.transform.SetParent(root.transform,false);cover=go.GetComponent<RawImage>();cover.texture=Texture2D.whiteTexture;cover.raycastTarget=false;
   var rect=cover.rectTransform;rect.anchorMin=Vector2.zero;rect.anchorMax=Vector2.one;rect.offsetMin=new Vector2(-8,-8);rect.offsetMax=new Vector2(8,8);SetAlpha(0);
  }catch{Dispose();throw;}}
  internal void Begin(){age=0;revealAt=-1;active=true;Starts++;SetAlpha(0);}
  // Native death has already faded out: continue black, then reveal once.
  internal void BeginCovered(){age=SitDelay+FadeOut;revealAt=-1;active=true;Starts++;SetAlpha(1);}
  internal static float Ease(float value){value=Mathf.Clamp01(value);return value*value*(3-2*value);}
  internal void Tick(float delta){if(!active)return;age+=Mathf.Max(0,delta);
   float alpha=revealAt>=0?1-Ease((age-revealAt)/FadeIn):Ease((age-SitDelay)/FadeOut);SetAlpha(alpha);
   if(revealAt>=0&&age>=revealAt+FadeIn){active=false;SetAlpha(0);}
  }
  internal void Reveal(){if(!ReadyToReveal)return;revealAt=age;SetAlpha(1);}
  internal void Cancel(){active=false;age=0;revealAt=-1;SetAlpha(0);}
  void SetAlpha(float value){Alpha=value;if(cover)cover.color=new Color(0,0,0,value);if(root)root.SetActive(value>0);if(camera)camera.enabled=value>0;}
  public void Dispose(){Cancel();if(root)UnityEngine.Object.Destroy(root);if(cameraObject)UnityEngine.Object.Destroy(cameraObject);root=null;cameraObject=null;cover=null;camera=null;}
 }
}
