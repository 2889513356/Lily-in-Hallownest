using System;
using LilyMod;
internal static class SilvaInputStateTests
{
    static int checks;
    static void Check(bool ok,string name){if(!ok)throw new Exception("FAIL "+name);checks++;Console.WriteLine("PASS "+name);}
    static SilvaInputAction Begin(SilvaInputState s,float t,bool air=false)=>s.Begin(t,air);
    static void Main()
    {
        Check(SilvaData.Releases.Count==8,"all eight ground/air A/B normal/max release profiles");
        Check(SilvaData.Charges.Count==4,"all four A/B ground/air charge paths");
        Check(SilvaData.GetCharge(SilvaPlane.Ground,SilvaChainStep.A).MinChargeSeconds==.13f,"ground minimum source threshold");
        Check(SilvaData.GetCharge(SilvaPlane.Ground,SilvaChainStep.B).MaxChargeSeconds==.48f,"ground max source boundary");
        Check(SilvaData.GetCharge(SilvaPlane.Air,SilvaChainStep.A).MaxChargeSeconds==.45f,"air max source boundary");

        var quick=new SilvaInputState();
        Check(Begin(quick,0f).Kind==SilvaInputActionKind.BeginCharge,"ground press starts A charge");
        var tap=quick.Release(.05f);
        Check(tap.Kind==SilvaInputActionKind.ChargeHeld&&quick.IsCharging&&quick.GroundStep==0,"quick ground tap waits for minimum execution time without consuming A");
        Check(quick.Advance(.13f,false).Kind==SilvaInputActionKind.ChargeHeld,"ground tap still waits at exact minimum boundary");
        tap=quick.Advance(.13001f,false);
        Check(tap.Kind==SilvaInputActionKind.ReleaseNormal&&tap.Step==SilvaChainStep.A&&tap.ChargeSeconds>.13f,"quick ground tap emits normal A after minimum execution time");
        Check(quick.GroundStep==1,"normal fallback advances ground chain A to B");

        var min=new SilvaInputState();Begin(min,0f);var atMin=min.Release(.13f);
        Check(atMin.Kind==SilvaInputActionKind.ChargeHeld&&min.IsCharging,"explicit release at exact ground min boundary remains held");
        Check(min.Release(.13001f).Kind==SilvaInputActionKind.ReleaseNormal,"explicit release after ground min boundary uses normal tier");
        var repress=new SilvaInputState();Begin(repress,0f);repress.Release(.03f);
        Check(repress.Advance(.2f,true).Kind==SilvaInputActionKind.ChargeHeld,"repress before minimum keeps source physical held predicate active");
        Check(repress.Advance(.48f,true).Kind==SilvaInputActionKind.ChargeHeld,"ground full charge stays held until input release");
        Check(repress.Advance(.5f,false).Kind==SilvaInputActionKind.ReleaseMax,"repressed ground hold can resolve full charge");
        var belowMax=new SilvaInputState();Begin(belowMax,0f);var preMax=belowMax.Release(.479f);
        Check(preMax.Kind==SilvaInputActionKind.ReleaseNormal,"just below ground max stays normal tier");
        var atMax=new SilvaInputState();Begin(atMax,0f);var maxA=atMax.Release(.48f);
        Check(maxA.Kind==SilvaInputActionKind.ReleaseMax&&maxA.Step==SilvaChainStep.A,"exact ground max boundary releases charged A");
        Check(atMax.GroundStep==1,"charged A advances to B");
        Begin(atMax,.5f);var maxB=atMax.Release(.98f);
        Check(maxB.Kind==SilvaInputActionKind.ReleaseMax&&maxB.Step==SilvaChainStep.B,"charged B remains B even at full charge");
        Check(atMax.GroundStep==0,"ground A/B loops back to A after B");

        var air=new SilvaInputState();var airTap=Begin(air,0f,true);Check(airTap.Step==SilvaChainStep.A,"air chain starts independently at A");
        Check(air.Release(.05f).Kind==SilvaInputActionKind.ChargeHeld&&air.AirStep==0,"air quick tap waits without consuming A");
        Check(air.Advance(.1f,false).Kind==SilvaInputActionKind.ChargeHeld,"air tap still waits at exact minimum boundary");
        Check(air.Advance(.10001f,false).Kind==SilvaInputActionKind.ReleaseNormal,"air quick tap emits normal A after minimum execution time");
        Check(air.AirStep==1,"air A advances to B");
        Begin(air,.2f,true);var auto=air.Advance(.65f,true);
        Check(auto.Kind==SilvaInputActionKind.AutoReleaseMax&&auto.Step==SilvaChainStep.B&&auto.Tier==SilvaChargeTier.Max,"air full charge auto-releases at exact .45s boundary");
        Check(air.AirChainExhausted,"two airborne A/B attacks exhaust requested two-hit chain");
        Check(air.Begin(.66f,true).RejectReason==SilvaInputRejectReason.AirChainExhausted,"third air strike rejected before landing");
        air.Land();Check(air.AirStep==0&&!air.AirChainExhausted,"landing resets air chain to A");
        Check(air.Begin(1f,true).Step==SilvaChainStep.A,"new jump starts air A again");

        var airReleaseBoundary=new SilvaInputState();Begin(airReleaseBoundary,0f,true);var airMax=airReleaseBoundary.Release(.45f);
        Check(airMax.Kind==SilvaInputActionKind.AutoReleaseMax,"air release at max threshold uses source auto-release result");
        var separate=new SilvaInputState();Begin(separate,0f,false);separate.Release(.2f);Check(Begin(separate,.21f,true).Step==SilvaChainStep.A,"air A is not contaminated by ground B chain");
        separate.Land();Check(Begin(separate,.3f,false).Step==SilvaChainStep.B,"landing preserves independent ground A/B progression");

        var blocked=new SilvaInputState();
        Check(blocked.Begin(0f,true,true,false).RejectReason==SilvaInputRejectReason.Dashing,"dashing cannot begin Silva attack");
        Check(blocked.Begin(0f,true,false,true).RejectReason==SilvaInputRejectReason.Pogo,"pogo cannot begin Silva attack");
        Begin(blocked,0f,false);var interrupted=blocked.Advance(.08f,true,true,false);
        Check(interrupted.Kind==SilvaInputActionKind.Interrupted&&!blocked.IsCharging&&blocked.GroundStep==0,"dash interrupts hold without consuming combo step");
        Begin(blocked,.1f,false);var cancelled=blocked.Interrupt(.2f);
        Check(cancelled.Kind==SilvaInputActionKind.Interrupted&&blocked.GroundStep==0,"external interruption cancels charge without advancing A/B");
        Check(blocked.Begin(.05f,false).RejectReason==SilvaInputRejectReason.TimeMovedBack,"backward clock sample rejected");
        foreach(string successfulAction in new[]{"CA_Dodge","CA_JumpAir"})
        {
            var reset=new SilvaInputState();
            Begin(reset,0f);reset.Release(.14f);
            Begin(reset,.2f,true);reset.Release(.31f);
            Begin(reset,.4f,true);reset.Release(.51f);
            Check(reset.AirChainExhausted&&reset.GroundStep==1,successfulAction+" fixture has exhausted aerial budget and independent ground B");
            reset.ResetAirborneBudget();
            Check(!reset.AirChainExhausted&&reset.AirStep==0,successfulAction+" restores aerial A/B allowance");
            Check(reset.GroundStep==1,successfulAction+" preserves independent ground combo");
            Check(Begin(reset,.6f,true).Step==SilvaChainStep.A,successfulAction+" next aerial strike begins at A without landing");
            reset.ResetAirborneBudget();
            Check(!reset.IsCharging&&reset.Release(.7f).RejectReason==SilvaInputRejectReason.NotCharging,successfulAction+" cancels old aerial hold so key release cannot emit stale attack");
            Check(reset.Begin(.1f,true).RejectReason==SilvaInputRejectReason.TimeMovedBack,successfulAction+" retains monotonic clock validation");
        }
        var groundCharge=new SilvaInputState();Begin(groundCharge,0f);groundCharge.ResetAirborneBudget();
        Check(groundCharge.IsCharging&&groundCharge.Release(.14f).Kind==SilvaInputActionKind.ReleaseNormal,"budget-only state API does not cancel ground hold");
        var earlyCancel=new SilvaInputState();Begin(earlyCancel,0f,true);earlyCancel.Release(.03f);earlyCancel.Interrupt(.04f);
        Check(!earlyCancel.IsCharging&&earlyCancel.Advance(.2f,false).Kind==SilvaInputActionKind.None&&earlyCancel.AirStep==0,"damage or movement interruption clears a pending early tap");
        var repeatReset=new SilvaInputState();repeatReset.ResetAirborneBudget();repeatReset.ResetAirborneBudget();
        Check(!repeatReset.AirChainExhausted&&Begin(repeatReset,0f,true).Step==SilvaChainStep.A,"air budget reset is idempotent before first cast");
        Console.WriteLine("TOTAL "+checks+" passed");
    }
}
