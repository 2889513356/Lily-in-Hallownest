using System;
using UnityEngine;

namespace LilyMod
{
    public partial class SpiritMenu
    {
        SpiritRuntime runtime;
        // Read-only compatibility views for existing diagnostics. Runtime owns the components.
        internal SilvaCombat silva => runtime?.silva;
        internal GerrodCombat gerrod => runtime?.gerrod;
        internal EleineActor eleine => runtime?.eleine;
        internal GroaActor groa => runtime?.groa;
        internal ShadowActor shadow => runtime?.shadow;
        internal SiegridCombat siegrid => runtime?.siegrid;
        internal ArcherCombat archer => runtime?.archer;
        internal HeadlessCombat headless => runtime?.headless;
        internal SlimeCombat slime => runtime?.slime;
        internal GasCombat gas => runtime?.gas;
        internal RisingCombat rising => runtime?.rising;
        internal ShieldCombat shield => runtime?.shield;
        internal DogCombat dog => runtime?.dog;
        internal MimicCombat mimic => runtime?.mimic;
        internal WesternMerchantActor westernMerchant => runtime?.westernMerchant;

        internal static void SetWesternMerchantEnabled(bool enabled)
        {
            SpiritRuntime.WesternMerchantEnabled = enabled;
            if (!enabled)
            {
                if (Instance?.runtime != null)
                    Instance.runtime.ShutdownMerchant();
                else
                    WesternMerchantActor.Shutdown();
            }
        }

        void Pulse(int slot) => _hudPulse[slot] = Time.unscaledTime;
        public bool SpiritBusy => runtime != null && runtime.SpiritBusy;
        internal bool SpiritMoveLock => runtime != null && runtime.SpiritMoveLock;
        public bool IndependentBusy => runtime != null && runtime.IndependentBusy;
        public bool AnySpiritBusy => SpiritBusy || IndependentBusy;
        public bool SpiritHover => runtime != null && runtime.SpiritHover;

        public bool CanDispatch(int slot) => runtime != null && runtime.CanDispatch(slot);
        public bool IsInsertable(int slot) => runtime != null && runtime.IsInsertable(slot);
        internal bool CompanionSpiritBusy(string id) => runtime != null && runtime.CompanionSpiritBusy(id);
        internal bool SilvaEquipped(int slot) => runtime != null && runtime.SilvaEquipped(slot);
        internal bool KnightEquipped(int slot) => runtime != null && runtime.KnightEquipped(slot);
        internal bool SilvaPoseActive(LilyActor lily) => runtime != null && runtime.SilvaPoseActive(lily);
        internal void SyncSilvaPose(LilyActor lily) => runtime?.SyncSilvaPose(lily);
        internal bool SilvaPhysics(object hero) => runtime != null && runtime.SilvaPhysics(hero);
        internal void NotifySilvaAirReset(LilyActor lily, string source) => runtime?.NotifySilvaAirReset(lily, source);
        internal void CommitKnight(int slot) => runtime?.CommitKnight(slot);
        internal void CommitSilva(int slot) => runtime?.CommitSilva(slot);
        internal void PressSilva(int slot, LilyActor lily) => runtime?.PressSilva(slot, lily);
        public void CancelSpiritCast(bool includeIndependent = true) => runtime?.CancelCast(includeIndependent);
        public bool TryShadow() => runtime != null && runtime.TryShadow(RequestedSlot);
        public bool TryMimic() => runtime != null && runtime.TryMimic(RequestedSlot);
        public bool TryDog() => runtime != null && runtime.TryDog(RequestedSlot);
        public bool TryShield() => runtime != null && runtime.TryShield(RequestedSlot);
        public bool TryRising() => runtime != null && runtime.TryRising(RequestedSlot);
        public bool TryGas() => runtime != null && runtime.TryGas(RequestedSlot);
        public bool TrySlime() => runtime != null && runtime.TrySlime(RequestedSlot);
        public bool TryHeadless() => runtime != null && runtime.TryHeadless(RequestedSlot);
        public bool TryArcher() => runtime != null && runtime.TryArcher(RequestedSlot);
        public bool TrySiegrid() => runtime != null && runtime.TrySiegrid(RequestedSlot);
        public bool TryGroa() => runtime != null && runtime.TryGroa(RequestedSlot);
        public bool TryWesternMerchant() => runtime != null && runtime.TryWesternMerchant(RequestedSlot);
        public bool TryEleine() => runtime != null && runtime.TryEleine(RequestedSlot);
        public bool TryInsertable() => runtime != null && runtime.TryInsertable(RequestedSlot);
        void HeldEleine(int slot, bool held)
        {
            if (!held || SpiritBusy || Loadout.Get(Loadout.ActiveSet, slot) != "s5040")
                return;
            RequestedSlot = slot;
            try
            {
                TryEleine();
            }
            finally
            {
                RequestedSlot = 0;
            }
        }

        internal bool GerrodEquipped(int slot) => runtime != null && runtime.GerrodEquipped(slot);
        internal bool GerrodAllInputLocked => runtime != null && runtime.GerrodAllInputLocked;

