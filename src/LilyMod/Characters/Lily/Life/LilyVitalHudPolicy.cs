namespace LilyMod {
 public static class LilyVitalHudPolicy {
  public static bool Visible(bool active,bool gameplay,bool hudObjectActive,bool menuOpen,bool assetsReady) { return active && gameplay && hudObjectActive && !menuOpen && assetsReady; }
  public static bool OwnsNative(bool visible,bool drewSuccessfully,bool drawFailed) { return visible && drewSuccessfully && !drawFailed; }
 }
}
