using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
namespace LilyMod {
 // Original EL PaperSprites and MovieScene curves. Screenshot-calibrated host layout.
 public sealed class LilyVitalHud:MonoBehaviour {
  internal static LilyVitalHud Instance;
  readonly LilyHealFeedback healing=new LilyHealFeedback();
  bool healFeedbackFailed;
  internal void ShowHealing(int before,int after){
   try{healing.Show(before,after,PlayerData.instance.CurrentMaxHealth,LilyActor.Instance);}
   catch(Exception e){if(!healFeedbackFailed){healFeedbackFailed=true;ModLog.Error("EL healing HUD feedback unavailable; native heal retained: "+e);}}
  }
  internal void ShowDamage(int masks){
   try{healing.ShowDamage(masks,LilyActor.Instance);}
   catch(Exception e){if(!healFeedbackFailed){healFeedbackFailed=true;ModLog.Error("EL damage number unavailable; native damage retained: "+e);}}
  }

  readonly Dictionary<string,Texture2D> images=new Dictionary<string,Texture2D>();
  readonly Dictionary<Renderer,bool> hidden=new Dictionary<Renderer,bool>();
  readonly SpiritArt labels=new SpiritArt();
  Transform geoRoot;Vector3 geoOriginal;bool geoMoved;
  void MoveGeoDown(){
   var gc=GameCameras.instance;if(gc==null || gc.hudCanvas==null || gc.hudCamera==null)return;
   if(geoRoot==null){
    foreach(var t in gc.hudCanvas.GetComponentsInChildren<Transform>(true))
     if(t.name=="Geo Counter"){geoRoot=t;geoOriginal=t.localPosition;break;}
   }
   if(geoRoot==null || geoRoot.parent==null)return;
   float scale=Mathf.Min(1.4f*Mathf.Min(Screen.height/1080f,Screen.width/1200f),Screen.width/1060f);
   Vector3 origin=geoRoot.parent.TransformPoint(geoOriginal);
   Vector3 screen=gc.hudCamera.WorldToScreenPoint(origin);screen.y-=48f*scale;
   geoRoot.localPosition=geoRoot.parent.InverseTransformPoint(gc.hudCamera.ScreenToWorldPoint(screen));geoMoved=true;
  }
  void RestoreGeo(){if(geoMoved && geoRoot!=null)geoRoot.localPosition=geoOriginal;geoMoved=false;geoRoot=null;}
  PlayerData data;int hp=-1,max=-1,blue=-1;float delayed,shownSoul,scanAt;
  float damageAt=-100f,healAt=-100f,growAt=-100f;
  const float NineMaskWidth=832f; // Reference screenshot: x178..1010; fixed width per mask.
  static float C(string k,float t,float fallback=1f)=>LilyVitalCurves.Get(k,t,fallback);
  static Color ColorCurve(string p,float t)=>new Color(Mathf.LinearToGammaSpace(Mathf.Clamp01(C(p+".RedCurve",t))),Mathf.LinearToGammaSpace(Mathf.Clamp01(C(p+".GreenCurve",t))),Mathf.LinearToGammaSpace(Mathf.Clamp01(C(p+".BlueCurve",t))),Mathf.Clamp01(C(p+".AlphaCurve",t)));
  bool drewSuccessfully,drawFailed;string lastGate;
  // IMGUI is not rendered by hudCamera. Native StartScene gates its GameObject,
  // while showHealthUI is a legacy unlock flag (false in new PlayerData).
  bool Visible => LilyVitalHudPolicy.Visible(LilyVitals.Active,GameManager.instance!=null && GameManager.instance.IsGameplayScene(),GameCameras.instance!=null && GameCameras.instance.hudCamera!=null && GameCameras.instance.hudCamera.gameObject.activeInHierarchy,SpiritMenu.Instance!=null && SpiritMenu.Instance.Open,images.Count==5 && !drawFailed);
  bool OwnsNative => LilyVitalHudPolicy.OwnsNative(Visible,drewSuccessfully,drawFailed);
  void Awake(){
   Instance=this;
   gameObject.AddComponent<LilyLowHealthFeedback>();
   string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin/ui");
   foreach(var key in new[]{"t_level_gauge_frame","t_level_gauge","t_hpplayer_gauge_frame","t_hpplayer_gauge","t_icon_heel"}) {
    var t=new Texture2D(2,2,TextureFormat.RGBA32,false);
    if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(Path.Combine(dir,key+".png"))))throw new InvalidDataException(key);
    t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;images.Add(key,t);
   }labels.Init();
  }
  void Update(){
   if(!LilyVitals.Active){healing.Clear();RestoreNative();data=null;return;}
   var pd=PlayerData.instance;float now=Time.time;
   var lily=LilyActor.Instance;if(lily.SpiritSummonSuspended||lily.SpiritSummonDead||pd.atBench)healing.Clear();else healing.Tick(Time.deltaTime);
   if(data!=pd){data=pd;hp=pd.health;max=pd.maxHealth;blue=pd.healthBlue;delayed=hp;shownSoul=pd.MPCharge/99f;}
   if(pd.health<hp || pd.healthBlue<blue){damageAt=now;delayed=Mathf.Max(delayed,hp);}
   else if(pd.health>hp){healAt=now;delayed=pd.health;}
   if(pd.maxHealth>max)growAt=now;
   hp=pd.health;max=pd.maxHealth;blue=pd.healthBlue;
   // Delayed red damage trail uses a host interpolation; blueprint Tick bytecode is not exported.
   if(now-damageAt>.25f)delayed=Mathf.MoveTowards(delayed,hp,Time.deltaTime*Mathf.Max(1,max)*2f);
   // Conversion must visibly reach full before draining, including a threshold-crossing hit.
   float conversionAge=now-LilyVitals.Instance.SoulConvertTime;
   float soulTarget=conversionAge>=0 && conversionAge<.18f?1f:pd.MPCharge/99f;
   shownSoul=Mathf.MoveTowards(shownSoul,soulTarget,Time.deltaTime*8f);
   if(!OwnsNative)RestoreNative();
   if(Time.unscaledTime>=scanAt){
    scanAt=Time.unscaledTime+.5f;
    string gate="visible="+Visible+" drawn="+drewSuccessfully+" assets="+images.Count+" legacyHealth="+pd.showHealthUI+" cameraEnabled="+(GameCameras.instance!=null && GameCameras.instance.hudCamera!=null && GameCameras.instance.hudCamera.enabled);
    if(gate!=lastGate){lastGate=gate;ModLog.Info("EL vital HUD "+gate);}
    if(OwnsNative)FindNative();
   }
  }
  void FindNative(){
   var gc=GameCameras.instance;if(gc==null || gc.hudCanvas==null)return;
   foreach(var t in gc.hudCanvas.GetComponentsInChildren<Transform>(true))
    if(t.name=="Health" || t.name=="Soul Orb" || t.name=="Soul Orb R" || t.name=="Soul Vessels")Hide(t);
   if(gc.soulOrbFSM!=null)Hide(gc.soulOrbFSM.transform);
   if(gc.soulVesselFSM!=null)Hide(gc.soulVesselFSM.transform);
  }
  void Hide(Transform root){foreach(var r in root.GetComponentsInChildren<Renderer>(true)){if(!hidden.ContainsKey(r))hidden.Add(r,r.forceRenderingOff);r.forceRenderingOff=true;}}
  void LateUpdate(){if(!OwnsNative){RestoreGeo();RestoreNative();return;}MoveGeoDown();foreach(var kv in hidden)if(kv.Key!=null)kv.Key.forceRenderingOff=true;}
  void RestoreNative(){RestoreGeo();foreach(var kv in hidden)if(kv.Key!=null)kv.Key.forceRenderingOff=kv.Value;hidden.Clear();}
  void Image(string key,Rect r,Color color){var old=GUI.color;GUI.color=color;GUI.DrawTexture(r,images[key],ScaleMode.StretchToFill,true);GUI.color=old;}
  void UV(string key,Rect r,Rect uv,Color color){if(r.width<=0||r.height<=0)return;var old=GUI.color;GUI.color=color;GUI.DrawTextureWithTexCoords(r,images[key],uv,true);GUI.color=old;}
  void Slice(string key,Rect r,float cap,float uvCap,Color color){
   cap=Mathf.Min(cap,r.width*.5f);UV(key,new Rect(r.x,r.y,cap,r.height),new Rect(0,0,uvCap,1),color);
   UV(key,new Rect(r.x+cap,r.y,r.width-2*cap,r.height),new Rect(uvCap,0,1-2*uvCap,1),color);
   UV(key,new Rect(r.xMax-cap,r.y,cap,r.height),new Rect(1-uvCap,0,uvCap,1),color);
  }
  static Rect ScaleRect(Rect r,float x,float y)=>new Rect(r.center.x-r.width*x*.5f,r.center.y-r.height*y*.5f,r.width*x,r.height*y);
  void Fill(Rect r,float fraction,Color color){float w=r.width*Mathf.Clamp01(fraction);if(w<=0)return;GUI.BeginGroup(new Rect(r.x,r.y,w,r.height));Slice("t_hpplayer_gauge",new Rect(0,0,r.width,r.height),4f,.227f,color);GUI.EndGroup();}
  void OnGUI(){
   if(Event.current.type!=EventType.Repaint || !Visible || images.Count!=5 || LilyRestMenu.InSessionStatic)return;
   var matrix=GUI.matrix;var color=GUI.color;int depth=GUI.depth;
   try{
    GUI.depth=-20;float scale=Mathf.Min(1.4f*Mathf.Min(Screen.height/1080f,Screen.width/1200f),Screen.width/1060f);GUI.matrix=Matrix4x4.TRS(Vector3.zero,Quaternion.identity,new Vector3(scale,scale,1));GUI.color=Color.white;
    var pd=PlayerData.instance;var v=LilyVitals.Instance;float now=Time.time;
    string soulAnim=now-v.FlowerGainTime<.5f?"AnimLevelUp":"AnimGetExpPoint";float soulAge=now-(soulAnim=="AnimLevelUp"?v.FlowerGainTime:v.SoulGainTime);
    Rect frame=new Rect(25,14,160,160);float fs=C(soulAnim+".Frame.Scale",soulAge);
    Rect tank=new Rect(frame.x+frame.width*.3231132f,frame.y+frame.height*.2475f,frame.width*(.6816038f-.3231132f),frame.height*(.8275f-.2475f));
    Image("t_level_gauge",tank,new Color(70/255f,85/255f,100/255f,1));
    float fill=Mathf.Clamp01(shownSoul);UV("t_level_gauge",new Rect(tank.x,tank.yMax-tank.height*fill,tank.width,tank.height*fill),new Rect(0,0,1,fill),new Color(.9f,.94f,1f,1));
    Image("t_level_gauge_frame",ScaleRect(frame,fs,fs),ColorCurve(soulAnim+".Frame",soulAge));
    labels.HudCount(pd.MPCharge.ToString(),new Rect(frame.x+40,frame.y+57,80,45),36);
    float width=(20f+LilyVitalModel.BarWidth(Mathf.Max(1,pd.maxHealth),NineMaskWidth-20f))*(2f/3f);
    Rect bar=new Rect(178,49,width,20);string anim=now-growAt<1?"AnimHPUp":now-damageAt<.25f?"AnimDamage":"AnimHeal";float age=now-(anim=="AnimHPUp"?growAt:anim=="AnimDamage"?damageAt:healAt);
    bar.x+=C(anim+".CanvasPanel_0.Translation",age,0)*.8f;bar.y+=C(anim+".CanvasPanel_0.Translation[1]",age,0)*.8f;bar=ScaleRect(bar,C(anim+".CanvasPanel_0.Scale",age),C(anim+".CanvasPanel_0.Scale[1]",age));
    Rect inner=new Rect(bar.x+10,bar.y+6,bar.width-20,8);
    // The frame contains a translucent black interior. Draw it behind the
    // inset fill, otherwise it darkens the reference's pale ivory a second time.
    Slice("t_hpplayer_gauge_frame",bar,13.3333f,1f/3f,ColorCurve(anim+".WBP_PlayerHPCover",age));
    Fill(inner,1,new Color(84/255f,83/255f,80/255f,1));
    Fill(inner,delayed/Mathf.Max(1,max),new Color(185/255f,44/255f,44/255f,1));
    // Reference screenshot center: RGB approximately (199,198,196); no dividers.
    Fill(inner,hp/(float)Mathf.Max(1,max),new Color(200/255f,198/255f,196/255f,1));
    healing.DrawGauge(inner);
    // Blue masks remain real native health, drawn separately rather than discarded.
    if(blue>0){Rect b=new Rect(inner.x,bar.yMax+4,inner.width*Mathf.Min(blue,9)/9f,3);Fill(b,1,new Color(.4f,.75f,1f,1));labels.HudCount("+"+blue,new Rect(b.xMax+6,b.y-8,45,20),16);}
    // EL heal keycap is a permanent input hint, not a damage-only prompt.
    float bs=C("AnimButtonIdle.ButtonText.Scale",Mathf.Repeat(now,1f));
    labels.KeyCap(FocusLabel(),ScaleRect(new Rect(197,95,25,27),bs,bs));
    // Fixed reference row: remaining flowers occupy consecutive slots from the left.
    // Spent flowers disappear immediately; no dim empty-capacity marks.
    for(int i=0;i<v.Model.Flowers;i++){
     float t=now-v.FlowerTimes[i];
     bool gaining=v.FlowerRestored[i] && v.FlowerTimes[i]>=0 && t>=0 && t<.5f;
     string p="AnimRestoreItem.HealingItemImg";
     float sx=gaining?C(p+".Scale",t):1f,sy=gaining?C(p+".Scale[1]",t):1f;
     Rect slot=new Rect(236+i*44,88,44,44);
     // Rotate in slot-local coordinates so HUD scaling cannot move the pivot.
     var mat=GUI.matrix;
     try{
      GUI.matrix=mat*Matrix4x4.TRS(new Vector3(slot.center.x,slot.center.y,0),Quaternion.Euler(0,0,gaining?C(p+".Rotation",t,0):0f),Vector3.one);
      Image("t_icon_heel",new Rect(-slot.width*sx*.5f,-slot.height*sy*.5f,slot.width*sx,slot.height*sy),gaining?ColorCurve(p,t):Color.white);
     }finally{GUI.matrix=mat;}
    }
    healing.DrawNumbers();
    if(!drewSuccessfully){drewSuccessfully=true;ModLog.Info("EL vital HUD first repaint complete");}
   }catch(Exception e){drawFailed=true;drewSuccessfully=false;RestoreNative();ModLog.Error("EL vital HUD draw failed; native HUD restored: "+e);}
   finally{GUI.matrix=matrix;GUI.color=color;GUI.depth=depth;}
  }
  string focusLabel="回血";float labelRefresh;
  string FocusLabel(){
   if(Time.unscaledTime<labelRefresh)return focusLabel;labelRefresh=Time.unscaledTime+1;
   try{var type=HarmonyLib.AccessTools.TypeByName("InputHandler");var instance=HarmonyLib.AccessTools.Field(type,"Instance").GetValue(null);var actions=HarmonyLib.AccessTools.Field(type,"inputActions").GetValue(instance);var action=HarmonyLib.AccessTools.Field(actions.GetType(),"cast").GetValue(actions);var bindings=HarmonyLib.AccessTools.Property(action.GetType(),"Bindings").GetValue(action,null) as System.Collections.IEnumerable;
    if(bindings!=null)foreach(var binding in bindings)if(binding!=null && binding.GetType().Name=="KeyBindingSource"){var name=HarmonyLib.AccessTools.Property(binding.GetType(),"Name").GetValue(binding,null) as string;if(!string.IsNullOrEmpty(name)){focusLabel=name;break;}}
   }catch{}return focusLabel;
  }
  void OnDisable(){healing.Clear();RestoreNative();}
  void OnDestroy(){if(Instance==this)Instance=null;healing.Dispose();RestoreNative();labels.Dispose();foreach(var t in images.Values)Destroy(t);images.Clear();}
 }
}
