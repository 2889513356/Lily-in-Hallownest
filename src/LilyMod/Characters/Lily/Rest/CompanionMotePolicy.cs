namespace LilyMod
{
    internal static class CompanionMotePolicy
    {
        internal static bool ShouldReappear(
            bool currentlyHidden,
            float age,
            bool spiritBusy,
            bool persistentSummonActive,
            float minimumSummonSeconds,
            float maximumSummonSeconds)
        {
            if (!currentlyHidden || persistentSummonActive) return false;
            return (age > minimumSummonSeconds && !spiritBusy) || age > maximumSummonSeconds;
        }
    }
}
