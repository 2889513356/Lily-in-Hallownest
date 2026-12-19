using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;

namespace LilyMod
{
    internal static class SpiritCatalog
    {
        internal static readonly ReadOnlyCollection<SpiritRegistration> Entries = Array.AsReadOnly(new[]
        {
            new SpiritRegistration(new SpiritDefinition("s5000", "黑骑士", true, -1, 0f)),
            new SpiritRegistration(new SpiritDefinition(SilvaData.SpiritId, SilvaData.DisplayName, true, -1, 0f)),
            new SpiritRegistration(new SpiritDefinition(GerrodData.Id, GerrodData.DisplayName, true, -1, 0f)),
            new SpiritRegistration(new SpiritDefinition("s5040", "黑色魔女伊莱恩", true, 70, 0f), save => save.EleineUses, (save, uses) => save.EleineUses = uses),
            new SpiritRegistration(new SpiritDefinition(GroaData.Id, "格罗亚", true, GroaData.MaxUses, GroaData.Cooldown, SpiritCastKind.Insertable), save => save.GroaUses, (save, uses) => save.GroaUses = uses),
            new SpiritRegistration(new SpiritDefinition(ShadowData.Id, "暗部处刑人", true, ShadowData.MaxUses, ShadowData.Cooldown, SpiritCastKind.Insertable), save => save.ShadowUses, (save, uses) => save.ShadowUses = uses),
            new SpiritRegistration(new SpiritDefinition(WesternMerchantData.Id, WesternMerchantData.DisplayName, true, WesternMerchantData.AttackCount, WesternMerchantData.Cooldown, SpiritCastKind.Insertable), save => save.WesternMerchantUses, (save, uses) => save.WesternMerchantUses = uses),
            new SpiritRegistration(new SpiritDefinition(SiegridData.Id, SiegridData.DisplayName, false, SiegridData.Uses, SiegridData.Cooldown, SpiritCastKind.Insertable), save => save.SiegridUses, (save, uses) => save.SiegridUses = uses),
            new SpiritRegistration(new SpiritDefinition(ArcherData.Id, ArcherData.Name, false, ArcherData.Uses, ArcherData.Cooldown, SpiritCastKind.Insertable), save => save.ArcherUses, (save, uses) => save.ArcherUses = uses),
            new SpiritRegistration(new SpiritDefinition(HeadlessData.Id, HeadlessData.Name, false, HeadlessData.Uses, HeadlessData.Cooldown, SpiritCastKind.Insertable), save => save.HeadlessUses, (save, uses) => save.HeadlessUses = uses),
            new SpiritRegistration(new SpiritDefinition(SlimeData.Id, SlimeData.Name, false, SlimeData.Uses, SlimeData.Cooldown, SpiritCastKind.Insertable), save => save.SlimeUses, (save, uses) => save.SlimeUses = uses),
            new SpiritRegistration(new SpiritDefinition(GasData.Id, GasData.Name, false, GasData.Uses, GasData.Cooldown, SpiritCastKind.Insertable), save => save.GasUses, (save, uses) => save.GasUses = uses),
            new SpiritRegistration(new SpiritDefinition(RisingData.Id, RisingData.Name, false, RisingData.Uses, RisingData.Cooldown, SpiritCastKind.Insertable), save => save.RisingUses, (save, uses) => save.RisingUses = uses),
            new SpiritRegistration(new SpiritDefinition(ShieldData.Id, ShieldData.Name, false, ShieldData.Uses, ShieldData.Cooldown, SpiritCastKind.Insertable), save => save.ShieldUses, (save, uses) => save.ShieldUses = uses),
            new SpiritRegistration(new SpiritDefinition(DogData.Id, DogData.Name, false, DogData.Uses, DogData.Cooldown, SpiritCastKind.Insertable), save => save.DogUses, (save, uses) => save.DogUses = uses),
            new SpiritRegistration(new SpiritDefinition(MimicData.Id, MimicData.Name, false, MimicData.Uses, MimicData.Cooldown, SpiritCastKind.Insertable), save => save.MimicUses, (save, uses) => save.MimicUses = uses),
        });
        internal static string[] MigrateRemovedSlots(string[] source) => LegacySpiritSlots.Migrate(source);
    }
}
