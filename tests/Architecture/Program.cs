using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Serialization;
using LilyMod;

internal static class Program
{
    static int passed;
    static readonly SpiritRegistration[] Entries =
    {
        new SpiritRegistration(new SpiritDefinition("s5000", "Knight", true, -1, 0)),
        new SpiritRegistration(new SpiritDefinition("s2022", "Archer", false, 16, 3.5f, SpiritCastKind.Insertable),
            save => save.ArcherUses, (save, count) => save.ArcherUses = count),
        new SpiritRegistration(new SpiritDefinition("s2082", "Dog", false, 60, .5f, SpiritCastKind.Insertable),
            save => save.DogUses, (save, count) => save.DogUses = count)
    };

    static void Check(bool condition, string description)
    {
        if (!condition) throw new Exception(description);
        passed++;
    }

    static void Reject<T>(Action action, string description) where T : Exception
    {
        try { action(); }
        catch (T) { passed++; return; }
        throw new Exception(description);
    }

    static SpiritLoadout Inventory()
    {
        var result = new SpiritLoadout();
        foreach (var entry in Entries) result.Register(entry.Definition);
        result.Equip(0, 0, "s5000", true);
        result.Equip(0, 1, "s2022", true);
        result.Equip(1, 0, "s2082", true);
        return result;
    }

    static SpiritSave Xml(string contents)
    {
        using (var reader = new StringReader(contents))
            return (SpiritSave)new XmlSerializer(typeof(SpiritSave)).Deserialize(reader);
    }

    static int Main()
    {
        var codec = new SpiritProfileCodec(Entries, LegacySpiritSlots.Migrate);
        var source = Inventory();
        source.RestoreUses("s2022", 0);
        source.RestoreUses("s2082", 37);
        source.SwitchSet(false);
        var snapshot = codec.Capture(source);
        var restored = Inventory();
        codec.Restore(restored, snapshot);
        Check(restored.ActiveSet == 1, "Active group survives a profile round trip.");
        Check(restored.ExportSlots().SequenceEqual(source.ExportSlots()), "Both groups survive a round trip.");
        Check(restored.Remaining("s2022") == 0 && restored.Remaining("s2082") == 37, "Zero and partial budgets survive.");
        Check(restored.Remaining("s5000") == -1, "Infinite weapons stay infinite.");
        Check(snapshot.Version == 1, "Existing XML version stays unchanged.");

        var old = Xml("<SpiritSave><ActiveSet>0</ActiveSet><Slots><string>s5000</string><string/><string/><string/><string/><string/></Slots></SpiritSave>");
        codec.Restore(restored, old);
        Check(restored.Remaining("s2022") == 16 && restored.Remaining("s2082") == 60, "Missing legacy stock fields use schema defaults.");
        Check(old.WesternMerchantUses == 50 && old.GroaUses == 15 && old.SiegridUses == 13, "Other old stock defaults are preserved.");
        Check(old.VillageUses == 12 && old.GraveUses == 13 && old.GargoyleUses == 12, "Removed fields remain in the version-1 schema.");

        string[] removed = { "s2112", "s2132", "s2052", "s2162", "s2192", "s5000" };
        var migrated = LegacySpiritSlots.Migrate(removed);
        Check(migrated.Take(5).All(id => id == "") && migrated[5] == "s5000", "All five removed skills migrate to empty slots.");
        Check(removed[0] == "s2112", "Migration does not edit the deserialized source array.");
        Check(LegacySpiritSlots.Migrate(null) == null, "Invalid missing slot data stays invalid.");

        source = Inventory();
        source.RestoreUses("s2022", 9);
        source.RestoreUses("s2082", 31);
        foreach (var invalid in new Action<SpiritSave>[]
        {
            save => save.Version = 2,
            save => save.ActiveSet = 2,
            save => save.Slots = new[] { "s5000" },
            save => save.Slots[1] = "unknown",
            save => save.Slots[1] = "s5000",
            save => save.ArcherUses = -1,
            save => save.DogUses = 61
        })
        {
            var bad = codec.Capture(source);
            invalid(bad);
            Reject<InvalidDataException>(() => codec.Restore(source, bad), "Invalid profile must be rejected.");
            Check(source.Remaining("s2022") == 9 && source.Remaining("s2082") == 31,
                "A rejected file cannot partially restore stock.");
            Check(source.ActiveSet == 0 && source.Get(0, 1) == "s2022", "A rejected file cannot alter equipment.");
        }

        var steps = new List<string>();
        var failures = new List<string>();
        CleanupSequence.Run(new[]
        {
            new KeyValuePair<string, Action>("first", () => steps.Add("first")),
            new KeyValuePair<string, Action>("broken", () => { steps.Add("broken"); throw new IOException("fixture"); }),
            new KeyValuePair<string, Action>("last", () => steps.Add("last"))
        }, (name, error) => failures.Add(name));
        Check(steps.SequenceEqual(new[] { "first", "broken", "last" }), "Cleanup preserves order and continues after a failure.");
        Check(failures.SequenceEqual(new[] { "broken" }), "Cleanup failure identifies its owner.");
        Reject<ArgumentException>(() => new SpiritRegistration(new SpiritDefinition("bad", "Bad", false, 2, 1)),
            "Finite skills cannot omit their persistence mapping.");

        string temporaryDirectory = Path.Combine(Path.GetTempPath(), "LilyArchitecture-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(temporaryDirectory);
        try
        {
            string path = Path.Combine(temporaryDirectory, "spirit-profile-1.xml");
            var store = new SpiritProfileStore();
            Check(store.Read(path) == null, "A missing profile does not create a file.");
            store.Write(path, codec.Capture(source));
            string before = File.ReadAllText(path);
            Check(before.Contains("<ArcherUses>9</ArcherUses>") && before.Contains("<DogUses>31</DogUses>"), "Legacy stock element names are preserved.");
            source.RestoreUses("s2082", 24);
            store.Write(path, codec.Capture(source));
            Check(File.ReadAllText(path + ".bak") == before, "Atomic replacement retains the preceding profile backup.");
            Check(store.Read(path).DogUses == 24 && !File.Exists(path + ".new"), "Replacement commits the new file and removes the temporary name.");
            File.WriteAllText(path, "<SpiritSave><Slots>");
            Reject<InvalidOperationException>(() => store.Read(path), "Malformed XML is rejected.");
            Check(File.ReadAllText(path) == "<SpiritSave><Slots>", "Reading a malformed profile does not overwrite it.");
        }
        finally { Directory.Delete(temporaryDirectory, true); }
        Console.WriteLine("ArchitectureTests " + passed + " passed");
        return 0;
    }
}
