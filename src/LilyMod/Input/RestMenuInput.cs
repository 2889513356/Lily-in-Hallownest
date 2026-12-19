using UnityEngine;
using InControl;

namespace LilyMod
{
    // Use the same platform resolver as HollowKnightInputModule, including the
    // rebound jump/attack/cast controls and regional controller accept/reject rules.
    internal static class RestMenuInput
    {
        internal const int None=0,Submit=1,Cancel=2;
        internal static int Read()
        {
            if(InputHandler.Instance==null||Platform.Current==null)return None;
            bool attack=SpiritInput.Read("attack"),cast=SpiritInput.Read("cast");
            int action=(int)Platform.Current.GetMenuAction(SpiritInput.Read("menuSubmit"),SpiritInput.Read("menuCancel"),SpiritInput.Read("jump"),attack,cast);
            // Native menus do not turn a left-click bound to attack/cast into Back.
            if(action==Cancel&&(attack||cast))
            {
                var controls=InputHandler.Instance.inputActions;
                var cancel=attack?controls.attack:controls.cast;
                if(cancel.FindBinding(new MouseBindingSource((Mouse)1))!=null)return None;
            }
            return action;
        }
        internal static PlayerAction PromptAction(bool submit)
        {
            var handler=InputHandler.Instance;if(handler==null||handler.inputActions==null||Platform.Current==null)return null;
            var controls=handler.inputActions;
            if(Platform.Current.IsControllerImplicit)return submit?controls.menuSubmit:controls.menuCancel;
            if(!submit)return controls.attack;
            return (int)Platform.Current.GetMenuAction(false,false,true,false,false)==Submit?controls.jump:controls.cast;
        }
        internal static KeyCode HideKey
        {
            get
            {
                var h=InputHandler.Instance;var a=h!=null?h.inputActions:null;
                if(a!=null)foreach(var action in new[]{a.menuSubmit,a.menuCancel,a.jump,a.attack,a.cast})
                    foreach(var binding in action.Bindings)
                        if(binding is KeyBindingSource key)
                            for(int i=0;i<key.Control.IncludeCount;i++)if(key.Control.GetInclude(i)==Key.C)return KeyCode.F8;
                return KeyCode.C;
            }
        }
    }
}
