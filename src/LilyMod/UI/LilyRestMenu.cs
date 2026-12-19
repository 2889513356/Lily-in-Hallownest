using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace LilyMod
{
    [DefaultExecutionOrder(-12000)]
    public sealed class LilyRestMenu : MonoBehaviour
    {
        public static LilyRestMenu Instance {get;private set;}
        public static bool InSessionStatic=>Instance!=null&&Instance.InSession;
        public static bool BlockHostInput=>Instance!=null&&(Instance.Entering||(Instance.InSession&&!Instance.nativeCharms&&!Instance.dismissed&&(!Instance.leaving||Instance.pendingDeparture)&&!(SpiritMenu.Instance!=null&&SpiritMenu.Instance.NativeInputAllowed)));
        public bool InSession {get;private set;}
        public bool Visible=>InSession&&!Entering&&!hidden&&!skills&&!nativeCharms&&!dismissed;
        internal bool WantsCursor=>InSession&&!Entering&&!hidden&&!nativeCharms&&!dismissed&&!leaving;
        internal bool Entering=>entry!=null&&entry.Playing;
        RestBenchTransition entry;int entryScene;
        PlayerData respawnData;PlayMakerFSM respawnBench;float respawnSince;
        internal bool RespawnArrival=>respawnData!=null;
        public int Selected {get;private set;}
        public bool NativeCharms=>nativeCharms;
        public float Opacity=>opacity;
        public int RestingSpiritCount=>spirits.Count;
        RestMenuArt art;RestMenuAudio audio;bool ready,restLast,hidden,skills,nativeCharms,dismissed,closing,leaving,pendingDeparture;
        float restSince,fadeFrom,fadeTo,fadeAt,opacity,focusAt,pressAt=-10,repeatAt,messageUntil,confirmAt;
        int direction,pending=-1;bool charmOpened;float nativeAt;string partyKey="";
        readonly List<RestSpiritActor> spirits=new List<RestSpiritActor>();
        readonly Dictionary<Renderer,bool> hudRenderers=new Dictionary<Renderer,bool>();
        readonly Dictionary<Canvas,float> hudCanvases=new Dictionary<Canvas,float>();
        Vector3 lastMouse;PlayMakerFSM bench;
        readonly RaycastHit2D[] restSupports=new RaycastHit2D[16];
        internal bool TryRestGround(Vector3 hero,float x,out Vector3 point){
            var filter=new ContactFilter2D();filter.SetLayerMask(1<<8);filter.useTriggers=false;
            int n=Physics2D.Raycast(new Vector2(x,hero.y+1),Vector2.down,filter,restSupports,9f);float distance=float.PositiveInfinity;point=new Vector3(x,hero.y-1.3f,hero.z);bool found=false;
            for(int i=0;i<n;i++){var hit=restSupports[i];if(hit.collider==null||hit.normal.y<.5f||hit.distance>=distance)continue;distance=hit.distance;point.y=hit.point.y;found=true;}return found;
        }
        void Awake()
        {
            Instance=this;
            try{art=new RestMenuArt();art.Create(transform);audio=new RestMenuAudio(gameObject);ready=true;ModLog.Info("EL rest menu ready: native font faces, original cursor, 0.25s fade / 0.8s focus");}
            catch(Exception e){ModLog.Error("Rest menu initialization: "+e);Cleanup();enabled=false;}
        }
        void Update()
        {
            if(!ready)return;var lily=LilyActor.Instance;var gm=GameManager.instance;
            bool rest=lily!=null&&lily.isActiveAndEnabled&&lily.AtRest&&!lily.SpiritSummonSuspended&&PlayerData.instance!=null&&PlayerData.instance.atBench&&gm!=null&&!gm.IsMenuScene()&&!gm.IsTitleScreenScene();
            int scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if(RespawnArrival&&(!ReferenceEquals(respawnData,PlayerData.instance)||respawnBench==null||entryScene!=scene||gm==null||!gm.IsGameplayScene()||Time.unscaledTime-respawnSince>12f)){CancelRespawnArrival();entry?.Cancel();}
            if(restLast&&entryScene!=scene){if(InSession)EndSession();entry?.Cancel();restLast=false;}
            if(RespawnArrival&&!rest){HideHud();return;}
            if(!rest){entry?.Cancel();if(InSession)EndSession(lily==null||lily.SpiritSummonSuspended||lily.SpiritSummonDead||gm==null||!gm.IsGameplayScene());else RestoreHud();restLast=false;return;}
            bool startedEntry=false;
            if(!restLast){restSince=Time.unscaledTime;restLast=true;entryScene=scene;startedEntry=true;
                try{if(!RespawnArrival&&SpiritInput.InstallIsolation()){if(entry==null)entry=new RestBenchTransition(transform);entry.Begin();ModLog.Info("Rest entry transition started");}}
                catch(Exception e){entry?.Dispose();entry=null;ModLog.Error("Rest entry fade unavailable: "+e);}
            }
            entry?.Tick(startedEntry?0:Time.unscaledDeltaTime);
            if(!InSession){if(entry!=null?entry.Opaque:Time.unscaledTime-restSince>=.5f)BeginSession();if(!InSession)return;}
            if(Entering){HideHud();if(entry.ReadyToReveal&&(!RespawnArrival||lily.RestArrivalReady)){ShowRoot();entry.Reveal();if(RespawnArrival){CancelRespawnArrival();ModLog.Info("Rest respawn reveal: seated pose and menu ready");}}
                if(entry.Revealing){float blend=Mathf.Clamp01((Time.unscaledTime-fadeAt)/.25f);opacity=Mathf.Lerp(fadeFrom,fadeTo,Mathf.SmoothStep(0,1,blend));art.Tick(opacity,Selected,Time.unscaledTime-focusAt,-1);}
                return;
            }
            if(leaving)
            {
                if(pendingDeparture&&lily.RestDepartureReady)
                {
                    // The source wake is complete already. Prevent the native
                    // bench from waiting on its hidden knight wake a second time.
                    var sleeping=bench.FsmVariables.GetFsmBool("Sleeping");if(sleeping!=null)sleeping.Value=false;
                    pendingDeparture=false;lily.FinishRestDeparture();bench.SendEvent("GET UP");
                    ModLog.Info("Rest depart: source wake/stand completed, native GET UP sent");
                }
                return;
            }
            if(nativeCharms)
            {
                // Opening is confirmed by the actual inventory FSM state below.
                var fsm=gm.inventoryFSM;string state=fsm!=null?fsm.ActiveStateName:"";
                if(state.IndexOf("Open",StringComparison.OrdinalIgnoreCase)>=0||state=="Control")charmOpened=true;
                if(charmOpened&&IsInventoryClosed(state)&&Time.unscaledTime-nativeAt>.3f){nativeCharms=false;ShowRoot();ModLog.Info("Rest relics returned to home");}
                else if(!charmOpened&&Time.unscaledTime-nativeAt>3f){nativeCharms=false;ShowRoot();Feedback("遗物界面打开失败");}
                return;
            }
            if(skills)
            {if(SpiritMenu.Instance==null||!SpiritMenu.Instance.Open){skills=false;ShowRoot();}return;}
            if(dismissed)return;
            float t=Mathf.Clamp01((Time.unscaledTime-fadeAt)/.25f);opacity=Mathf.Lerp(fadeFrom,fadeTo,Mathf.SmoothStep(0,1,t));
            art.Tick(opacity,Selected,Time.unscaledTime-focusAt,pressAt<0?-1:Time.unscaledTime-pressAt);
            if(closing&&t>=1){closing=false;if(pending>=0){int action=pending;pending=-1;Execute(action);}else if(hidden)art.Show(false);else{dismissed=true;art.Show(false);RestoreHud();}return;}
            if(messageUntil>0&&Time.unscaledTime>=messageUntil){art.Message.Set("",25);messageUntil=0;}
            if(pending>=0&&Time.unscaledTime>=confirmAt&&!closing){Fade(0);closing=true;return;}
            if(pending>=0)return;
            int menuAction=RestMenuInput.Read();
            if(menuAction==RestMenuInput.Cancel){Dismiss();return;}
            if(menuAction==RestMenuInput.None&&Input.GetKeyDown(RestMenuInput.HideKey)){ToggleHidden();return;}
            if(hidden)return;
            if(t<1)return;
            int next=SpiritInput.Read("up",false)||Input.GetKey(KeyCode.UpArrow)?-1:SpiritInput.Read("down",false)||Input.GetKey(KeyCode.DownArrow)?1:0;
            if(next==0)direction=0;
            else if(next!=direction||Time.unscaledTime>=repeatAt){bool first=next!=direction;direction=next;repeatAt=Time.unscaledTime+(first?.3f:.1f);Select((Selected+next+8)%8);}
            Vector3 mouse=MenuCursor.MousePosition;if((mouse-lastMouse).sqrMagnitude>1){int hover=art.Hover(mouse);if(hover>=0)Select(hover);lastMouse=mouse;}
            if(MenuCursor.LeftPressed){int hover=art.Hover(mouse);if(hover>=0){Select(hover);Confirm();return;}}
            if(menuAction==RestMenuInput.Submit)Confirm();
        }
        static bool IsInventoryClosed(string state)=>state=="Closed"||state=="Inactive"||state=="Init";
        internal void BeginRespawnArrival(PlayerData pd,PlayMakerFSM savedBench)
        {
            if(!ready||!isActiveAndEnabled||pd==null||savedBench==null)return;
            try{
                if(InSession)EndSession();
                if(!SpiritInput.InstallIsolation())return;
                if(entry==null)entry=new RestBenchTransition(transform);
                respawnData=pd;respawnBench=savedBench;respawnSince=Time.unscaledTime;
                entryScene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;restLast=false;
                entry.BeginCovered();HideHud();
                ModLog.Info("Rest respawn covered before native placement bench="+savedBench.gameObject.name);
            }catch(Exception e){CancelRespawnArrival();entry?.Cancel();ModLog.Error("Rest respawn handoff unavailable: "+e);}
        }
        void CancelRespawnArrival(){respawnData=null;respawnBench=null;}
        void BeginSession()
        {
            if(!SpiritInput.InstallIsolation()){Feedback("界面打开失败");return;}
            InSession=true;Selected=0;hidden=skills=nativeCharms=dismissed=closing=leaving=pendingDeparture=false;pending=-1;opacity=0;
            bench=FindBench();art.Title.Set(PlaceName(),40);ShowRoot();RefreshParty();
            ModLog.Info("Rest home entered scene="+UnityEngine.SceneManagement.SceneManager.GetActiveScene().name+" bench="+(bench!=null?bench.gameObject.name:"none"));
        }
        void ShowRoot(){hidden=dismissed=false;art.Show(true);HideHud();Fade(1);focusAt=Time.unscaledTime;pressAt=-1;}
        void Fade(float to){fadeFrom=opacity;fadeTo=to;fadeAt=Time.unscaledTime;}
        internal void Select(int index){if(Entering)return;int next=Mathf.Clamp(index,0,7);if(next==Selected)return;Selected=next;focusAt=Time.unscaledTime;audio?.Play(0);ModLog.Info("Rest selected="+Selected);}
        internal void Confirm(){if(!Visible||closing||pending>=0)return;audio?.Play(1);pressAt=Time.unscaledTime;pending=Selected;confirmAt=Time.unscaledTime+.08f;ModLog.Info("Rest confirm="+Selected);}
        internal void ToggleHidden(){if(Entering||skills||nativeCharms||dismissed||pending>=0)return;hidden=!hidden;closing=hidden;if(hidden){Fade(0);}else{art.Show(true);Fade(1);}ModLog.Info("Rest hide-ui="+hidden);}
        internal void Dismiss(){if(Entering)return;audio?.Play(2);pending=-1;hidden=false;Fade(0);closing=true;ModLog.Info("Rest close requested");}
        void Execute(int action)
        {
            switch(action)
            {
                case 1:
                    if(SpiritMenu.Instance!=null&&SpiritMenu.Instance.OpenFromRestPoint()){skills=true;art.Show(false);RestoreHud();}
                    else{ShowRoot();Feedback("技能界面打开失败");}break;
                case 2:OpenCharms();break;
                case 6:
                    ShowRoot();Feedback("保存中");var menu=SpiritMenu.Instance;if(menu!=null)menu.SaveAtRestPoint();
                    GameManager.instance.SaveGame(success=>{ModLog.Info("Rest save completed success="+success);if(Instance!=null&&Instance.InSession)Instance.Feedback(success?"已保存":"保存失败");});break;
                case 7:LeaveBench();break;
                default:ShowRoot();Feedback("当前主页暂未接入");break;
            }
        }
        void Feedback(string value){if(art==null)return;art.Message.Set(value,25);messageUntil=Time.unscaledTime+2.5f;}
        void OpenCharms()
        {
            // Filled from the host's existing inventory FSM; no replacement charm model.
            var inventory=GameManager.instance.inventoryFSM;
            if(inventory==null){ShowRoot();Feedback("遗物界面打开失败");return;}
            nativeCharms=true;charmOpened=false;nativeAt=Time.unscaledTime;art.Show(false);RestoreHud();
            PlayerData.instance.SetInt("currentInvPane",1);
            inventory.SendEvent("BUTTON PRESSED");
            ModLog.Info("Rest native charms opening state="+inventory.ActiveStateName);
        }
        void LeaveBench()
        {
            RestoreHud();art.Show(false);leaving=true;
            if(bench!=null&&LilyActor.Instance!=null){pendingDeparture=true;LilyActor.Instance.BeginRestDeparture();}
            else{leaving=false;ShowRoot();Feedback("出发失败");return;}
            foreach(var spirit in spirits)spirit.BeginExit();
            ModLog.Info("Rest depart: playing source wake/stand before native bench exit");
        }
        PlayMakerFSM FindBench()
        {
            var hero=HeroController.instance;if(hero==null)return null;
            return UnityEngine.Object.FindObjectsByType<PlayMakerFSM>(FindObjectsInactive.Include,FindObjectsSortMode.None)
                .Where(f=>f.FsmName=="Bench Control").OrderBy(f=>(f.transform.position-hero.transform.position).sqrMagnitude).FirstOrDefault();
        }
        string PlaceName()
        {
            string zone=GameManager.instance.GetCurrentMapZone();
            switch(zone){case "TOWN":return "德特茅斯";case "CROSSROADS":return "遗忘十字路";case "GREEN_PATH":return "苍绿之径";case "FUNGUS_WASTES":return "真菌荒地";case "CITY":return "泪水之城";case "DEEP_NEST":return "深邃巢穴";case "ROYAL_GARDENS":return "王后花园";case "ROYAL_WATERWAYS":return "皇家水道";case "ANCIENT_BASIN":return "古老盆地";case "RESTING_GROUNDS":return "安息之地";case "CRYSTAL_PEAK":return "水晶山峰";case "FOG_CANYON":return "雾之峡谷";case "CLIFFS":return "呼啸悬崖";case "HIVE":return "蜂巢";default:return "休息点";}
        }
        void LateUpdate()
        {
            if(!InSession){if(spirits.Count>0){var lily=LilyActor.Instance;if(lily==null||lily.SpiritSummonSuspended||entryScene!=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle){ClearParty();return;}foreach(var spirit in spirits)spirit.TickExit(Time.deltaTime);if(spirits.All(s=>s.ExitComplete))ClearParty();}return;}RefreshParty();var hero=HeroController.instance;if(hero==null)return;
            foreach(var spirit in spirits){int slot=spirit.Slot;float x=slot==0?-3.2f:slot==1?2.8f:5.1f;bool supported=TryRestGround(hero.transform.position,hero.transform.position.x+x,out var ground);spirit.Tick(ground,slot==0?1:-1,Mathf.Clamp01((Time.unscaledTime-restSince-.45f)/.4f),supported,leaving?Time.deltaTime:Mathf.Min(Time.unscaledDeltaTime,.1f));}
            if(Visible||hidden||Entering)HideHud();
        }
        void RefreshParty()
        {
            var menu=SpiritMenu.Instance;var lily=LilyActor.Instance;if(menu==null||lily==null)return;
            // Rest anchors belong to command slots. Preserve empty entries in
            // the key as well, so moving one spirit between slots refreshes it.
            var ids=Enumerable.Range(0,3).Select(i=>menu.Loadout.Get(menu.Loadout.ActiveSet,i)).ToArray();string key=string.Join("|",ids);
            if(key==partyKey)return;foreach(var spirit in spirits)spirit.Dispose();spirits.Clear();partyKey=key;
            for(int slot=0;slot<ids.Length;slot++){string id=ids[slot];if(string.IsNullOrEmpty(id))continue;try{spirits.Add(new RestSpiritActor(id,lily.GetComponent<Renderer>(),slot));}catch(Exception e){ModLog.Error("Rest spirit "+id+": "+e);}}
        }
        void HideHud()
        {
            var cameras=GameCameras.instance;if(cameras==null||cameras.hudCanvas==null)return;
            foreach(var renderer in cameras.hudCanvas.GetComponentsInChildren<Renderer>(true)){if(!hudRenderers.ContainsKey(renderer))hudRenderers[renderer]=renderer.enabled;renderer.enabled=false;}
            foreach(var canvas in cameras.hudCanvas.GetComponentsInChildren<Canvas>(true)){if(!hudCanvases.ContainsKey(canvas))hudCanvases[canvas]=canvas.enabled?1:0;canvas.enabled=false;}
        }
        void RestoreHud(){foreach(var pair in hudRenderers)if(pair.Key!=null)pair.Key.enabled=pair.Value;hudRenderers.Clear();foreach(var pair in hudCanvases)if(pair.Key!=null)pair.Key.enabled=pair.Value>0;hudCanvases.Clear();}
        void ClearParty(){foreach(var spirit in spirits)spirit.Dispose();spirits.Clear();partyKey="";}
        void EndSession(bool immediate=true){CancelRespawnArrival();entry?.Cancel();InSession=false;pendingDeparture=false;LilyActor.Instance?.FinishRestDeparture();RestoreHud();art.Show(false);if(immediate)ClearParty();else{foreach(var spirit in spirits)spirit.BeginExit();partyKey="";}pending=-1;ModLog.Info("Rest session cleaned");}
        void Cleanup(){CancelRespawnArrival();if(InSession)EndSession();ClearParty();entry?.Dispose();entry=null;RestoreHud();if(art!=null){art.Dispose();art=null;}audio?.Dispose();audio=null;ready=false;if(Instance==this)Instance=null;}
        void OnDisable(){CancelRespawnArrival();entry?.Cancel();restLast=false;if(InSession)EndSession();else{ClearParty();RestoreHud();}}
        void OnDestroy(){Cleanup();}
    }
}

