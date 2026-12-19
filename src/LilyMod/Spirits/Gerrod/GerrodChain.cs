using System;
namespace LilyMod
{
    // The two air entries each have MaxAirborneExecutionCount=1. Interruption
    // does not refill them; only landing and accepted dodge/double-jump do.
    internal sealed class GerrodChain
    {
        GerrodAttack previous;
        float comboUntil;
        int airMask;
        internal bool AirExhausted => airMask==3;
        internal GerrodAttack Select(float now,bool air,bool forward)
        {
            if(float.IsNaN(now)||float.IsInfinity(now))return null;
            bool continuation=previous!=null && now<=comboUntil;
            if(air){
                var result=continuation&&previous==GerrodData.AirA?GerrodData.AirB:GerrodData.AirA;
                int bit=result==GerrodData.AirA?1:2;
                return (airMask&bit)==0?result:null;
            }
            return continuation&&(previous==GerrodData.GroundA||previous==GerrodData.ForwardA)
                ?GerrodData.GroundB:(forward?GerrodData.ForwardA:GerrodData.GroundA);
        }
        internal void Commit(GerrodAttack attack,float now,float commandDuration)
        {
            previous=attack;comboUntil=now+commandDuration;
            if(attack.Air)airMask|=attack==GerrodData.AirA?1:2;
        }
        internal void Interrupt(){previous=null;comboUntil=0;}
        internal void ResetAir(){airMask=0;if(previous!=null&&previous.Air)Interrupt();}
        internal void ResetAll(){Interrupt();airMask=0;}
    }
}
