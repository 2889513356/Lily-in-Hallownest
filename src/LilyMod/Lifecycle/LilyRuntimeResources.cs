using System;
using System.Collections.Generic;

namespace LilyMod
{
    internal static class LilyRuntimeResources
    {
        internal static void Release()
        {
            CleanupSequence.Run(new[]
            {
                new KeyValuePair<string, Action>("SpiritHitStop.Shutdown", SpiritHitStop.Shutdown),
                new KeyValuePair<string, Action>("LilyDashEffects.Release", () => LilyDashEffects.Release()),
                new KeyValuePair<string, Action>("ArcherImpactAudio.Release", () => ArcherImpactAudio.Release()),
                new KeyValuePair<string, Action>("ShadowSourceFx.Release", () => ShadowSourceFx.Release()),
                new KeyValuePair<string, Action>("NewSpiritHitEffects.Release", () => NewSpiritHitEffects.Release()),
                new KeyValuePair<string, Action>("MimicHooks.Release", () => MimicHooks.Release()),
                new KeyValuePair<string, Action>("RisingHooks.Release", () => RisingHooks.Release()),
                new KeyValuePair<string, Action>("GasCloud.Release", () => GasCloud.Release()),
                new KeyValuePair<string, Action>("HeadlessHooks.Release", () => HeadlessHooks.Release()),
                new KeyValuePair<string, Action>("HeadlessSourceFx.Release", () => HeadlessSourceFx.Release()),
                new KeyValuePair<string, Action>("ArcherArrow.Release", () => ArcherArrow.Release()),
                new KeyValuePair<string, Action>("NewSpiritCascade.ReleaseResources", () => NewSpiritCascade.ReleaseResources()),
                new KeyValuePair<string, Action>("ShieldSourceFx.Release", () => ShieldSourceFx.Release()),
                new KeyValuePair<string, Action>("RisingSourceFx.Release", () => RisingSourceFx.Release()),
                new KeyValuePair<string, Action>("NewSpiritMaterial.Release", () => NewSpiritMaterial.Release()),
                new KeyValuePair<string, Action>("NewSpiritAudio.StopPlayback", () => NewSpiritAudio.StopPlayback()),
                new KeyValuePair<string, Action>("SpiritSceneContacts.Release", () => SpiritSceneContacts.Release()),
                new KeyValuePair<string, Action>("LilyDeathPresentation.Release", () => LilyDeathPresentation.Release()),
                new KeyValuePair<string, Action>("MainWeaponBalance.Release", () => MainWeaponBalance.Release()),
                new KeyValuePair<string, Action>("LilyHurtEffects.Release", () => LilyHurtEffects.Release()),
                new KeyValuePair<string, Action>("LilyHealParticles.ReleaseResources", () => LilyHealParticles.ReleaseResources()),
                new KeyValuePair<string, Action>("LilyLoadArrival.Release", () => LilyLoadArrival.Release()),
                new KeyValuePair<string, Action>("ImportedAudioMix.Release", () => ImportedAudioMix.Release()),
                new KeyValuePair<string, Action>("GroaCascade.ReleaseResources", () => GroaCascade.ReleaseResources()),
                new KeyValuePair<string, Action>("SpiritMenu.SetWesternMerchantEnabled", () => SpiritMenu.SetWesternMerchantEnabled(false)),
                new KeyValuePair<string, Action>("WesternMerchantFx.ReleaseResources", () => WesternMerchantFx.ReleaseResources()),
                new KeyValuePair<string, Action>("WesternMerchantNativeMaterial.Release", () => WesternMerchantNativeMaterial.Release()),
                new KeyValuePair<string, Action>("SilvaEffects.ReleaseResources", () => SilvaEffects.ReleaseResources()),
                new KeyValuePair<string, Action>("AttackBodyEmbers.Release", () => AttackBodyEmbers.Release()),
                new KeyValuePair<string, Action>("SpiritRetirementFx.Release", () => SpiritRetirementFx.Release()),
                new KeyValuePair<string, Action>("SpiritWarmAura.Release", () => SpiritWarmAura.Release()),
                new KeyValuePair<string, Action>("KnightSpiritTransitionFx.Release", () => KnightSpiritTransitionFx.Release()),
                new KeyValuePair<string, Action>("KnightSpiritBodyFx.ReleaseResources", () => KnightSpiritBodyFx.ReleaseResources()),
                new KeyValuePair<string, Action>("EleineFx.ReleaseResources", () => EleineFx.ReleaseResources()),
                new KeyValuePair<string, Action>("ShadowBladeFx.ReleaseResources", () => ShadowBladeFx.ReleaseResources()),
            }, (name, error) => ModLog.Error("Cleanup failed for " + name + ": " + error));
        }
    }
}
