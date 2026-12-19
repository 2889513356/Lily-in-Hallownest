using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilyMod
{
    // Executes skills and owns their components. UI and native hooks use the menu facade.
    internal sealed partial class SpiritRuntime
    {
        readonly GameObject gameObject;
        readonly Func<bool> menuOpen;
        readonly Action<int> pulse;
        readonly Action save;
        readonly Dictionary<string, Func<int, bool>> insertableCasts;
        internal readonly SpiritLoadout Loadout;
        internal static bool WesternMerchantEnabled = true;
        bool Open => menuOpen();

        internal SilvaCombat silva;
        internal GerrodCombat gerrod;
        internal EleineActor eleine;
        internal GroaActor groa;
        internal ShadowActor shadow;
        internal SiegridCombat siegrid;
        internal ArcherCombat archer;
        internal HeadlessCombat headless;
        internal SlimeCombat slime;
        internal GasCombat gas;
        internal RisingCombat rising;
        internal ShieldCombat shield;
        internal DogCombat dog;
        internal MimicCombat mimic;
        internal WesternMerchantActor westernMerchant;
        internal SpiritRuntime(GameObject gameObject, SpiritLoadout loadout, Func<bool> menuOpen, Action<int> pulse, Action save)
        {
            this.gameObject = gameObject ?? throw new ArgumentNullException(nameof(gameObject));
            Loadout = loadout ?? throw new ArgumentNullException(nameof(loadout));
            this.menuOpen = menuOpen ?? throw new ArgumentNullException(nameof(menuOpen));
            this.pulse = pulse ?? throw new ArgumentNullException(nameof(pulse));
            this.save = save ?? throw new ArgumentNullException(nameof(save));
            insertableCasts = new Dictionary<string, Func<int, bool>>(StringComparer.Ordinal)
            {
                [MimicData.Id] = TryMimic,
                [DogData.Id] = TryDog,
                [ShieldData.Id] = TryShield,
                [RisingData.Id] = TryRising,
                [GasData.Id] = TryGas,
                [SlimeData.Id] = TrySlime,
                [HeadlessData.Id] = TryHeadless,
                [ArcherData.Id] = TryArcher,
                [SiegridData.Id] = TrySiegrid,
                [ShadowData.Id] = TryShadow,
                [GroaData.Id] = TryGroa,
                [WesternMerchantData.Id] = TryWesternMerchant
            };
        }

        internal void Initialize()
        {
            // Preserve accepted initialization/preload order so the first cast stays smooth.
            foreach (var registration in SpiritCatalog.Entries)
            {
                Loadout.Register(registration.Definition);
                switch (registration.Definition.Id)
                {
                    case SilvaData.SpiritId:
                        silva = gameObject.AddComponent<SilvaCombat>();
                        silva.Warm();
                        break;
                    case GerrodData.Id:
                        gerrod = gameObject.AddComponent<GerrodCombat>();
                        gerrod.Warm();
                        break;
                    case SiegridData.Id:
                        siegrid = gameObject.AddComponent<SiegridCombat>();
                        siegrid.Warm();
                        break;
                    case ArcherData.Id:
                        archer = gameObject.AddComponent<ArcherCombat>();
                        archer.Warm();
                        break;
                    case HeadlessData.Id:
                        headless = gameObject.AddComponent<HeadlessCombat>();
                        headless.Warm();
                        break;
                    case SlimeData.Id:
                        slime = gameObject.AddComponent<SlimeCombat>();
                        slime.Warm();
                        break;
                    case GasData.Id:
                        gas = gameObject.AddComponent<GasCombat>();
                        gas.Warm();
                        break;
                    case RisingData.Id:
                        rising = gameObject.AddComponent<RisingCombat>();
                        rising.WarmRise();
                        break;
                    case ShieldData.Id:
                        shield = gameObject.AddComponent<ShieldCombat>();
                        shield.Warm();
                        break;
                    case DogData.Id:
                        dog = gameObject.AddComponent<DogCombat>();
                        dog.Warm();
                        break;
                    case MimicData.Id:
                        mimic = gameObject.AddComponent<MimicCombat>();
                        mimic.Warm();
                        break;
                }
            }

            shadow = gameObject.AddComponent<ShadowActor>();
            groa = GroaActor.Create(gameObject);
            Loadout.Equip(0, 0, "s5000", true);
        }

        void Save() => save();
        internal bool SilvaEquipped(int slot) => Loadout.Get(Loadout.ActiveSet, slot) == SilvaData.SpiritId;
        internal bool KnightEquipped(int slot) => LilyPlugin.UseKnight && Loadout.Get(Loadout.ActiveSet, slot) == "s5000";
        internal bool IsInsertable(int slot) => Loadout.Find(Loadout.Get(Loadout.ActiveSet, slot))?.CastKind == SpiritCastKind.Insertable;
        internal bool SilvaPoseActive(LilyActor lily) => silva != null && silva.HasPose(lily);
        internal void SyncSilvaPose(LilyActor lily)
        {
            if (SilvaPoseActive(lily))
                silva.SampleLily();
        }

        internal bool SilvaPhysics(object hero) => (RisingCombat.Current != null && RisingCombat.Current.ApplyPhysics(hero)) || (silva != null && silva.ApplyPhysics(hero));
        internal void CommitKnight(int slot)
        {
            CancelGerrod();
            if (Loadout.CommitCast(slot, Time.time))
                pulse(slot);
        }

        internal bool SpiritHover => eleine != null && eleine.Hover;
        internal bool SpiritBusy => (mimic != null && mimic.LocksLily) || (rising != null && rising.LocksLily) || (headless != null && headless.Busy) || (eleine != null && eleine.Busy) || (silva != null && silva.AttackLocked) || (gerrod != null && gerrod.AttackLocked);
        internal bool SpiritMoveLock => (mimic != null && mimic.LocksLily) || (rising != null && rising.LocksLily) || (headless != null && headless.Busy) || (eleine != null && eleine.Busy) || (silva != null && silva.MoveLocked) || (gerrod != null && gerrod.MoveLocked);
        internal bool IndependentBusy => (rising != null && rising.Busy && !rising.LocksLily) || (mimic != null && mimic.Busy && !mimic.LocksLily) || (dog != null && dog.Busy) || (shield != null && shield.Busy) || (gas != null && gas.Busy) || (slime != null && slime.Busy) || (archer != null && archer.Busy) || (siegrid != null && siegrid.Busy) || (groa != null && groa.Busy) || (shadow != null && shadow.Busy) || (westernMerchant != null && westernMerchant.Busy);

        internal bool TryInsertable(int slot)
        {
            if (!IsInsertable(slot) || !CanDispatch(slot))
                return false;
            string id = Loadout.Get(Loadout.ActiveSet, slot);
            return insertableCasts.TryGetValue(id, out var cast) && cast(slot);
        }

        internal void ShutdownMerchant()
        {
            WesternMerchantActor.Shutdown();
            westernMerchant = null;
        }

        internal void StopSessionCommands()
        {
            mimic?.CancelCast();
            dog?.CancelCast();
            shield?.CancelCast();
            rising?.CancelCast();
            gas?.CancelCast();
            slime?.CancelCast();
            headless?.CancelCast();
            archer?.CancelCast();
            siegrid?.CancelCast();
        }

        internal void RecallSet(int set)
        {
            for (int slot = 0; slot < SpiritLoadout.SlotCount; slot++)
                if (Loadout.Get(set, slot) == WesternMerchantData.Id)
                {
                    westernMerchant?.RequestSoftDisappear("switch-set");
                    break;
                }

            for (int slot = 0; slot < SpiritLoadout.SlotCount; slot++)
                if (Loadout.Get(set, slot) == DogData.Id)
                {
                    dog?.RequestSoftDisappear("switch-set");
                    break;
                }
        }

        internal void EquipmentChanged(int set, string previous, string next)
        {
            if (set != Loadout.ActiveSet || previous == next)
                return;
            if (previous == DogData.Id)
                dog?.CancelCast();
            if (previous == WesternMerchantData.Id)
                westernMerchant?.CancelCast();
        }

        public bool TryShadow(int slot)
        {
            var lily = LilyActor.Instance;
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != ShadowData.Id)
                return false;
            if (shadow == null)
                shadow = gameObject.AddComponent<ShadowActor>();
            // Host adaptation: front-facing visible targets within 12 HK units.
            var target = ShadowActor.SelectTarget(lily.transform.position, new Vector2(lily.SpiritFacing, 0), 12f);
            float direction = lily.SpiritFacing;
            if (target != null && !ShadowActor.TryTargetFacing(target, out direction))
                direction = ShadowMotion.FallbackTargetFacing(lily.transform.position.x, target.bounds.center.x, lily.SpiritFacing);
            if (PlayerData.instance == null)
                return false;
            if (!shadow.Cast(lily, target, direction, .004f, SpiritDamage.Shadow()))
                return false;
            // A detached executioner cast intentionally breaks the Knight chain,
            // but must not give Lily recovery, cooldown or a movement lock.
            if (lily != null)
                lily.BreakKnightComboFrom(false, true);
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        internal bool CompanionSpiritBusy(string id)
        {
            switch (id)
            {
                case "s5000":
                    var lily = LilyActor.Instance;
                    return lily != null && (lily.AttackWindowActive || lily.ComboLocked);
                case "s5040":
                    return eleine != null && eleine.Busy;
                case GroaData.Id:
                    return groa != null && groa.Busy;
                case ShadowData.Id:
                    return shadow != null && shadow.Busy;
                case SilvaData.SpiritId:
                    return silva != null && silva.AttackLocked;
                case GerrodData.Id:
                    return gerrod != null && gerrod.Current != null;
                case SiegridData.Id:
                    return siegrid != null && siegrid.Busy;
                case ArcherData.Id:
                    return archer != null && archer.Busy;
                case HeadlessData.Id:
                    return headless != null && headless.Busy;
                case SlimeData.Id:
                    return slime != null && slime.Busy;
                case GasData.Id:
                    return gas != null && gas.Busy;
                case RisingData.Id:
                    return rising != null && rising.Busy;
                case ShieldData.Id:
                    return shield != null && shield.Busy;
                case DogData.Id:
                    return dog != null && dog.Busy;
                case MimicData.Id:
                    return mimic != null && mimic.Busy;
                case WesternMerchantData.Id:
                    return westernMerchant != null && westernMerchant.Busy;
                default:
                    return false;
            }
        }

        public bool CanDispatch(int slot)
        {
            if (mimic != null && mimic.LocksLily)
                return false;
            if (Loadout.Get(Loadout.ActiveSet, slot) == MimicData.Id && ((mimic != null && mimic.Busy) || SpiritBusy))
                return false;
            if (rising != null && rising.LocksLily)
                return false;
            if (Loadout.Get(Loadout.ActiveSet, slot) == RisingData.Id && SpiritBusy)
                return false;
            if (headless != null && headless.Busy)
                return false;
            if (Loadout.Get(Loadout.ActiveSet, slot) == HeadlessData.Id && SpiritBusy)
                return false;
            var lily = LilyActor.Instance;
            var definition = Loadout.Find(Loadout.Get(Loadout.ActiveSet, slot));
            if (definition != null && definition.Id == WesternMerchantData.Id && !WesternMerchantEnabled)
                return false;
            bool canCast = definition != null && (definition.Id == DogData.Id ? Loadout.CanToggleSummon(slot, Time.time, dog != null && dog.Busy) : definition.Id == WesternMerchantData.Id ? Loadout.CanToggleSummon(slot, Time.time, westernMerchant != null && westernMerchant.Busy) : Loadout.CanCast(slot, Time.time));
            if (Open || lily == null || !lily.isActiveAndEnabled || lily.AtRest || lily.PoundActive || lily.SpiritUnavailable || Time.timeScale <= 0f || !canCast)
                return false;
            // A detached summon is not "another skill occupying the slot": its
            // 1.1s presentation and 1.2s cooldown must not eat Knight attacks.
            bool otherBusy = SpiritCastPolicy.OtherBusy(SpiritBusy, IndependentBusy, lily.ComboLocked, lily.ExclusiveAttackLocked, definition.Id == "s5000");
            return SpiritCastPolicy.Allows(definition.CastKind, otherBusy);
        }

        public void CancelCast(bool includeIndependent = true)
        {
            if (includeIndependent || (mimic != null && mimic.LocksLily))
                mimic?.CancelCast();
            if (includeIndependent || (rising != null && rising.LocksLily))
                rising?.CancelCast();
            headless?.CancelCast();
            CancelGerrod();
            if (eleine != null)
                eleine.CancelCast();
            if (silva != null)
                silva.CancelCast();
            if (includeIndependent)
            {
                dog?.CancelCast();
                shield?.CancelCast();
                gas?.CancelCast();
                slime?.CancelCast();
                archer?.CancelCast();
                siegrid?.CancelCast();
                if (groa != null)
                    groa.CancelCast();
                if (shadow != null)
                    shadow.CancelCast();
                if (westernMerchant != null)
                    westernMerchant.CancelCast();
            }
        }

        public bool TryMimic(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != MimicData.Id)
                return false;
            if (mimic == null)
                mimic = gameObject.AddComponent<MimicCombat>();
            if (!mimic.Cast(LilyActor.Instance))
                return false;
            LilyActor.Instance.CancelKnightCombat();
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryDog(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != DogData.Id)
                return false;
            if (dog == null)
                dog = gameObject.AddComponent<DogCombat>();
            dog.BindAttackBudget(() => Loadout.Remaining(DogData.Id), ConsumeDogAttack);
            bool wasSummoned = dog.Busy;
            if (!dog.Toggle(LilyActor.Instance))
                return false;
            Loadout.CommitSummonToggle(slot, Time.time, wasSummoned);
            pulse(slot);
            Save();
            return true;
        }

        void ConsumeDogAttack()
        {
            if (Loadout.ConsumeUse(DogData.Id))
                Save();
        }

        public bool TryShield(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != ShieldData.Id)
                return false;
            if (shield == null)
                shield = gameObject.AddComponent<ShieldCombat>();
            if (!shield.Cast(LilyActor.Instance))
                return false;
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryRising(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != RisingData.Id)
                return false;
            if (rising == null)
                rising = gameObject.AddComponent<RisingCombat>();
            if (!rising.Cast(LilyActor.Instance))
                return false;
            LilyActor.Instance.CancelKnightCombat();
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryGas(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != GasData.Id)
                return false;
            if (gas == null)
                gas = gameObject.AddComponent<GasCombat>();
            if (!gas.Cast(LilyActor.Instance))
                return false;
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TrySlime(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != SlimeData.Id)
                return false;
            if (slime == null)
                slime = gameObject.AddComponent<SlimeCombat>();
            if (!slime.Cast(LilyActor.Instance))
                return false;
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryHeadless(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != HeadlessData.Id)
                return false;
            if (headless == null)
                headless = gameObject.AddComponent<HeadlessCombat>();
            if (!headless.Cast(LilyActor.Instance))
                return false;
            LilyActor.Instance.CancelKnightCombat();
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryArcher(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != ArcherData.Id)
                return false;
            if (archer == null)
                archer = gameObject.AddComponent<ArcherCombat>();
            if (!archer.Cast(LilyActor.Instance))
                return false;
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TrySiegrid(int slot)
        {
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != SiegridData.Id)
                return false;
            if (siegrid == null)
                siegrid = gameObject.AddComponent<SiegridCombat>();
            if (!siegrid.Cast(LilyActor.Instance))
                return false;
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryGroa(int slot)
        {
            var lily = LilyActor.Instance;
            if (!CanDispatch(slot))
                return false;
            if (Loadout.Get(Loadout.ActiveSet, slot) != GroaData.Id)
                return false;
            if (groa == null)
                groa = GroaActor.Create(gameObject);
            // EL live summon: both renderer roots coincide. Keep the source
            // 1.2/1.196 skeleton ratio; damage is the separate HK conversion.
            var anchor = lily.SpiritSkeletonOrigin;
            if (!groa.Cast(lily, 6, GroaData.SkeletonScaleForLily(lily.SpiritSkeletonUnit), anchor, SpiritDamage.LevelSixPower))
                return false;
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        public bool TryWesternMerchant(int slot)
        {
            var lily = LilyActor.Instance;
            if (!CanDispatch(slot) || Loadout.Get(Loadout.ActiveSet, slot) != WesternMerchantData.Id)
                return false;
            if (westernMerchant == null)
                westernMerchant = WesternMerchantActor.Create(gameObject);
            westernMerchant.BindAttackBudget(() => Loadout.Remaining(WesternMerchantData.Id), ConsumeWesternMerchantAttack);
            bool wasSummoned = westernMerchant.Busy;
            if (!westernMerchant.Summon(lily, WesternMerchantData.DefaultSkillLevel))
                return false;
            Loadout.CommitSummonToggle(slot, Time.time, wasSummoned);
            pulse(slot);
            Save();
            return true;
        }

        void ConsumeWesternMerchantAttack()
        {
            if (Loadout.ConsumeUse(WesternMerchantData.Id))
                Save();
        }

        public bool TryEleine(int slot)
        {
            var lily = LilyActor.Instance;
            if (!CanDispatch(slot))
                return false;
            if (eleine == null)
                eleine = EleineActor.Create(gameObject);
            if (!eleine.Cast(lily))
                return false;
            CancelGerrod();
            lily.CancelKnightCombat();
            Loadout.CommitCast(slot, Time.time);
            pulse(slot);
            Save();
            return true;
        }

        internal void NotifySilvaAirReset(LilyActor lily, string sourceAction)
        {
            if (silva != null && silva.ResetAirborneBudget(lily, sourceAction))
                ModLog.Info("Silva air budget reset by " + sourceAction);
        }

        internal void PressSilva(int slot, LilyActor lily)
        {
            if (!SilvaEquipped(slot) || silva == null)
                return;
            if (CanDispatch(slot))
            {
                if (silva.Begin(lily, slot))
                {
                    lily.CancelKnightCombat();
                    CommitSilva(slot);
                }
            }
            else if (!Open && lily != null && !lily.SpiritUnavailable && !lily.AtRest && !lily.PoundActive)
                silva.Buffer(slot);
        }

        internal void CommitSilva(int slot)
        {
            CancelGerrod();
            if (Loadout.CommitCast(slot, Time.time))
                pulse(slot);
        }
    }
}
