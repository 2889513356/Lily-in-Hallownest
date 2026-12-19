using System;
using System.IO;
using System.Xml.Serialization;

namespace LilyMod
{
    // File I/O only; session policy and UI messages belong to the caller.
    internal sealed class SpiritProfileStore
    {
        readonly XmlSerializer serializer = new XmlSerializer(typeof(SpiritSave));
        internal SpiritSave Read(string path)
        {
            if (!File.Exists(path))
                return null;
            using (var stream = File.OpenRead(path))
                return (SpiritSave)serializer.Deserialize(stream);
        }

        internal void Write(string path, SpiritSave snapshot)
        {
            if (snapshot == null)
                throw new ArgumentNullException(nameof(snapshot));
            string temporary = path + ".new";
            using (var stream = File.Create(temporary))
                serializer.Serialize(stream, snapshot);
            if (File.Exists(path))
                File.Replace(temporary, path, path + ".bak");
            else
                File.Move(temporary, path);
        }
    }
}
