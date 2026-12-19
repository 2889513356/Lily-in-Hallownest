using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using GlobalEnums;
using HarmonyLib;
using InControl;
using Newtonsoft.Json;
using UnityEngine;

namespace LilyMod
{
    // Extend the host action set so native rebinding, duplicate handling and
    // keyboard/controller input all use the same InControl pipeline.
    internal sealed class SpiritBindings : MonoBehaviour
    {
        internal static readonly string[] Names={"LilySummon2","LilySummon3","LilySwitchSet"};
        internal static readonly string[] Labels={"第二召唤","第三召唤","切换技能组"};
        internal static readonly Key[] Defaults={Key.V,Key.B,Key.F7};
        internal const int ActionBase=1001;
        static HeroActions owner;
        static PlayerAction[] actions;
        static bool installed,loading,dirty;
        static float saveAfter;
        static string committed;
        internal static string StoragePath=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"spirit-keybindings.json");
        internal static bool Listening=>InputHandler.Instance?.inputActions?.IsListeningForBinding??false;

        internal static void Install()
        {
            if(installed)return;
            var h=new Harmony("lily.native-spirit-bindings");
            h.Patch(AccessTools.Method(typeof(InputHandler),nameof(InputHandler.ActionButtonToPlayerAction)),prefix:new HarmonyMethod(typeof(SpiritBindings),nameof(ResolveAction)));
            h.Patch(AccessTools.Method(typeof(InputHandler),nameof(InputHandler.ResetDefaultKeyBindings)),postfix:new HarmonyMethod(typeof(SpiritBindings),nameof(ResetKeyboard)));
            h.Patch(AccessTools.Method(typeof(InputHandler),nameof(InputHandler.ResetDefaultControllerButtonBindings)),postfix:new HarmonyMethod(typeof(SpiritBindings),nameof(ResetController)));
            h.Patch(AccessTools.Method(typeof(InputHandler),"MapControllerButtons"),prefix:new HarmonyMethod(typeof(SpiritBindings),nameof(BeforeControllerMap)),postfix:new HarmonyMethod(typeof(SpiritBindings),nameof(AfterControllerMap)));
            h.Patch(AccessTools.Method(typeof(MappableKey),nameof(MappableKey.ListenForNewButton)),postfix:new HarmonyMethod(typeof(SpiritBindings),nameof(PreserveControllerBinding)));
            h.Patch(AccessTools.Method(typeof(UIButtonSkins),nameof(UIButtonSkins.RefreshKeyMappings)),prefix:new HarmonyMethod(typeof(NativeBindingRows),nameof(NativeBindingRows.EnsureKeyboard)));
            h.Patch(AccessTools.Method(typeof(UIButtonSkins),nameof(UIButtonSkins.RefreshButtonMappings)),prefix:new HarmonyMethod(typeof(NativeBindingRows),nameof(NativeBindingRows.EnsureController)));
            installed=true;
        }
        void Update()
        {
            Ensure();
            var skins=UIManager.instance?.uiButtonSkins;
            if(skins!=null){NativeBindingRows.EnsureKeyboard(skins);NativeBindingRows.EnsureController(skins);}
            if(dirty&&!Listening&&Time.unscaledTime>=saveAfter)Save();
        }
        void OnApplicationQuit(){if(dirty&&!Listening)Save();}
        internal static void Ensure()
        {
            var current=InputHandler.Instance?.inputActions;if(current==null||ReferenceEquals(current,owner))return;
            if(actions!=null)foreach(var action in actions)action.OnBindingsChanged-=Changed;
            owner=current;loading=true;
            try
            {
                actions=Names.Select(name=>current.GetPlayerActionByName(name)??new PlayerAction(name,current)).ToArray();
                for(int i=0;i<3;i++)if(actions[i].UnfilteredBindings.Count==0)actions[i].AddBinding(new KeyBindingSource(Defaults[i]));
                if(File.Exists(StoragePath))Restore(File.ReadAllText(StoragePath));
                committed=Serialize();dirty=false;
                foreach(var action in actions)action.OnBindingsChanged+=Changed;
            }
            catch(Exception e){ModLog.Error("Spirit keybindings load: "+e);}
            finally{loading=false;}
        }
        internal static PlayerAction Action(int index){Ensure();return actions!=null&&index>=0&&index<3?actions[index]:null;}
        internal static bool Read(int index,bool pressed=true)
        {
            var action=Action(index);if(action==null||Listening)return false;
            return pressed?action.WasPressed:action.IsPressed;
        }
        internal static string Label(int index)
        {
            var action=Action(index);if(action==null)return "—";
            bool controller=Platform.Current!=null&&Platform.Current.IsControllerImplicit;
            var binding=action.Bindings.FirstOrDefault(b=>controller?b is DeviceBindingSource:b is KeyBindingSource||b is MouseBindingSource);
            return binding?.Name??"—";
        }
        static bool ResolveAction(HeroActionButton actionButtonType,ref PlayerAction __result)
        {
            int index=(int)actionButtonType-ActionBase;if(index<0||index>=3)return true;
            __result=Action(index);return false;
        }
        static void PreserveControllerBinding(MappableKey __instance)
        {
            if((int)__instance.actionButtonType<ActionBase||(int)__instance.actionButtonType>=ActionBase+3)return;
            var action=Action((int)__instance.actionButtonType-ActionBase);
            var old=(List<BindingSource>)AccessTools.Field(typeof(MappableKey),"oldBindings").GetValue(__instance);
            foreach(var binding in old.Where(b=>b is DeviceBindingSource))action.AddBinding(binding);
        }
        static void Changed(){if(loading)return;dirty=true;saveAfter=Time.unscaledTime+.15f;}
        // The host resets the whole action set when a gamepad connects or its
        // mapping changes. Preserve the additional actions across that reset.
        static void BeforeControllerMap(out string __state){Ensure();__state=actions!=null?Serialize():null;}
        static void AfterControllerMap(string __state){if(__state!=null)Restore(__state);}
        static void ResetKeyboard()
        {
            Ensure();if(actions==null)return;
            for(int i=0;i<3;i++)
            {
                var retained=actions[i].UnfilteredBindings.OfType<DeviceBindingSource>().ToArray();
                actions[i].ClearBindings();foreach(var binding in retained)actions[i].AddBinding(binding);
                actions[i].AddBinding(new KeyBindingSource(Defaults[i]));
            }
            Changed();
        }
        static void ResetController()
        {
            Ensure();if(actions==null)return;
            foreach(var action in actions)
            {
                var retained=action.UnfilteredBindings.Where(b=>!(b is DeviceBindingSource)).ToArray();
                action.ClearBindings();foreach(var binding in retained)action.AddBinding(binding);
            }
            Changed();
        }
        internal sealed class BindingRecord{public string Type;public string Data;}
        internal sealed class BindingFile{public int Version=1;public Dictionary<string,List<BindingRecord>> Actions=new Dictionary<string,List<BindingRecord>>();}
        internal static string Serialize()
        {
            var file=new BindingFile();
            if(actions!=null)foreach(var action in actions)
            {
                var records=new List<BindingRecord>();
                foreach(var binding in action.UnfilteredBindings)
                {
                    string type=binding is KeyBindingSource?"key":binding is MouseBindingSource?"mouse":binding is DeviceBindingSource?"controller":null;if(type==null)continue;
                    using(var stream=new MemoryStream()){using(var writer=new BinaryWriter(stream,System.Text.Encoding.UTF8,true))binding.Save(writer);records.Add(new BindingRecord{Type=type,Data=Convert.ToBase64String(stream.ToArray())});}
                }
                file.Actions[action.Name]=records;
            }
            return JsonConvert.SerializeObject(file,Formatting.Indented);
        }
        internal static void Restore(string json)
        {
            var file=JsonConvert.DeserializeObject<BindingFile>(json);if(file==null||file.Version!=1||file.Actions==null)throw new InvalidDataException("Unknown spirit binding format");
            var decoded=new Dictionary<PlayerAction,List<BindingSource>>();
            foreach(var action in actions)if(file.Actions.TryGetValue(action.Name,out var records))
            {
                var list=new List<BindingSource>();
                foreach(var record in records)
                {
                    BindingSource binding=record.Type=="key"?(BindingSource)new KeyBindingSource(Key.None):record.Type=="mouse"?new MouseBindingSource(Mouse.None):record.Type=="controller"?new DeviceBindingSource(InputControlType.None):throw new InvalidDataException("Unknown spirit binding type");
                    using(var stream=new MemoryStream(Convert.FromBase64String(record.Data)))using(var reader=new BinaryReader(stream))binding.Load(reader,2);
                    list.Add(binding);
                }
                decoded[action]=list;
            }
            bool previous=loading;loading=true;
            try{foreach(var entry in decoded){entry.Key.ClearBindings();foreach(var binding in entry.Value)entry.Key.AddBinding(binding);}}
            finally{loading=previous;}
        }
        internal static void Save()
        {
            if(actions==null||Listening)return;
            try
            {
                string json=Serialize();if(json==committed){dirty=false;return;}
                string path=StoragePath,temp=path+".new";File.WriteAllText(temp,json);
                if(File.Exists(path))File.Replace(temp,path,path+".bak");else File.Move(temp,path);
                committed=json;dirty=false;ModLog.Info("Spirit keybindings saved");
            }catch(Exception e){dirty=false;ModLog.Error("Spirit keybindings save: "+e);}
        }
    }
}
