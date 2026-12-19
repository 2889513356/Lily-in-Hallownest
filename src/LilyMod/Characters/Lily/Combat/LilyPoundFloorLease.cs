using System;
using System.Collections.Generic;
using UnityEngine;

namespace LilyMod
{
    internal sealed class LilyPoundFloorLease
    {
        const string FloorFsm = "quake_floor";
        const string Solid = "Solid", Transient = "Transient";
        const string FallStart = "QUAKE FALL START", FallEnd = "QUAKE FALL END";

        readonly struct Floor
        {
            public readonly PlayMakerFSM Fsm;
            public readonly BoxCollider2D Collider;

            public Floor(PlayMakerFSM fsm, BoxCollider2D collider)
            {
                Fsm = fsm;
                Collider = collider;
            }
        }

        List<Floor> _opened;

        public void Acquire(int sceneHandle)
        {
            if (_opened != null) throw new InvalidOperationException("Pound floor lease already acquired.");

            var snapshot = PlayMakerFSM.FsmList.ToArray();
            var opened = _opened = new List<Floor>();
            try
            {
                foreach (var fsm in snapshot)
                {
                    if (!ReferenceEquals(_opened, opened)) break;
                    if (fsm == null || !fsm.isActiveAndEnabled || fsm.gameObject.scene.handle != sceneHandle ||
                        fsm.FsmName != FloorFsm || fsm.ActiveStateName != Solid) continue;

                    var collider = fsm.GetComponent<BoxCollider2D>();
                    if (collider == null || !collider.enabled || collider.isTrigger) continue;

                    // The floor itself breaks on contact with the tagged player collider.
                    // Record it before entering Transient, so a failed transition can be unwound.
                    opened.Add(new Floor(fsm, collider));
                    fsm.SendEvent(FallStart);
                }
            }
            catch
            {
                if (ReferenceEquals(_opened, opened)) Release();
                throw;
            }
        }

        public void Release()
        {
            var opened = _opened;
            _opened = null;
            if (opened == null) return;
            foreach (var floor in opened) RestoreFloor(floor);
        }

        static void RestoreFloor(Floor floor)
        {
            var fsm = floor.Fsm;
            try
            {
                if (fsm != null && fsm.ActiveStateName == Transient)
                    fsm.SendEvent(FallEnd);
            }
            catch (Exception e)
            {
                ModLog.Warn("Pound floor end event failed: " + e.Message);
            }

            try
            {
                var collider = floor.Collider;
                if (fsm == null || collider == null || !collider.enabled || !collider.isTrigger) return;

                // Do not touch the destruction states or re-enable a collider the game removed.
                if (fsm.ActiveStateName == Transient)
                    fsm.SetState(Solid);
            }
            catch (Exception e)
            {
                ModLog.Warn("Pound floor state reset failed: " + e.Message);
            }

            try
            {
                var collider = floor.Collider;
                if (fsm != null && collider != null && collider.enabled && collider.isTrigger &&
                    (fsm.ActiveStateName == Solid || fsm.ActiveStateName == Transient))
                    collider.isTrigger = false;
            }
            catch (Exception e)
            {
                ModLog.Warn("Pound floor collider reset failed: " + e.Message);
            }
        }
    }
}
