// Rest-menu interaction and session coordination. Combat and persistence use dedicated modules.
using System;
using System.IO;
using System.Reflection;
using UnityEngine;

namespace LilyMod
{
    [DefaultExecutionOrder(-10000)]
    public partial class SpiritMenu : MonoBehaviour
    {
        public static SpiritMenu Instance;
        readonly SpiritArt art = new SpiritArt();
        SkillPage skillPage;
        RestMenuAudio skillAudio;
        int skillFocus = 6, skillSelection;
        bool skillPlacing;
        Vector3 skillMouse;
        public readonly SpiritLoadout Loadout = new SpiritLoadout();
        public bool Open { get; private set; }
        public int RequestedSlot { get; private set; }

        int _profile = -1, _selectedSet, _selectedSlot;
        int _focus, _heldDirection, _spiritIndex;
        float _repeatAt;
        bool _choosingSpirit;
        // The detail panel follows the focused equipment slot until the player
        // enters the spirit list. A remembered list cursor is not the equipped spirit.
        internal string DescriptionSpiritId => skillPage != null && (skillPlacing || skillFocus >= 6) ? skillPage.Catalog[skillPlacing ? skillSelection : Mathf.Clamp(skillFocus - 6, 0, skillPage.Catalog.Length - 1)].Id : Loadout.Get(_selectedSet, _selectedSlot);

        void OpenSkillPage()
        {
            if (skillPage == null)
                skillPage = new SkillPage(transform);
            if (skillAudio == null)
                skillAudio = new RestMenuAudio(gameObject);
            skillPlacing = false;
            skillSelection = Mathf.Max(0, skillPage.IndexOf(Loadout.Get(Loadout.ActiveSet, 0)));
            skillFocus = 6 + skillSelection;
            _selectedSet = Loadout.ActiveSet;
            _selectedSlot = 0;
            _heldDirection = 0;
            skillMouse = MenuCursor.MousePosition;
            tabFocus = false;
            selectedTab = 1;
            skillPage.Show(true);
        }

        internal void FocusSkill(int focus)
        {
            if (skillPage == null)
                return;
            focus = Mathf.Clamp(focus, 0, skillPlacing ? 5 : 5 + skillPage.Catalog.Length);
            if (focus == skillFocus)
                return;
            skillFocus = focus;
            skillAudio?.Play(0);
            if (focus < 6)
            {
                _selectedSet = focus / 3;
                _selectedSlot = focus % 3;
                _focus = focus;
                _choosingSpirit = false;
            }
            else
            {
                _spiritIndex = focus - 6;
                _choosingSpirit = true;
            }
        }

        void ConfirmSkill()
        {
            if (skillPage == null)
                return;
            if (skillPlacing)
            {
                string id = skillPage.Catalog[skillSelection].Id;
                if (EquipSpirit(skillFocus / 3, skillFocus % 3, id, LilyActor.Instance.AtRest))
                {
                    skillAudio?.Play(1);
                    skillPlacing = false;
                    FocusSkill(6 + skillSelection);
                }

                return;
            }

            if (skillFocus < 6)
            {
                skillSelection = Mathf.Max(0, skillPage.IndexOf(Loadout.Get(skillFocus / 3, skillFocus % 3)));
                FocusSkill(6 + skillSelection);
                return;
            }

            skillSelection = skillFocus - 6;
            if (Loadout.Find(skillPage.Catalog[skillSelection].Id) == null)
            {
                skillPage.Feedback("仅供查看，无法装备");
                skillAudio?.Play(2);
                return;
            }

            skillPlacing = true;
            skillAudio?.Play(1);
            FocusSkill(_selectedSet * 3 + _selectedSlot);
        }

