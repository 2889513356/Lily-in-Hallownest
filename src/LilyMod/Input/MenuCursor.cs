using HarmonyLib;
using UnityEngine;

namespace LilyMod
{
    [DefaultExecutionOrder(12000)]
    internal sealed class MenuCursor : MonoBehaviour
    {
        static MenuCursor instance;
        static readonly System.Reflection.MethodInfo setCursorVisible =
            AccessTools.Method(typeof(InputHandler), "SetCursorVisible");
        Harmony hooks;
        bool owned;
        bool applying;
        bool previousVisible;
        CursorLockMode previousLock;

        internal static Vector3 MousePosition => Input.mousePosition;
        internal static bool LeftPressed => Input.GetMouseButtonDown(0);

        static bool Requested
        {
            get
            {
                var skills = SpiritMenu.Instance;
                if (skills != null && skills.isActiveAndEnabled && skills.Open) return true;
                var rest = LilyRestMenu.Instance;
                return rest != null && rest.isActiveAndEnabled && rest.WantsCursor;
            }
        }

        void Awake()
        {
            instance = this;
            hooks = new Harmony("lily.menu-cursor");
            hooks.Patch(setCursorVisible,
                prefix: new HarmonyMethod(typeof(MenuCursor), nameof(KeepMenuCursor)));
        }

        // The host can hide the cursor when its active input device changes.
        // Remember that request so leaving our menus restores the latest host state.
        static void KeepMenuCursor(ref bool __0)
        {
            var cursor = instance;
            if (cursor == null || cursor.applying || !cursor.owned) return;
            cursor.previousVisible = __0;
            cursor.previousLock = __0 ? CursorLockMode.None : CursorLockMode.Locked;
            if (Requested) __0 = true;
        }

        void LateUpdate() => Refresh();

        void Refresh()
        {
            if (!Requested)
            {
                Release();
                return;
            }
            if (!owned)
            {
                previousVisible = Cursor.visible;
                previousLock = Cursor.lockState;
                owned = true;
            }
            if (!Cursor.visible || Cursor.lockState != CursorLockMode.None) Apply(true, CursorLockMode.None);
        }

        void Apply(bool visible, CursorLockMode lockMode)
        {
            applying = true;
            try
            {
                if (InputHandler.Instance != null) setCursorVisible.Invoke(InputHandler.Instance, new object[] { visible });
                Cursor.lockState = lockMode;
                Cursor.visible = visible;
            }
            finally { applying = false; }
        }

        void Release()
        {
            if (!owned) return;
            owned = false;
            Apply(previousVisible, previousLock);
        }

        void OnApplicationFocus(bool focused)
        {
            if (focused) Refresh();
        }

        void OnDisable() => Release();

        void OnDestroy()
        {
            Release();
            hooks?.UnpatchSelf();
            if (instance == this) instance = null;
        }
    }
}
