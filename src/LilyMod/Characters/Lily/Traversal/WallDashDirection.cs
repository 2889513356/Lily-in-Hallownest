namespace LilyMod
{
    internal static class WallDashDirection
    {
        internal static bool TryChoose(
            bool wallContext,
            bool rememberedFacingRight,
            bool leftHeld,
            bool rightHeld,
            out bool facingRight)
        {
            facingRight = rememberedFacingRight;
            if (!wallContext) return false;
            // Match HeroDash: right is checked before left when both are held.
            if (rightHeld) facingRight = true;
            else if (leftHeld) facingRight = false;
            return true;
        }
    }
}