        void Navigate()
        {
            if (NavigateTabs())
                return;
            int direction = SpiritInput.Read("left", false) ? 1 : SpiritInput.Read("right", false) ? 2 : SpiritInput.Read("up", false) ? 3 : SpiritInput.Read("down", false) ? 4 : 0;
            if (direction == 0)
                _heldDirection = 0;
            else if (direction != _heldDirection || Time.unscaledTime >= _repeatAt)
            {
                bool first = direction != _heldDirection;
                _heldDirection = direction;
                _repeatAt = Time.unscaledTime + (first ? .30f : .10f);
                int next = skillFocus;
                if (skillFocus < 6)
                {
                    if (direction == 3 && !skillPlacing)
                    {
                        tabFocus = true;
                        selectedTab = 1;
                        return;
                    }

                    if (direction == 1)
                        next = Mathf.Max(0, next - 1);
                    if (direction == 2)
                        next = Mathf.Min(5, next + 1);
                    if (direction == 4 && !skillPlacing)
                        next = 6 + Mathf.Min(skillSelection, skillPage.Catalog.Length - 1);
                }
                else
                {
                    int index = skillFocus - 6;
                    if (direction == 1)
                        index = Mathf.Max(0, index - 1);
                    if (direction == 2)
                        index = Mathf.Min(skillPage.Catalog.Length - 1, index + 1);
                    if (direction == 3)
                    {
                        if (index < 7)
                        {
                            next = _selectedSet * 3 + _selectedSlot;
                            FocusSkill(next);
                            return;
                        }

                        index -= 7;
                    }

                    if (direction == 4 && (index / 7 + 1) * 7 < skillPage.Catalog.Length)
                        index = Mathf.Min(skillPage.Catalog.Length - 1, index + 7);
                    next = 6 + index;
                }

                FocusSkill(next);
            }

            int action = RestMenuInput.Read();
            if (action == RestMenuInput.Cancel)
            {
                skillAudio?.Play(2);
                if (skillPlacing)
                {
                    skillPlacing = false;
                    FocusSkill(6 + skillSelection);
                }
                else
                    RequestClose();
                return;
            }

            if (action == RestMenuInput.Submit)
            {
                ConfirmSkill();
                return;
            }

            if (Input.GetKeyDown(KeyCode.Delete) && skillFocus < 6 && !skillPlacing)
            {
                EquipSpirit(skillFocus / 3, skillFocus % 3, null, LilyActor.Instance.AtRest);
                skillAudio?.Play(1);
            }

            if (SpiritBindings.Read(2))
            {
                SwitchSpiritSet(false);
                skillPage.Feedback("当前技能组 " + (Loadout.ActiveSet + 1));
            }

            Vector3 mouse = MenuCursor.MousePosition;
            int hit = skillPage.Hit(mouse);
            if ((mouse - skillMouse).sqrMagnitude > 1)
            {
                if (hit >= 0 && (!skillPlacing || hit < 6))
                    FocusSkill(hit);
                skillMouse = mouse;
            }

            if (MenuCursor.LeftPressed && hit >= 0 && (!skillPlacing || hit < 6))
            {
                FocusSkill(hit);
                ConfirmSkill();
            }
        }

        internal bool SwitchSpiritSet(bool busy)
        {
            int previous = Loadout.ActiveSet;
            if (!Loadout.SwitchSet(busy))
                return false;
            runtime.RecallSet(previous);
            Save();
            return true;
        }

        internal bool EquipSpirit(int set, int slot, string id, bool atRest)
        {
            string previous = Loadout.Get(set, slot);
            if (!Loadout.Equip(set, slot, id, atRest))
                return false;
            runtime.EquipmentChanged(set, previous, id);
            Save();
            return true;
        }

        bool _wasRest, _saveBlocked;
        float _oldTimeScale;
        // WBP_MainMenu Show/Hide: RenderOpacity, 15000 ticks / 60000 Hz, cubic zero tangents.
        const float MenuFadeDuration = .25f;
        float _fadeStart, _fadeFrom;
        bool _closing;
        float MenuOpacity
        {
            get
            {
                float t = Mathf.Clamp01((Time.unscaledTime - _fadeStart) / MenuFadeDuration);
                float curve = t * t * (3f - 2f * t);
                return Mathf.Lerp(_fadeFrom, _closing ? 0f : 1f, curve);
            }
        }

        void RequestClose()
        {
            if (!Open || _closing)
                return;
            _fadeFrom = MenuOpacity;
            _fadeStart = Time.unscaledTime;
            _closing = true;
        }

        string _message = "";
        static readonly BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        string SavePath => Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "spirit-profile-" + _profile + ".xml");

        void Awake()
        {
            Instance = this;
            art.Init();
            gameObject.AddComponent<LilyRestMenu>();
            runtime = new SpiritRuntime(gameObject, Loadout, () => Open, Pulse, Save);
            runtime.Initialize();
        }

        void Update()
        {
            var manager = GameManager.instance;
            // A room transition only suspends/rebinds Crow. These host states
            // identify the title/session boundary even after Lily is gone.
            if (manager != null && (manager.gameState == GlobalEnums.GameState.MAIN_MENU || manager.IsMenuScene() || manager.IsTitleScreenScene()))
            {
                runtime.ShutdownMerchant();
                Close();
                _profile = -1;
                _wasRest = false;
                return;
            }

            var lily = LilyActor.Instance;
            if (lily == null)
            {
                Close();
                return;
            }

            int profile = Profile();
            if (profile != _profile)
                LoadProfile(profile);
            bool rest = lily.AtRest;
            if (rest && !_wasRest)
            {
                Loadout.RefillAtRest();
                Save();
            }

            _wasRest = rest;
            if (Open)
            {
                if (!rest)
                {
                    Close();
                    return;
                }

                if (NativePageActive)
                {
                    TickNativePage();
                    return;
                }

                if (_closing)
                {
                    if (Time.unscaledTime - _fadeStart >= MenuFadeDuration)
                        Close();
                    return;
                }

                if (Time.unscaledTime - _fadeStart < MenuFadeDuration)
                    return;
                Navigate();
                return;
            }

            if (Time.timeScale <= 0f || rest || SpiritBindings.Listening || (manager != null && manager.gameState != GlobalEnums.GameState.PLAYING))
                return;
            TickCombatInput(lily);
        }

