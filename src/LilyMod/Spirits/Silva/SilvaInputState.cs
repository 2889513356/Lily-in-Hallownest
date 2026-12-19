namespace LilyMod
{
    internal enum SilvaInputActionKind { None, BeginCharge, ChargeHeld, ReleaseNormal, ReleaseMax, AutoReleaseMax, Interrupted, Rejected }
    internal enum SilvaInputRejectReason { None, AlreadyCharging, NotCharging, AirChainExhausted, Pogo, Dashing, TimeMovedBack }

    internal sealed class SilvaInputAction
    {
        public readonly SilvaInputActionKind Kind;
        public readonly SilvaInputRejectReason RejectReason;
        public readonly SilvaPlane Plane;
        public readonly SilvaChainStep Step;
        public readonly SilvaChargeTier Tier;
        public readonly float ChargeSeconds;
        public bool Accepted => Kind!=SilvaInputActionKind.Rejected;
        internal SilvaInputAction(SilvaInputActionKind kind,SilvaInputRejectReason reason,SilvaPlane plane,SilvaChainStep step,SilvaChargeTier tier,float seconds)
        { Kind=kind; RejectReason=reason; Plane=plane; Step=step; Tier=tier; ChargeSeconds=seconds; }
    }

    /// <summary>
    /// Pure deterministic s5020 press/hold/release state. Ground and air retain independent A/B
    /// indices; an action's charge tier never changes its combo step. Landing resets only air state.
    /// The actor supplies the same monotonically increasing Unity Time.time value to every method.
    /// </summary>
    internal sealed class SilvaInputState
    {
        bool initialized, charging, chargeAir, airSecondUsed;
        int groundStep, airStep;
        float chargeStarted, lastNow;
        public bool IsCharging => charging;
        public bool AirChainExhausted => airSecondUsed;
        public int GroundStep => groundStep;
        public int AirStep => airStep;
        public float ChargeStartedAt => chargeStarted;
        public float ChargeSeconds(float now) => charging?Positive(now-chargeStarted):0f;

        public SilvaInputAction Begin(float now,bool airborne) => Begin(now,airborne,false,false);
        public SilvaInputAction Begin(float now,bool airborne,bool dashing,bool pogo)
        {
            if(!Finite(now))return Rejected(SilvaInputRejectReason.TimeMovedBack,airborne);
            if(pogo)return Rejected(SilvaInputRejectReason.Pogo,airborne);
            if(dashing)return Rejected(SilvaInputRejectReason.Dashing,airborne);
            if(charging)return Rejected(SilvaInputRejectReason.AlreadyCharging,airborne);
            if(airborne&&airSecondUsed)return Rejected(SilvaInputRejectReason.AirChainExhausted,true);
            if(initialized&&now<lastNow)return Rejected(SilvaInputRejectReason.TimeMovedBack,airborne);
            initialized=true; lastNow=now; chargeStarted=now; chargeAir=airborne; charging=true;
            return Action(SilvaInputActionKind.BeginCharge,airborne,CurrentStep(airborne),SilvaChargeTier.Normal,0f);
        }

        /// <summary>Call once per frame while active. A released input waits for the source minimum execution time.</summary>
        public SilvaInputAction Advance(float now,bool held) => Advance(now,held,false,false);
        public SilvaInputAction Advance(float now,bool held,bool dashing,bool pogo)
        {
            if(!Finite(now))return Rejected(SilvaInputRejectReason.TimeMovedBack,chargeAir);
            if(initialized&&now<lastNow)return Rejected(SilvaInputRejectReason.TimeMovedBack,chargeAir);
            lastNow=now; initialized=true;
            if(!charging)return Action(SilvaInputActionKind.None,chargeAir,CurrentStep(chargeAir),SilvaChargeTier.Normal,0f);
            if(pogo||dashing)return Interrupt(now);
            float elapsed=Positive(now-chargeStarted);
            var path=SilvaData.GetCharge(chargeAir?SilvaPlane.Air:SilvaPlane.Ground,StepOf(chargeAir));
            // Only the source air charge entry is auto-release. Ground full-charge resolves when
            // the physical input is released, even if the threshold has already been reached.
            if(chargeAir&&elapsed>=path.MaxChargeSeconds)return Finish(SilvaInputActionKind.AutoReleaseMax,SilvaChargeTier.Max,elapsed);
            if(!held && elapsed>path.MinChargeSeconds)return ReleaseAt(now);
            return Action(SilvaInputActionKind.ChargeHeld,chargeAir,CurrentStep(chargeAir),SilvaChargeTier.Normal,elapsed);
        }

        /// <summary>Explicit WasReleased edge. Early releases retain the charge until Advance observes the minimum elapsed.</summary>
        public SilvaInputAction Release(float now)
        {
            if(!Finite(now))return Rejected(SilvaInputRejectReason.TimeMovedBack,chargeAir);
            if(!charging)return Rejected(SilvaInputRejectReason.NotCharging,chargeAir);
            if(now<lastNow||now<chargeStarted)return Rejected(SilvaInputRejectReason.TimeMovedBack,chargeAir);
            lastNow=now;
            float elapsed=Positive(now-chargeStarted);
            var path=SilvaData.GetCharge(chargeAir?SilvaPlane.Air:SilvaPlane.Ground,StepOf(chargeAir));
            if(chargeAir&&elapsed>=path.MaxChargeSeconds)return Finish(SilvaInputActionKind.AutoReleaseMax,SilvaChargeTier.Max,elapsed);
            if(elapsed<=path.MinChargeSeconds)return Action(SilvaInputActionKind.ChargeHeld,chargeAir,CurrentStep(chargeAir),SilvaChargeTier.Normal,elapsed);
            return ReleaseAt(now);
        }

        /// <summary>Cancel from damage, scene loss or state ownership. It never advances A/B.</summary>
        public SilvaInputAction Interrupt(float now)
        {
            if(!Finite(now))return Rejected(SilvaInputRejectReason.TimeMovedBack,chargeAir);
            if(!charging)return Action(SilvaInputActionKind.Interrupted,chargeAir,CurrentStep(chargeAir),SilvaChargeTier.Normal,0f);
            float elapsed=Positive(now-chargeStarted); lastNow=now; charging=false;
            return Action(SilvaInputActionKind.Interrupted,chargeAir,CurrentStep(chargeAir),SilvaChargeTier.Normal,elapsed);
        }

        /// <summary>EL airtime budget resets at landing; the next aerial strike begins at A.</summary>
        public void Land()
        { charging=false; airStep=0; airSecondUsed=false; }

        /// <summary>Air charge entries reset on successful CA_Dodge / CA_JumpAir.
        /// The caller owns cancellation of the active presentation; this only restores
        /// Silva's aerial allowance and does not touch the independent ground chain.</summary>
        public void ResetAirborneBudget()
        { if(chargeAir)charging=false; airStep=0; airSecondUsed=false; }

        internal void ResetGround(){groundStep=0;}

        public void ResetAll()
        { charging=false; groundStep=airStep=0; airSecondUsed=false; initialized=false; chargeAir=false; chargeStarted=lastNow=0f; }

        SilvaInputAction ReleaseAt(float now)
        {
            float elapsed=Positive(now-chargeStarted);
            var path=SilvaData.GetCharge(chargeAir?SilvaPlane.Air:SilvaPlane.Ground,StepOf(chargeAir));
            // The source Blueprint keeps the charge action while executionTime <= MinChargeTime,
            // even after key release. Once that gate opens, ChargeEntries[0] is the normal fallback.
            var tier=elapsed>=path.MaxChargeSeconds?SilvaChargeTier.Max:SilvaChargeTier.Normal;
            return Finish(tier==SilvaChargeTier.Max?SilvaInputActionKind.ReleaseMax:SilvaInputActionKind.ReleaseNormal,tier,elapsed);
        }

        SilvaInputAction Finish(SilvaInputActionKind kind,SilvaChargeTier tier,float elapsed)
        {
            bool air=chargeAir; int step=CurrentStep(air); charging=false;
            if(air)
            {
                if(step==0){airStep=1;} else {airStep=0;airSecondUsed=true;}
            }
            else groundStep=(step+1)%2;
            return Action(kind,air,step,tier,elapsed);
        }

        int CurrentStep(bool air)=>air?airStep:groundStep;
        SilvaChainStep StepOf(bool air)=>CurrentStep(air)==0?SilvaChainStep.A:SilvaChainStep.B;
        SilvaInputAction Rejected(SilvaInputRejectReason reason,bool air)
            =>Action(SilvaInputActionKind.Rejected,air,CurrentStep(air),SilvaChargeTier.Normal,0f,reason);
        static SilvaInputAction Action(SilvaInputActionKind kind,bool air,int step,SilvaChargeTier tier,float elapsed,SilvaInputRejectReason reason=SilvaInputRejectReason.None)
            =>new SilvaInputAction(kind,reason,air?SilvaPlane.Air:SilvaPlane.Ground,step==0?SilvaChainStep.A:SilvaChainStep.B,tier,elapsed);
        static float Positive(float n)=>n>0f?n:0f;
        static bool Finite(float n)=>!float.IsNaN(n)&&!float.IsInfinity(n)&&n>=0f;
    }
}
