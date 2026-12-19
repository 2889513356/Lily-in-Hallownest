using System;
using System.Reflection;
namespace LilyMod
{
    // 读取HK实际PlayerAction，自动继承键盘重绑定和当前手柄，不另设方向键。
    public static class SpiritInput
    {
        static Type handler;
        static bool menuRead;
        static bool isolated;
        static readonly System.Collections.Generic.HashSet<object> controls=new System.Collections.Generic.HashSet<object>();
        static readonly System.Collections.Generic.HashSet<MethodBase> patched=new System.Collections.Generic.HashSet<MethodBase>();
        static bool Block(object control) => !menuRead && controls.Contains(control) &&
            ((SpiritMenu.Instance!=null && SpiritMenu.Instance.Open && !SpiritMenu.Instance.NativeInputAllowed) || LilyRestMenu.BlockHostInput);
        static bool BoolInput(object __instance,ref bool __result) { if(!Block(__instance)) return true; __result=false; return false; }
        static bool FloatInput(object __instance,ref float __result) { if(!Block(__instance)) return true; __result=0f; return false; }
        static bool VectorInput(object __instance,ref UnityEngine.Vector2 __result) { if(!Block(__instance)) return true; __result=UnityEngine.Vector2.zero; return false; }
        public static bool InstallIsolation()
        {
            if(isolated) return true;
            try {
                if(handler==null) foreach(var a in AppDomain.CurrentDomain.GetAssemblies()) { handler=a.GetType("InputHandler"); if(handler!=null) break; }
                var instance=handler?.GetField("Instance",All)?.GetValue(null);
                var actions=handler?.GetField("inputActions",All)?.GetValue(instance);
                if(actions==null) return false;
                var harmony=new HarmonyLib.Harmony("lily.spirit-menu-input");
                foreach(var field in actions.GetType().GetFields(BindingFlags.Public|BindingFlags.Instance)) {
                    var control=field.GetValue(actions); if(control==null || !(control.GetType().Namespace??"").StartsWith("InControl")) continue;
                    controls.Add(control);
                    foreach(var prop in control.GetType().GetProperties(BindingFlags.Public|BindingFlags.Instance)) {
                        if(prop.Name!="IsPressed" && prop.Name!="WasPressed" && prop.Name!="WasReleased" && prop.Name!="Value" && prop.Name!="X" && prop.Name!="Y" && prop.Name!="Vector") continue;
                        var getter=prop.GetGetMethod(); if(getter==null || patched.Contains(getter)) continue;
                        string prefix=prop.PropertyType==typeof(bool)?"BoolInput":prop.PropertyType==typeof(float)?"FloatInput":prop.PropertyType==typeof(UnityEngine.Vector2)?"VectorInput":null;
                        if(prefix==null) continue;
                        harmony.Patch(getter,prefix:new HarmonyLib.HarmonyMethod(typeof(SpiritInput).GetMethod(prefix,All)));
                        patched.Add(getter);
                    }
                }
                isolated=controls.Count>0 && patched.Count>0;
                ModLog.Info("Spirit menu input isolation: controls="+controls.Count+" getters="+patched.Count);
                return isolated;
            } catch(Exception e) { ModLog.Error("Spirit input isolation: "+e); return false; }
        }
        const BindingFlags All=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        static string attackLabel="攻击";
        static float nextLabelRefresh;
        public static string AttackBindingLabel()
        {
            if(UnityEngine.Time.unscaledTime<nextLabelRefresh)return attackLabel;
            nextLabelRefresh=UnityEngine.Time.unscaledTime+1f;
            try
            {
                if(handler==null)foreach(var a in AppDomain.CurrentDomain.GetAssemblies())
                {handler=a.GetType("InputHandler");if(handler!=null)break;}
                var instance=handler?.GetField("Instance",All)?.GetValue(null);
                var actions=handler?.GetField("inputActions",All)?.GetValue(instance);
                var action=actions?.GetType().GetField("attack",All)?.GetValue(actions);
                var bindings=action?.GetType().GetProperty("Bindings",All)?.GetValue(action,null) as System.Collections.IEnumerable;
                if(bindings!=null)foreach(var binding in bindings)
                {
                    if(binding==null || binding.GetType().Name!="KeyBindingSource")continue;
                    var name=binding.GetType().GetProperty("Name",All)?.GetValue(binding,null) as string;
                    if(!string.IsNullOrEmpty(name)) {attackLabel=name;return attackLabel;}
                }
            }
            catch { /* A missing host label never changes input admission. */ }
            return attackLabel;
        }
        public static bool Read(string name,bool pressed=true)
        {
            bool previous=menuRead; menuRead=true;
            try
            {
                if(handler==null) foreach(var a in AppDomain.CurrentDomain.GetAssemblies())
                { handler=a.GetType("InputHandler"); if(handler!=null) break; }
                var instance=handler?.GetField("Instance",All)?.GetValue(null);
                var actions=handler?.GetField("inputActions",All)?.GetValue(instance);
                var action=actions?.GetType().GetField(name,All)?.GetValue(actions);
                return action!=null && (bool)action.GetType().GetProperty(pressed?"WasPressed":"IsPressed").GetValue(action,null);
            }
            catch { return false; }
            finally { menuRead=previous; }
        }
    }
}
