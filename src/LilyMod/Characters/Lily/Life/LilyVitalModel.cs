using System;
namespace LilyMod {
 // User-defined HK resource economy; presentation never owns gameplay values.
 public sealed class LilyVitalModel {
  public const int SoulPerFlower=99, HealMasks=3, MaximumFlowers=4;
  public int Capacity { get; private set; }=1;
  public int Flowers { get; private set; }=1;
  public static int CapacityForReserve(int reserveMax) { return 1+Math.Max(0,Math.Min(3,reserveMax/33)); }
  public static float BarWidth(int masks,float nineMaskWidth) { return Math.Max(0,masks)*nineMaskWidth/9f; }
  public void Restore(int flowers,int reserveMax) { Capacity=CapacityForReserve(reserveMax);Flowers=Math.Max(0,Math.Min(Capacity,flowers)); }
  public void SetCapacity(int reserveMax) { Capacity=CapacityForReserve(reserveMax);Flowers=Math.Min(Flowers,Capacity); }
  public void Refill() { Flowers=Capacity; }
  // When flowers are full, retain the full soul tank; never discard overflow.
  public bool Convert(ref int soul) { if(Flowers>=Capacity || soul<SoulPerFlower)return false;soul-=SoulPerFlower;Flowers++;return true; }
  public bool CanHeal(int health,int maximum) { return Flowers>0 && health>0 && health<maximum; }
  public int ConsumeForHeal(int health,int maximum) { if(!CanHeal(health,maximum))return 0;Flowers--;return Math.Min(HealMasks,maximum-health); }
 }
}
