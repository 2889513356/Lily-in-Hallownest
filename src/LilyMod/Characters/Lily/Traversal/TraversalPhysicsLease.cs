using System;
using UnityEngine;
namespace LilyMod {
 // Only traversal-owned changes are released; never restore an entire stale snapshot.
 internal sealed class TraversalPhysicsLease {
  Rigidbody2D body;
  RigidbodyConstraints2D added;
  float gravity;bool ownsGravity;
  public bool Active => body != null;
  public void Acquire(Rigidbody2D target,RigidbodyConstraints2D requested,bool suppressGravity) {
   if(target==null)throw new ArgumentNullException(nameof(target));
   if(Active)throw new InvalidOperationException("Traversal physics lease already acquired");
   body=target;added=requested & ~target.constraints;
   gravity=target.gravityScale;ownsGravity=suppressGravity;
   target.constraints |= requested;
   if(suppressGravity)target.gravityScale=0f;
  }
  public void SetVerticalFreeze(bool freeze) {
   if(body==null)return;
   var y=RigidbodyConstraints2D.FreezePositionY;
   if(freeze) {if((body.constraints&y)==0){added|=y;body.constraints|=y;}}
   else if((added&y)!=0){body.constraints&=~y;added&=~y;}
  }
  public void Release() {
   var previous=body;var removed=added;var restoreGravity=ownsGravity;var oldGravity=gravity;
   body=null;added=0;ownsGravity=false;
   if(previous==null)return;
   previous.constraints &= ~removed;
   // A later owner may already have changed gravity (damage/transition). Keep it.
   if(restoreGravity && previous.gravityScale==0f)previous.gravityScale=oldGravity;
  }
 }
 internal sealed class LedgeLifecycle {
  internal enum Phase { Idle,Climbing,Settling }
  public Phase State {get;private set;}
  public float Age {get;private set;}
  public float Duration {get;private set;}
  float releasedAt;
  public bool Active => State==Phase.Climbing;
  public bool BlocksFocus => State!=Phase.Idle;
  public bool Begin(float duration) {
   if(State!=Phase.Idle||float.IsNaN(duration)||float.IsInfinity(duration)||duration<=0f)return false;
   Age=0;Duration=duration;State=Phase.Climbing;return true;
  }
  public void AdvanceTo(float age) {
   if(!Active||float.IsNaN(age)||float.IsInfinity(age)||age<Age||age>Duration)throw new ArgumentOutOfRangeException(nameof(age));
   Age=age;
  }
  public void Release(float now,bool settle) {
   State=settle?Phase.Settling:Phase.Idle;releasedAt=now;Age=0;Duration=0;
  }
  public void Settle(float now,bool grounded) {
   // Wait until a later physics observation; no freeze or input lock in this phase.
   // Failed landing cannot leave a permanent custom busy flag. Native CanFocus still checks ground.
   if(State==Phase.Settling && now>releasedAt && (grounded||now-releasedAt>=0.5f))State=Phase.Idle;
  }
 }
}
