using System;
namespace LilyMod {
 // EL CA_UseHeal.TimeBeforeHeal=1.0; ACTION/recovery duration=1.5.
 // Source: outputs/ca_useheal.json and shipped p0001_Lily skeleton.
 public sealed class LilyHealTimeline {
  public const double HealAt=1.0, EndAt=1.5;
  public bool Active { get; private set; }
  public bool Committed { get; private set; }
  public int Cost { get; private set; }
  public int Spent { get; private set; }
  double started;
  public void Begin(double now,int cost) {
   if(double.IsNaN(now)||double.IsInfinity(now)||cost<=0)throw new ArgumentOutOfRangeException();
   started=now;Cost=cost;Spent=0;Committed=false;Active=true;
  }
  public double Age(double now) { return Active?Math.Max(0,now-started):0; }
  public int DrainDue(double now) {
   if(!Active||Committed)return 0;
   int target=(int)Math.Floor(Math.Min(1,Age(now)/HealAt)*Cost);
   return Math.Max(0,target-Spent);
  }
  public void RecordDrain(int amount) {
   if(!Active||amount<0||Spent+amount>Cost)throw new ArgumentOutOfRangeException();
   Spent+=amount;
  }
  public bool TryCommit(double now) {
   if(!Active||Committed||Age(now)<HealAt||Spent!=Cost)return false;
   Committed=true;return true;
  }
  public bool Complete(double now) { return Active&&Committed&&Age(now)>=EndAt; }
  public void Cancel() { Active=false;Committed=false;Spent=0;Cost=0; }
 }
}