        void Close()
        {
            if (!Open)
                return;
            AbortNativePage();
            Open = false;
            _closing = false;
            skillPage?.Show(false);
            if (Time.timeScale == 0f)
                Time.timeScale = _oldTimeScale;
        }

        internal bool OpenFromRestPoint()
        {
            if (Open || LilyActor.Instance == null || !LilyActor.Instance.AtRest || !SpiritInput.InstallIsolation())
                return false;
            _oldTimeScale = Time.timeScale;
            Open = true;
            Time.timeScale = 0f;
            _closing = false;
            _fadeFrom = 0f;
            _fadeStart = Time.unscaledTime;
            _selectedSet = Loadout.ActiveSet;
            _selectedSlot = 0;
            _focus = _selectedSet * 3;
            _choosingSpirit = false;
            _heldDirection = 0;
            OpenSkillPage();
            return true;
        }

        internal void SaveAtRestPoint()
        {
            Save();
        }

        void OnDisable()
        {
            runtime?.StopSessionCommands();
            CancelGerrod();
            Close();
            runtime?.ShutdownMerchant();
        }

        void OnDestroy()
        {
            runtime?.StopSessionCommands();
            CancelGerrod();
            Close();
            runtime?.ShutdownMerchant();
            art.Dispose();
            skillPage?.Dispose();
            skillAudio?.Dispose();
            if (Instance == this)
                Instance = null;
        }

        SpiritCooldownFrame HudCooldown(string id)
        {
            float now = Time.time, started = Loadout.LastCastAt(id);
            var definition = Loadout.Find(id);
            float duration = definition != null ? definition.Cooldown : 0f;
            float end = Loadout.CooldownReadyAt(id), left = Loadout.CooldownLeft(id, now);
            if (id == "s5040" && eleine != null && !float.IsInfinity(started) && eleine.HudRecoveryReadyAt > eleine.HudRecoveryStarted)
            {
                started = eleine.HudRecoveryStarted;
                end = eleine.HudRecoveryReadyAt;
                duration = end - started;
                left = Mathf.Max(0f, end - now);
            }

            var lily = LilyActor.Instance;
            if (id == "s5000" && lily != null && !float.IsInfinity(started) && lily.HudComboRecoveryDuration > 0f && started <= lily.HudComboRecoveryStarted + .001f)
            {
                started = lily.HudComboRecoveryStarted;
                duration = lily.HudComboRecoveryDuration;
                end = started + duration;
                left = lily.HudComboRecoveryLeft;
            }

            return SpiritCooldownHud.Sample(now, started, end, left, duration, Loadout.Remaining(id));
        }

        bool HudUnavailable(string id)
        {
            var lily = LilyActor.Instance;
            var d = Loadout.Find(id);
            if (lily == null || d == null || !lily.isActiveAndEnabled || lily.SpiritUnavailable)
                return true;
            if (id == "s5040" && eleine != null && eleine.HudAirExhausted)
                return true;
            if (id == SilvaData.SpiritId && silva != null && lily.SpiritAir && silva.AirExhausted)
                return true;
            if (id == GerrodData.Id && (lily.SpiritSummonSwimming || (lily.SpiritAir && GerrodRequestedAirExhausted)))
                return true;
            bool otherBusy = SpiritCastPolicy.OtherBusy(SpiritBusy, IndependentBusy, lily.ComboLocked, lily.ExclusiveAttackLocked, id == "s5000");
            return !SpiritCastPolicy.Allows(d.CastKind, otherBusy);
        }

