namespace LilyMod
{
    // Body translation is not blade geometry: never apply PresentationScale here.
    internal static class KnightBladeAnchor
    {
        internal static float HorizontalOffset(int segment, float bodyRootRelativeX,
            float setupRootRelativeX, float actorScale, float actorFaceSign)
        {
            return segment == 4
                ? (bodyRootRelativeX - setupRootRelativeX) * actorScale * actorFaceSign
                : 0f;
        }
    }
}
