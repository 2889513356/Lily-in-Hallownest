using System;
using System.Collections.Generic;

namespace LilyMod
{
    internal static class CleanupSequence
    {
        internal static void Run(IEnumerable<KeyValuePair<string, Action>> steps, Action<string, Exception> report)
        {
            foreach (var step in steps)
            {
                try
                {
                    step.Value();
                }
                catch (Exception error)
                {
                    report(step.Key, error);
                }
            }
        }
    }
}
