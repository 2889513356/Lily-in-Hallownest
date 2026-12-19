using System;
using System.Reflection;

namespace LilyMod
{
    internal static class HostSaveProfile
    {
        static readonly BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;
        internal static int Current()
        {
            var type = typeof(LilyPlugin).Assembly.GetType("GameManager");
            if (type == null)
                foreach (var a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    type = a.GetType("GameManager");
                    if (type != null)
                        break;
                }

            if (type == null)
                return -1;
            var p = type.GetProperty("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var f = type.GetField("instance", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
            var gm = p != null ? p.GetValue(null, null) : f?.GetValue(null);
            if (gm == null)
                return -1;
            var profile = type.GetField("profileID", Flags);
            var profileProperty = type.GetProperty("profileID", Flags);
            if (profile == null && profileProperty == null)
                return -1;
            int id = Convert.ToInt32(profile != null ? profile.GetValue(gm) : profileProperty.GetValue(gm, null));
            return id >= 1 && id <= 4 ? id : -1;
        }
    }
}
