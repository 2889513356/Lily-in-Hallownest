using System;
using System.Collections.Generic;

namespace LilyMod
{
    internal static class LegacySpiritSlots
    {
        static readonly HashSet<string> RemovedIds = new HashSet<string>(StringComparer.Ordinal)
        {
            "s2112",
            "s2132",
            "s2052",
            "s2162",
            "s2192"
        };
        internal static string[] Migrate(string[] source)
        {
            if (source == null)
                return null;
            var result = (string[])source.Clone();
            for (int i = 0; i < result.Length; i++)
                if (result[i] != null && RemovedIds.Contains(result[i]))
                    result[i] = "";
            return result;
        }
    }
}