        internal bool GerrodPoseActive(LilyActor lily) => runtime != null && runtime.GerrodPoseActive(lily);
        internal void SyncGerrodPose(LilyActor lily) => runtime?.SyncGerrodPose(lily);
        internal bool GerrodPhysics(object hero) => runtime != null && runtime.GerrodPhysics(hero);
        internal bool GerrodRequestedAirExhausted => runtime != null && runtime.GerrodRequestedAirExhausted;

        internal void NotifyGerrodAirReset(LilyActor lily, string source) => runtime?.NotifyGerrodAirReset(lily, source);
        internal void CancelGerrod() => runtime?.CancelGerrod();
        internal void PressGerrod(int slot, LilyActor lily) => runtime?.PressGerrod(slot, lily);
        internal void PressGerrod(int slot, LilyActor lily, bool forward, int facing) => runtime?.PressGerrod(slot, lily, forward, facing);
        void TickCombatInput(LilyActor lily)
        {
            // Insertable input must precede Knight recovery lock and bypass
            // HK DoAttack's melee cooldown. Never touch pending Knight strikes.
            bool pogoHeld = lily.SpiritAir && SpiritInput.Read("down", false);
            // Apply landing/cancellation before recording this frame's new press.
            lily.TickKnightCombat();
            // Handle Silva on the physical press, even when the native nail is cooling down.
            if (!pogoHeld && SpiritInput.Read("attack"))
                PressGerrod(0, lily);
            if (SpiritBindings.Read(0))
                PressGerrod(1, lily);
            if (SpiritBindings.Read(1))
                PressGerrod(2, lily);
            if (!pogoHeld && SpiritInput.Read("attack"))
                PressSilva(0, lily);
            if (SpiritBindings.Read(0))
                PressSilva(1, lily);
            if (SpiritBindings.Read(1))
                PressSilva(2, lily);
            PressedInsertable(0, !pogoHeld && SpiritInput.Read("attack"), pogoHeld);
            PressedInsertable(1, SpiritBindings.Read(0));
            PressedInsertable(2, SpiritBindings.Read(1));
            if (!pogoHeld && SpiritInput.Read("attack") && KnightEquipped(0))
                lily.QueueKnightPress(0);
            if (SpiritBindings.Read(0) && KnightEquipped(1))
                lily.QueueKnightPress(1);
            if (SpiritBindings.Read(1) && KnightEquipped(2))
                lily.QueueKnightPress(2);
            lily.TickKnightCombat();
            if (lily.ComboLocked)
                return;
            if (SpiritBindings.Read(2))
                SwitchSpiritSet(SpiritBusy);
            // 魔女单独的持续施法入口，不依赖HK近战按下沿和攻击冷却。
            HeldEleine(0, !pogoHeld && SpiritInput.Read("attack", false));
            HeldEleine(1, SpiritBindings.Read(0, false));
            HeldEleine(2, SpiritBindings.Read(1, false));
            if (SpiritBindings.Read(0))
                CastSlot(1);
            else if (SpiritBindings.Read(1))
                CastSlot(2);
        }

        void PressedInsertable(int slot, bool pressed, bool downward = false)
        {
            bool insertable = IsInsertable(slot);
            if (!pressed || !insertable)
                return;
            // Mark BEFORE dispatch so failed casts (cooldown / no charge /
            // blocked destination) also leave Lily's melee recovery untouched.
            if (IndependentAttackGate.ShouldMark(insertable, pressed, slot, downward))
                IndependentAttackGate.Mark(Time.frameCount);
            int previous = RequestedSlot;
            RequestedSlot = slot;
            try
            {
                TryInsertable();
            }
            finally
            {
                RequestedSlot = previous;
            }
        }

        void CastSlot(int slot)
        {
            // Shadow was already handled independently above, including failed casts.
            if (IsInsertable(slot) || SilvaEquipped(slot) || GerrodEquipped(slot) || KnightEquipped(slot))
                return;
            if (!Loadout.CanCast(slot, Time.time))
                return;
            var hero = HeroAccess.GetHeroInstance() as Component;
            if (hero == null)
                return;
            // 走游戏本身DoAttack的合法性检查，再由现有延迟出伤害链执行。
            var method = hero.GetType().GetMethod("DoAttack", Flags, null, Type.EmptyTypes, null);
            if (method == null)
            {
                _message = "当前游戏版本缺少技能施放入口。";
                return;
            }

            RequestedSlot = slot;
            try
            {
                method.Invoke(hero, null);
            }
            catch (Exception e)
            {
                ModLog.Warn("Spirit cast: " + e.Message);
            }
            finally
            {
                RequestedSlot = 0;
            }
        }

        public bool AcceptAttack(string direction)
        {
            if (Open)
                return false;
            if (direction == "downward")
                return true; // 保留地图通行所需下劈反弹
            // Off-hand spirits are dispatched only by PressedInsertable; the
            // melee entry must never spend their charges or cooldown twice.
            if (IsInsertable(RequestedSlot) || GerrodEquipped(RequestedSlot))
                return false;
            if (!CanDispatch(RequestedSlot))
                return false;
            bool committed = Loadout.CommitCast(RequestedSlot, Time.time);
            if (committed)
                _hudPulse[RequestedSlot] = Time.unscaledTime;
            return committed;
        }

        internal static bool SlotHeld(int slot) => slot == 0 ? SpiritInput.Read("attack", false) : SpiritBindings.Read(slot - 1, false);
    }
}
