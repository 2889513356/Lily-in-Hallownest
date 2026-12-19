using System;
using System.Linq;
using GlobalEnums;
using HarmonyLib;
using UnityEngine;
using UnityEngine.UI;

namespace LilyMod
{
    internal static class NativeBindingRows
    {
        static bool building;
        internal static void EnsureKeyboard(UIButtonSkins __instance)=>Ensure(__instance,false);
        internal static void EnsureController(UIButtonSkins __instance)=>Ensure(__instance,true);
        static void Ensure(UIButtonSkins skins,bool controller)
        {
            if(building||skins==null||InputHandler.Instance?.inputActions==null)return;
            var root=controller?skins.mappableControllerButtons:skins.mappableKeyboardButtons;
            if(root==null||root.Find("LilyBinding0")!=null)return;
            var template=controller?(Component)root.GetComponentsInChildren<MappableControllerButton>(true).FirstOrDefault(k=>k.actionButtonType==HeroActionButton.ATTACK):root.GetComponentsInChildren<MappableKey>(true).FirstOrDefault(k=>k.actionButtonType==HeroActionButton.ATTACK);
            if(template==null)return;
            building=true;
            GameObject staging=null;
            try
            {
                SpiritBindings.Ensure();
                staging=new GameObject("LilyBindingStaging");staging.SetActive(false);
                var original=controller?root.GetComponentsInChildren<MappableControllerButton>(true).Cast<Component>().ToArray():root.GetComponentsInChildren<MappableKey>(true).Cast<Component>().ToArray();
                // Keep the original two columns and make room for the new rows
                // above the native defaults/back buttons.
                if(!controller)foreach(var c in original)
                {
                    var rt=(RectTransform)c.transform;var p=rt.anchoredPosition;
                    rt.anchoredPosition=c is MappableKey key&&key.actionButtonType==HeroActionButton.INVENTORY?new Vector2(445,-258):new Vector2(p.x,330+(p.y-318)*.84f);rt.localScale*=.84f;
                }
                var additions=new Selectable[3];
                for(int i=0;i<3;i++)
                {
                    var go=UnityEngine.Object.Instantiate(template.gameObject,staging.transform,false);go.name="LilyBinding"+i;go.SetActive(false);
                    var type=(HeroActionButton)(SpiritBindings.ActionBase+i);
                    if(controller)go.GetComponent<MappableControllerButton>().actionButtonType=type;else go.GetComponent<MappableKey>().actionButtonType=type;
                    foreach(var localize in go.GetComponentsInChildren<AutoLocalizeTextUI>(true))localize.enabled=false;
                    var text=go.transform.Find("Text")?.GetComponent<Text>();if(text!=null){text.text=SpiritBindings.Labels[i];text.resizeTextForBestFit=true;text.resizeTextMinSize=20;}
                    go.transform.SetParent(root,false);var rt=(RectTransform)go.transform;
                    rt.anchoredPosition=controller?new Vector2(i==1?445:-445,i==2?-242:-142):new Vector2(i==1?445:-445,i==2?-258:-174);
                    additions[i]=go.GetComponent<Selectable>();go.SetActive(true);
                }
                RegisterNavigation(root,additions);
                ModLog.Info("Native spirit remapping rows ready: "+(controller?"controller":"keyboard"));
            }
            catch(Exception e){ModLog.Error("Native spirit remapping rows: "+e);}
            finally{if(staging!=null)UnityEngine.Object.Destroy(staging);building=false;}
        }
        static void RegisterNavigation(RectTransform root,Selectable[] additions)
        {
            var screen=root.GetComponentInParent<MenuScreen>(true);
            var field=AccessTools.Field(typeof(MenuButtonList),"entries");
            var lists=screen!=null?screen.GetComponentsInChildren<MenuButtonList>(true):root.GetComponentsInParent<MenuButtonList>(true);
            var list=lists.FirstOrDefault(candidate=>((Array)field.GetValue(candidate))?.Cast<object>().Any(entry=>
            {var selectable=(Selectable)AccessTools.Field(entry.GetType(),"selectable").GetValue(entry);return selectable!=null&&selectable.transform.IsChildOf(root);})==true);
            if(list==null){ConnectNavigation(root,additions);return;}
            var old=(Array)field.GetValue(list);
            if(old==null)return;var entryType=old.GetType().GetElementType();var entries=Array.CreateInstance(entryType,old.Length+additions.Length);
            // Keep the native final Back item last in the navigation cycle.
            int insert=Math.Max(0,old.Length-1);Array.Copy(old,0,entries,0,insert);
            for(int i=0;i<additions.Length;i++){var entry=Activator.CreateInstance(entryType,true);AccessTools.Field(entryType,"selectable").SetValue(entry,additions[i]);entries.SetValue(entry,insert+i);}
            Array.Copy(old,insert,entries,insert+additions.Length,old.Length-insert);field.SetValue(list,entries);list.SetupActive();
            ConnectNavigation(root,additions);
        }
        static void ConnectNavigation(RectTransform root,Selectable[] additions)
        {
            // Some host menu builds use serialized two-column links instead of
            // MenuButtonList. Extend that final row without replacing its layout.
            var rows=root.GetComponentsInChildren<Selectable>(true).Where(s=>s.gameObject.activeSelf).ToArray();
            var ordered=rows.OrderByDescending(s=>((RectTransform)s.transform).anchoredPosition.y).ThenBy(s=>((RectTransform)s.transform).anchoredPosition.x).ToArray();
            var tail=ordered.Last();var next=tail.navigation.selectOnDown;
            if(next==null||next.transform.IsChildOf(root))
                next=rows.Where(s=>!additions.Contains(s)).OrderBy(s=>((RectTransform)s.transform).anchoredPosition.y).First().navigation.selectOnDown;
            for(int i=0;i<ordered.Length;i++)
            {
                var nav=ordered[i].navigation;nav.mode=Navigation.Mode.Explicit;
                nav.selectOnUp=i>0?ordered[i-1]:nav.selectOnUp;
                nav.selectOnDown=i+1<ordered.Length?ordered[i+1]:next;ordered[i].navigation=nav;
            }
            if(next!=null&&!next.transform.IsChildOf(root)){var nav=next.navigation;nav.selectOnUp=tail;next.navigation=nav;}
        }
    }
}
