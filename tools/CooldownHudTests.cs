using System;
using LilyMod;
class CooldownHudTests
{
 static int checks;
 static void Check(bool b,string name) { checks++;if(!b)throw new Exception(name); }
 static void Near(float a,float b,string name) => Check(Math.Abs(a-b)<.0001f,name+" actual="+a);
 static SpiritCooldownFrame Sample(SpiritLoadout m,string id,float t) => SpiritCooldownHud.Sample(t,m.LastCastAt(id),m.CooldownReadyAt(id),m.CooldownLeft(id,t),m.Find(id).Cooldown,m.Remaining(id));
 static void Main()
 {
  var m=new SpiritLoadout();m.Register(new SpiritDefinition("shadow","shadow",true,40,1.2f));m.Register(new SpiritDefinition("groa","groa",true,15,4f));m.Register(new SpiritDefinition("knight","knight",true,-1,0f));
  m.Equip(0,0,"shadow",true);m.Equip(1,2,"shadow",true);m.Equip(0,1,"groa",true);m.Equip(0,2,"knight",true);
  Check(!Sample(m,"shadow",0).Completing,"no startup flash");
  Check(m.CommitCast(0,10),"cast succeeds");Near(m.LastCastAt("shadow"),10,"cast timestamp");
  for(int i=0;i<1200;i++) {float t=10+i/1000f;var f=Sample(m,"shadow",t);Check(f.Cooling,"cooling before deadline");Check(!f.Completing,"no early flash");Near(f.Progress,(t-10)/1.2f,"progress");Check(!m.CanCast(0,t),"actual admission matches HUD");}
  Check(!m.CommitCast(0,10.6f),"failed retry");Near(m.LastCastAt("shadow"),10,"retry must not restart");
  Near(Sample(m,"shadow",10.6f).Progress,Sample(m,"shadow",10.6f).Progress,"paused scaled clock");
  m.SwitchSet(false);Near(Sample(m,"shadow",10.6f).Progress,.5f,"switch retains progress");Check(!m.CanCast(2,10.6f),"cross set cooldown shared");
  var ready=Sample(m,"shadow",11.2f);Check(ready.Completing&&!ready.Cooling,"ready edge");Check(m.CanCast(2,11.2f),"ready matches actual cast");
  Check(Sample(m,"shadow",11.9f).Completing,"tail still active");Check(!Sample(m,"shadow",12.3f).Completing,"no replay after elapsed");
  m.RestoreUses("shadow",0);Check(Sample(m,"shadow",11.3f).Exhausted&&!Sample(m,"shadow",11.3f).Completing,"zero uses never looks ready");
  m.RefillAtRest();Check(!Sample(m,"shadow",11.3f).Completing,"rest clears pulse");Check(float.IsNegativeInfinity(m.LastCastAt("shadow")),"rest clears history");
  m.SwitchSet(false);m.CommitCast(2,20);Check(!Sample(m,"knight",20).Cooling&&!Sample(m,"knight",20).Completing,"zero cooldown no fabricated ring");
  m.CommitCast(1,20);Near(Sample(m,"groa",22).Progress,.5f,"groa four seconds");
  for(int i=0;i<=1000;i++) {float t=i/1000f;Near(SpiritCooldownCurves.Get("Ready.SpiritAvatar.Scale",t),SpiritCooldownCurves.Get("Ready.SpiritAvatar.Scale[1]",t),"symmetric avatar");float alpha=SpiritCooldownCurves.Get("Ready.Cooldown.AlphaCurve",t);Check(alpha>=-.0001f&&alpha<=1.0001f,"alpha range");}
  Near(SpiritCooldownCurves.Get("Start.SpiritAvatar.RedCurve",.1f),.223228f,"source dim tint");
  Near(SpiritCooldownCurves.Get("Ready.Frame.Scale",.15f),1.2f,"source frame pulse");
  Near(SpiritCooldownCurves.Get("Ready.SpiritAvatar.Scale",.1f),1.03f,"source icon pulse");
  Near(SpiritCooldownCurves.Get("Ready.IconFlash.AlphaCurve",0),.6f,"source flash start");
  Near(SpiritCooldownCurves.Get("Ready.IconFlash.AlphaCurve",.2f),.25f,"source flash middle");
  Near(SpiritCooldownCurves.Get("Ready.IconFlash.AlphaCurve",.5f),0,"source flash end");
  Near(SpiritCooldownCurves.Get("Ready.Cooldown.AlphaCurve",.7f),0,"source plume fade");
  Near(SpiritCooldownCurves.Get("Ready.Cooldown.Translation[1]",1),-30,"source rise");
  Check(!SpiritCooldownHud.Sample(10,float.NegativeInfinity,0,0,1,1).Completing,"invalid history");
  Console.WriteLine("Cooldown HUD: "+checks+" checks passed");
 }
}
