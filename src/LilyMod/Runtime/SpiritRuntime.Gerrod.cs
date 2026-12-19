namespace LilyMod
{
    internal sealed partial class SpiritRuntime
    {
        internal bool GerrodEquipped(int slot) => Loadout.Get(Loadout.ActiveSet, slot) == GerrodData.Id;
        internal bool GerrodAllInputLocked => gerrod != null && gerrod.AllInputLocked;

        internal bool GerrodPoseActive(LilyActor l) => gerrod != null && gerrod.HasPose(l);
        internal void SyncGerrodPose(LilyActor l)
        {
            if (GerrodPoseActive(l))
                gerrod.SampleLily();
        }

        internal bool GerrodPhysics(object hero) => gerrod != null && gerrod.ApplyPhysics(hero);
        internal bool GerrodRequestedAirExhausted => gerrod != null && gerrod.AirExhausted;

        internal void NotifyGerrodAirReset(LilyActor l, string source) => gerrod?.ResetAirborneBudget(l, source);
        internal void CancelGerrod() => gerrod?.CancelCast();
        internal void PressGerrod(int slot, LilyActor lily)
        {
            bool left = SpiritInput.Read("left", false), right = SpiritInput.Read("right", false);
            bool forward = lily != null && !lily.SpiritAir && !SpiritInput.Read("down", false) && (left ^ right);
            int facing = (left ^ right) ? (right ? 1 : -1) : (lily != null && lily.SpiritFacing < 0 ? -1 : 1);
            PressGerrod(slot, lily, forward, facing);
        }

        internal void PressGerrod(int slot, LilyActor lily, bool forward, int facing)
        {
            if (!GerrodEquipped(slot) || gerrod == null || lily == null || lily.SpiritSummonSwimming)
                return;
            if (CanDispatch(slot))
            {
                if (gerrod.Begin(lily, slot, forward, facing))
                {
                    lily.CancelKnightCombat();
                    silva?.CancelCast();
                    if (Loadout.CommitCast(slot, UnityEngine.Time.time))
                        pulse(slot);
                }
            }
            else if (!Open && !lily.SpiritUnavailable && !lily.AtRest && !lily.PoundActive)
                gerrod.Buffer(slot, forward, facing);
        }
    }
}
