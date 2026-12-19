using System;
using System.Collections;
using UnityEngine;
using GlobalEnums;
using HarmonyLib;

namespace LilyMod
{
    public partial class SpiritMenu
    {
        int selectedTab=1,nativeTab=-1;
        bool tabFocus,nativeOpened,nativeClosing,nativeReady;
        float nativeAt;
        Coroutine nativeRoutine;
        static bool nativeHooks;
        internal bool NativePageActive=>nativeTab>=0;
        internal bool NativeInputAllowed=>NativePageActive&&nativeReady&&!nativeClosing&&Time.unscaledTime-nativeAt>.3f;
        static readonly string[] TabDescriptions={"猎人日志","技能","护符","物品栏","操作设置","地图"};
        static bool InventoryClosed(string state)=>state=="Closed"||state=="Inactive"||state=="Init";

        bool NavigateTabs()
        {
            if(skillPlacing)return false;
            int pane=SpiritInput.Read("paneLeft")?-1:SpiritInput.Read("paneRight")?1:0;
            if(pane!=0){SelectTab((selectedTab+pane+6)%6);return true;}
            int hit=skillPage.HitTab(MenuCursor.MousePosition);
            if(hit>=0&&MenuCursor.LeftPressed){SelectTab(hit);OpenNativeTab(hit);return true;}
            if(!tabFocus)return false;
            int action=RestMenuInput.Read();
            if(action==RestMenuInput.Cancel||SpiritInput.Read("down")){tabFocus=false;selectedTab=1;_heldDirection=0;return true;}
            if(SpiritInput.Read("left"))SelectTab((selectedTab+5)%6);
            else if(SpiritInput.Read("right"))SelectTab((selectedTab+1)%6);
            if(action==RestMenuInput.Submit)OpenNativeTab(selectedTab);
            // Clicking a skill leaves header navigation and uses the usual equip flow.
            if(MenuCursor.LeftPressed&&skillPage.Hit(MenuCursor.MousePosition)>=0){tabFocus=false;selectedTab=1;return false;}
            return true;
        }
        internal void SelectTab(int tab)
        {
            selectedTab=Mathf.Clamp(tab,0,5);tabFocus=true;_heldDirection=0;skillAudio?.Play(0);
        }
        internal void OpenNativeTab(int tab)
        {
            if(!Open||NativePageActive||skillPlacing||tab<0||tab>5)return;
            if(tab==1){tabFocus=false;selectedTab=1;return;}
            var gm=GameManager.instance;var pd=PlayerData.instance;
            if(gm==null||pd==null)return;
            string required=tab==0?"hasJournal":tab==2?"hasCharm":tab==5?"hasMap":null;
            if(required!=null&&!pd.GetBool(required)){skillPage.Feedback("尚未获得"+TabDescriptions[tab]);skillAudio?.Play(2);return;}
            if(tab!=4&&(gm.inventoryFSM==null||!InventoryClosed(gm.inventoryFSM.ActiveStateName))){skillPage.Feedback("界面暂时无法打开");return;}
            if(tab==4&&(UIManager.instance==null||gm.gameState!=GameState.PLAYING||pd.disablePause)){skillPage.Feedback("界面暂时无法打开");return;}
            if(tab==4)InstallNativeHooks();
            nativeTab=tab;nativeAt=Time.unscaledTime;nativeOpened=nativeClosing=false;nativeReady=tab!=4;
            skillAudio?.Play(1);skillPage.Show(false);
            Time.timeScale=_oldTimeScale>0?_oldTimeScale:1f;
            if(tab==4)nativeRoutine=StartCoroutine(OpenNativeControls());
            else
            {
                pd.SetInt("currentInvPane",tab==0?2:tab==2?1:tab==3?0:3);
                gm.inventoryFSM.SendEvent("BUTTON PRESSED");
            }
            ModLog.Info("Skill native page opening tab="+tab+" page="+TabDescriptions[tab]);
        }
        void TickNativePage()
        {
            if(nativeTab==4)
            {
                var ui=UIManager.instance;
                bool root=ui!=null&&(ui.menuState==MainMenuState.KEYBOARD_MENU||ui.menuState==MainMenuState.GAMEPAD_MENU);
                bool cancel=NativeInputAllowed&&root&&!ui.IsAnimatingMenus&&ui.uiButtonSkins.listeningKey==null&&RestMenuInput.Read()==RestMenuInput.Cancel;
                if(nativeReady&&!nativeClosing&&(GameManager.instance.gameState==GameState.PLAYING||cancel))
                {nativeClosing=true;nativeRoutine=StartCoroutine(CloseNativeControls());}
                return;
            }
            var fsm=GameManager.instance.inventoryFSM;string state=fsm!=null?fsm.ActiveStateName:"Closed";
            if(state=="Opened")nativeOpened=true;
            if(nativeOpened&&InventoryClosed(state)){ReturnToSkills();return;}
            if(!nativeOpened&&Time.unscaledTime-nativeAt>4&&InventoryClosed(state)){ReturnToSkills();skillPage.Feedback("界面打开失败");return;}
            if(NativeInputAllowed&&state=="Opened"&&RestMenuInput.Read()==RestMenuInput.Cancel)
            {nativeClosing=true;fsm.SendEvent("CLOSE");}
        }
        IEnumerator OpenNativeControls()
        {
            var gm=GameManager.instance;var ui=UIManager.instance;
            yield return gm.StartCoroutine(gm.PauseGameToggle());
            if(!NativePageActive)yield break;
            if(gm.gameState!=GameState.PAUSED){ReturnToSkills();skillPage.Feedback("界面打开失败");yield break;}
            // The host UI FSM opens Pause asynchronously after the game state changes.
            // Wait for that animation before HideCurrentMenu chooses its target.
            float deadline=Time.unscaledTime+4f;
            while(NativePageActive&&(ui.menuState!=MainMenuState.PAUSE_MENU||ui.IsAnimatingMenus)&&Time.unscaledTime<deadline)yield return null;
            if(!NativePageActive)yield break;
            if(ui.menuState!=MainMenuState.PAUSE_MENU||ui.IsAnimatingMenus)
            {nativeClosing=true;yield return CloseNativeControls();skillPage.Feedback("界面打开失败");yield break;}
            // Use the host screen, selection, remapping and platform prompts intact.
            yield return ui.StartCoroutine(Platform.Current.IsControllerImplicit?ui.GoToControllerMenu():ui.GoToKeyboardMenu());
            if(!NativePageActive)yield break;
            InputHandler.Instance.StartUIInput();nativeReady=nativeOpened=true;nativeRoutine=null;
            ModLog.Info("Skill native controls ready state="+ui.menuState);
        }
        static void InstallNativeHooks()
        {
            if(nativeHooks)return;
            var harmony=new Harmony("lily.native-skill-page-return");
            foreach(string method in new[]{"UIGoToOptionsMenu","ApplyKeyboardMenuSettings","ApplyControllerMenuSettings"})
                harmony.Patch(AccessTools.Method(typeof(UIManager),method),prefix:new HarmonyMethod(typeof(SpiritMenu),nameof(NativeControlsBack)));
            nativeHooks=true;
        }
        static bool NativeControlsBack()
        {
            var menu=Instance;if(menu==null||menu.nativeTab!=4)return true;
            if(menu.nativeReady&&!menu.nativeClosing){menu.nativeClosing=true;menu.nativeRoutine=menu.StartCoroutine(menu.CloseNativeControls());}
            return false;
        }
        IEnumerator CloseNativeControls()
        {
            var ui=UIManager.instance;var gm=GameManager.instance;
            // Abort a pending rebind the same way as GoToOptionsMenu does.
            var key=ui.uiButtonSkins.listeningKey;if(key!=null){key.StopActionListening();key.AbortRebind();}
            InputHandler.Instance.StopUIInput();
            yield return ui.StartCoroutine(ui.HideCurrentMenu());
            ui.HideMenuInstant(ui.pauseMenuScreen);
            ui.UIClosePauseMenu();
            if(gm.gameState==GameState.PAUSED)yield return gm.StartCoroutine(gm.PauseGameToggle());
            nativeRoutine=null;ReturnToSkills();
        }
        void ReturnToSkills()
        {
            ModLog.Info("Skill native page returned tab="+nativeTab);
            nativeTab=-1;nativeReady=nativeClosing=nativeOpened=false;
            if(!Open)return;
            // The inventory FSM owns its close transition; re-freeze only after it ends.
            Time.timeScale=0;tabFocus=false;selectedTab=1;skillMouse=MenuCursor.MousePosition;_heldDirection=0;
            _closing=false;_fadeFrom=0;_fadeStart=Time.unscaledTime;skillPage.Show(true);
        }
        void AbortNativePage()
        {
            if(!NativePageActive)return;
            if(nativeRoutine!=null){StopCoroutine(nativeRoutine);nativeRoutine=null;}
            var gm=GameManager.instance;var ui=UIManager.instance;
            if(nativeTab==4&&gm!=null&&gm.gameState==GameState.PAUSED)
            {if(ui!=null)ui.UIClosePauseMenu();gm.StartCoroutine(gm.PauseGameToggle());}
            else if(gm!=null&&gm.inventoryFSM!=null&&!InventoryClosed(gm.inventoryFSM.ActiveStateName))gm.inventoryFSM.SendEvent("CLOSE");
            nativeTab=-1;nativeReady=nativeClosing=nativeOpened=false;
        }
    }
}
