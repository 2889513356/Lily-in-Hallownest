using System;

namespace LilyMod
{
    // One entry owns the gameplay definition and its legacy XML stock field.
    internal sealed class SpiritRegistration
    {
        internal SpiritDefinition Definition { get; }
        internal Func<SpiritSave, int> ReadUses { get; }
        internal Action<SpiritSave, int> WriteUses { get; }

        internal SpiritRegistration(SpiritDefinition definition, Func<SpiritSave, int> readUses = null, Action<SpiritSave, int> writeUses = null)
        {
            if (definition == null)
                throw new ArgumentNullException(nameof(definition));
            if ((readUses == null) != (writeUses == null) || (definition.MaxUses >= 0) != (readUses != null))
                throw new ArgumentException("Finite skills require a complete stock mapping.");
            Definition = definition;
            ReadUses = readUses;
            WriteUses = writeUses;
        }
    }
}
