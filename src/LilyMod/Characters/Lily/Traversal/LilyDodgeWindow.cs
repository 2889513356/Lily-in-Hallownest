namespace LilyMod {
 // Source: ca_dodge.json Default__CA_Dodge_C.StateTimeline.StateEntries.
 // StateDodge [0,.34), StateJustDodge [0,.10), IgnoreEnemyContacts [0,.44).
 // Host damage classification is an adapter, not recovered Zenith native code.
 internal sealed class LilyDodgeWindow {
  public const double DodgeTo=.34, ContactTo=.44;
  double started; bool active;
  public void Begin(double now) { started=now;active=true; }
  public void Cancel() { active=false; }
  public bool Blocks(double now,int hazardType,bool enemyBody) {
   if(!active || double.IsNaN(now) || double.IsInfinity(now))return false;
   double age=now-started;
   // HK normal attacks use hazardType 1. Terrain/death hazards retain host rules.
   return hazardType==1 && age>=0 && age<(enemyBody?ContactTo:DodgeTo);
  }
 }
}
