using System;
using System.Collections.Generic;
using System.IO;

namespace LilyMod
{
    // The XML schema stays at version 1. Skill definitions are never loaded from a save.
    internal sealed class SpiritProfileCodec
    {
        readonly IReadOnlyList<SpiritRegistration> registrations;
        readonly Func<string[], string[]> migrateSlots;
        internal SpiritProfileCodec(IReadOnlyList<SpiritRegistration> registrations, Func<string[], string[]> migrateSlots)
        {
            this.registrations = registrations ?? throw new ArgumentNullException(nameof(registrations));
            this.migrateSlots = migrateSlots ?? throw new ArgumentNullException(nameof(migrateSlots));
        }

        internal SpiritSave Capture(SpiritLoadout loadout)
        {
            var result = new SpiritSave
            {
                ActiveSet = loadout.ActiveSet,
                Slots = loadout.ExportSlots()
            };
            foreach (var entry in registrations)
                entry.WriteUses?.Invoke(result, loadout.Remaining(entry.Definition.Id));
            return result;
        }

        internal void Restore(SpiritLoadout loadout, SpiritSave snapshot)
        {
            if (snapshot == null || snapshot.Version != 1)
                throw new InvalidDataException("Unsupported or invalid spirit save");
            // Validate a private model first: a damaged file cannot partially replace live inventory.
            var candidate = new SpiritLoadout();
            foreach (var entry in registrations)
                candidate.Register(entry.Definition);
            var slots = migrateSlots(snapshot.Slots);
            foreach (var entry in registrations)
                if (entry.ReadUses != null && !candidate.RestoreUses(entry.Definition.Id, entry.ReadUses(snapshot)))
                    throw new InvalidDataException("Unsupported or invalid spirit save");
            if (!candidate.RestoreSlots(slots, snapshot.ActiveSet))
                throw new InvalidDataException("Unsupported or invalid spirit save");
            foreach (var entry in registrations)
                if (entry.ReadUses != null)
                    loadout.RestoreUses(entry.Definition.Id, candidate.Remaining(entry.Definition.Id));
            loadout.RestoreSlots(slots, snapshot.ActiveSet);
        }
    }
}