        readonly int[] _hudUses = new int[]
        {
            int.MinValue,
            int.MinValue,
            int.MinValue
        };
        readonly float[] _hudPulse = new float[]
        {
            -10f,
            -10f,
            -10f
        };
        int _hudSet = -1, _hudPreviousSet = -1, _hudLastObservedSet = -1;
        float _hudSetAt;
        // SwitchSet has one 0..15000 tick timeline; PlayAnimToSlotB uses reverse playback.
        // The currently displayed group is animated as A, and the outgoing one as B.
        const float HudSwitchDuration = .25f;
        void DrawHudSet(int set, int slot, Rect rect, float alpha)
        {
            Color saved = GUI.color;
            try
            {
                GUI.color = new Color(saved.r, saved.g, saved.b, saved.a * alpha);
                string id = Loadout.Get(set, slot);
                if (id != null)
                {
                    int remaining = Loadout.Remaining(id);
                    float castAge = Mathf.Max(0f, Time.time - Loadout.LastCastAt(id));
                    art.CooldownSlot(id, rect, HudCooldown(id), HudUnavailable(id), castAge);
                    if (remaining < 0)
                        art.Image("t_setskill_count_infinity", new Rect(rect.center.x - 20, rect.yMax - 20, 40, 40), true);
                    else
                        art.HudCount(remaining.ToString(), new Rect(rect.center.x - 35, rect.yMax - 19, 70, 38), 30);
                }
                else
                    art.EmptyHudSlot(rect);
                string key = slot == 0 ? SpiritInput.AttackBindingLabel() : SpiritBindings.Label(slot - 1);
                art.KeyCap(key, new Rect(rect.x - 1, rect.y - 1, 23, 23));
            }
            finally
            {
                GUI.color = saved;
            }
        }

        void OnGUI()
        {
            if (LilyActor.Instance == null)
                return;
            if (!Open)
            {
                if (LilyRestMenu.InSessionStatic)
                    return;
                var previous = GUI.matrix;
                float hudScale = .8f * Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
                GUI.matrix = Matrix4x4.TRS(new Vector3(24 * hudScale, Screen.height - 164 * hudScale, 0), Quaternion.identity, new Vector3(hudScale, hudScale, 1));
                if (_hudSet != Loadout.ActiveSet)
                {
                    if (_hudSet >= 0)
                    {
                        _hudPreviousSet = _hudSet;
                        _hudLastObservedSet = Loadout.ActiveSet;
                        _hudSetAt = Time.unscaledTime;
                    }
                    else
                    {
                        _hudSetAt = -HudSwitchDuration;
                        _hudLastObservedSet = Loadout.ActiveSet;
                    }

                    _hudSet = Loadout.ActiveSet;
                }

                float switchAge = Time.unscaledTime - _hudSetAt;
                bool switching = _hudPreviousSet >= 0 && switchAge < HudSwitchDuration && !Open;
                if (!switching)
                    _hudPreviousSet = -1;
                Color hudColor = GUI.color;
                // Source-size coordinates: 88px slots, 38px spacing; MP frame 98x138.
                // Ultimate gameplay is not implemented: show an empty frame, never fake charge.
                art.UltimateEmpty(new Rect(0, 0, 98, 138));
                for (int pass = 0; pass < (switching ? 2 : 1); pass++)
                {
                    bool oldPass = switching && pass == 0;
                    int set = oldPass ? _hudPreviousSet : Loadout.ActiveSet;
                    float fade = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(switchAge / HudSwitchDuration));
                    float alpha = oldPass ? 1f - fade : switching ? fade : 1f;
                    float dy = oldPass ? -90f * fade : 0f;
                    for (int i = 0; i < 3; i++)
                        DrawHudSet(set, i, new Rect(106 + i * 126, 26 + dy, 88, 88), alpha);
                }

                if (switching)
                {
                    float keyScale = Mathf.Lerp(1.25f, 1f, Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(switchAge / HudSwitchDuration)));
                    GUIUtility.ScaleAroundPivot(new Vector2(keyScale, keyScale), new Vector2(495f, 61f));
                    art.Image(_hudLastObservedSet == 0 ? "t_set_switch_on" : "t_set_switch_off", new Rect(469, 45, 32, 32), true);
                    art.Image(_hudLastObservedSet == 1 ? "t_set_switch_on" : "t_set_switch_off", new Rect(493, 45, 32, 32), true);
                    art.KeyCap(SpiritBindings.Label(2), new Rect(483, 86, 28, 28));
                    GUI.matrix = previous;
                }
                else
                {
                    art.Image(Loadout.ActiveSet == 0 ? "t_set_switch_on" : "t_set_switch_off", new Rect(469, 45, 32, 32), true);
                    art.Image(Loadout.ActiveSet == 1 ? "t_set_switch_on" : "t_set_switch_off", new Rect(493, 45, 32, 32), true);
                    art.KeyCap(SpiritBindings.Label(2), new Rect(483, 86, 28, 28));
                }

                GUI.color = hudColor;
                GUI.matrix = previous;
                return;
            }
        }

        void LateUpdate()
        {
            if (Open && !NativePageActive && skillPage != null)
            {
                skillPage.Tick(this, skillFocus, skillPlacing, skillSelection, MenuOpacity);
                skillPage.TickTabs(selectedTab, tabFocus);
            }
        }

        string SlotName(int set, int slot)
        {
            var d = Loadout.Find(Loadout.Get(set, slot));
            return d == null ? "空槽" : d.Name;
        }
    }
}
