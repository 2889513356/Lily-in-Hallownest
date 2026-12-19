// Source-reference ribbon motion. No Unity or presentation-scale dependency.
// EL asset/capture facts and reference-default limits: RIBBON_MOTION_CONTRACT.md
// in outputs/witch-motion-restoration-20261122-002609/evidence.
// UE reference: ParticleModules_Velocity.cpp:250-350; ParticleEmitterInstances.cpp:
// 1684-1736,2422-2442; ParticleTrail2EmitterInstance.cpp:99-175,225-246,888-981.
using System;
using System.Collections.Generic;

namespace LilyMod {
 internal static class WitchFlightRibbonMotion {
  internal const float SourceUnitsToHost = EleineProjectileMotion.UnitsPerSourceUnit;

  internal struct V3 {
   internal float X, Y, Z;
   internal V3(float x,float y,float z) { X=x;Y=y;Z=z; }
   internal static V3 Zero { get { return new V3(0,0,0); } }
   internal float Length { get { return (float)Math.Sqrt(X*X+Y*Y+Z*Z); } }
   internal V3 Normalized { get { float n=Length;return n>1e-8f?this/n:Zero; } }
   public static V3 operator +(V3 a,V3 b) {return new V3(a.X+b.X,a.Y+b.Y,a.Z+b.Z);}
   public static V3 operator -(V3 a,V3 b) {return new V3(a.X-b.X,a.Y-b.Y,a.Z-b.Z);}
   public static V3 operator *(V3 a,float f) {return new V3(a.X*f,a.Y*f,a.Z*f);}
   public static V3 operator /(V3 a,float f) {return a*(1/f);}
   internal static V3 Multiply(V3 a,V3 b) {return new V3(a.X*b.X,a.Y*b.Y,a.Z*b.Z);}
   internal static float Dot(V3 a,V3 b) {return a.X*b.X+a.Y*b.Y+a.Z*b.Z;}
   internal static V3 Cross(V3 a,V3 b) {return new V3(a.Y*b.Z-a.Z*b.Y,a.Z*b.X-a.X*b.Z,a.X*b.Y-a.Y*b.X);}
   public override string ToString() {return string.Format("({0:R},{1:R},{2:R})",X,Y,Z);}
  }

  // Columns are the three UE local axes expressed in fixed UE world axes.
  // UE world X=depth, Y=screen horizontal, Z=up. Do not treat this as host XY.
  internal struct Basis {
   internal V3 X,Y,Z;
   internal Basis(V3 x,V3 y,V3 z) {X=x;Y=y;Z=z;}
   internal V3 Rotate(V3 v) {return X*v.X+Y*v.Y+Z*v.Z;}
   internal static Basis Identity {get{return new Basis(new V3(1,0,0),new V3(0,1,0),new V3(0,0,1));}}
   internal static Basis CapturedRight {get{return new Basis(new V3(0,1,0),new V3(-1,0,0),new V3(0,0,1));}}
   // Source yaw/pitch with roll zero; retain the previous planar yaw at exactly
   // vertical instead of MakeFromX's arbitrary alternate-up roll. Native homing's
   // implementation is still an explicit assumption; caller may supply exact basis.
   internal static Basis FromSourceForward(V3 forward,float yawAtVertical=1.5707963267948966f) {
    V3 x=forward.Normalized;
    if(x.Length<1e-8f)throw new ArgumentException("A nonzero forward is required.");
    float planar=(float)Math.Sqrt(x.X*x.X+x.Y*x.Y);
    float yaw=planar>1e-8f?(float)Math.Atan2(x.Y,x.X):yawAtVertical;
    float pitch=(float)Math.Atan2(x.Z,planar);return FromSourceYawPitch(yaw,pitch);
   }
   internal static Basis FromSourceYawPitch(float yaw,float pitch) {
    float cy=(float)Math.Cos(yaw),sy=(float)Math.Sin(yaw),cp=(float)Math.Cos(pitch),sp=(float)Math.Sin(pitch);
    return new Basis(new V3(cp*cy,cp*sy,sp),new V3(-sy,cy,0),new V3(-sp*cy,-sp*sy,cp));
   }
   internal static Basis FromHostForward(float horizontal,float vertical,float horizontalSignAtVertical=1f) {
    return FromSourceForward(new V3(0,horizontal,vertical),horizontalSignAtVertical>=0?1.5707963267948966f:-1.5707963267948966f);
   }
  }

  // Shared reference identity is essential: both adjacent segments must reference
  // this same object, rather than copy A/B position and integrate each copy.
  internal sealed class Endpoint {
   internal int Id;
   internal float Lifetime, RelativeTime, TrailSpawnTime;
   internal V3 Position,BaseVelocity,Velocity,Tangent;
   internal int SpawnedTessellationPoints=1;
   internal bool JustSpawned;
   internal long LastIntegratedTick=long.MinValue;
   // UE KillParticles happens before the following tick's reset/update and uses >1.
   internal bool IsDeadAtTickStart {get{return RelativeTime>1f;}}
  }

  internal static V3 HostPointToSource(float hostX,float hostY,float sourceDepth=0) {
   return new V3(sourceDepth,hostX/SourceUnitsToHost,hostY/SourceUnitsToHost);
  }
  internal static V3 SourcePointToHostPlane(V3 p) {
   return new V3(p.Y*SourceUnitsToHost,p.Z*SourceUnitsToHost,0);
  }

  // sampleLocalVelocity is the full source XYZ value at current TICK emitter time.
  // All points in one MovementSpawnCount batch use the same emitter-time curve
  // sample. cachedSpawnBasis is Owner->EmitterToSimulation from UpdateTransforms,
  // NOT Spawn_Source's temporary (particle-source identity) component rotation.
  // partialSeconds is the source ribbon SpawnTime, not necessarily now-born.
  // postSpawnCorrection is InterpolationPercentage*(OldLocation-Location) only
  // if source PostSpawn's worldspace DistSquared>1 branch applies; otherwise zero.
  internal static Endpoint Spawn(int id,float life,V3 sourceOrigin,V3 localLocation,
      V3 sampleLocalVelocity,Basis cachedSpawnBasis,float partialSeconds,float trailSpawnTime,
      V3 postSpawnCorrection) {
   if(!(life>0)||partialSeconds<0)throw new ArgumentOutOfRangeException();
   V3 velocity=cachedSpawnBasis.Rotate(sampleLocalVelocity);
   return new Endpoint {
    Id=id,Lifetime=life,RelativeTime=partialSeconds/life,TrailSpawnTime=trailSpawnTime,
    Position=sourceOrigin+cachedSpawnBasis.Rotate(localLocation)+postSpawnCorrection+velocity*partialSeconds,
    BaseVelocity=velocity,Velocity=velocity,JustSpawned=true
   };
  }

  // One call per unique endpoint per source-equivalent tick. Returning false on a
  // repeated tick protects shared endpoints from segment-based duplicate updates.
  // Source flags: Absolute=false,bInWorldSpace=false,bApplyOwnerScale=false,local=false.
  // These native reference defaults are not represented as verified shipping CDOs.
  internal static bool StepUnique(Endpoint p,long tick,float dt,Basis currentBasis,
      bool legacySpawning,V3 worldPositionOffset) {
   if(dt<0||float.IsNaN(dt)||float.IsInfinity(dt))throw new ArgumentOutOfRangeException("dt");
   if(p.LastIntegratedTick==tick)return false;
   if(p.LastIntegratedTick>tick)throw new InvalidOperationException("Tick must increase.");
   p.LastIntegratedTick=tick;
   bool skip=p.JustSpawned&&!legacySpawning;
   p.Velocity=p.BaseVelocity; // ResetParticleParameters; never compound the multiplier.
   if(!skip)p.RelativeTime+=dt/p.Lifetime;
   float s=1-Clamp01(p.RelativeTime);
   V3 multiplierWorld=currentBasis.Rotate(new V3(0,s,4*s));
   p.Velocity=V3.Multiply(p.Velocity,multiplierWorld);
   if(!skip)p.Position+=p.Velocity*dt;
   p.Position+=worldPositionOffset;
   p.JustSpawned=false;
   return true;
  }

  // newestToOldest follows source START->GET_Next->END. Source recalculates AFTER
  // module updates/integration. It does not normalize these Hermite tangent vectors.
  internal static void RecalculateTangents(IList<Endpoint> newestToOldest) {
   int n=newestToOldest.Count;if(n<2)return;
   var first=newestToOldest[0];var second=newestToOldest[1];
   first.Tangent=CalculateTangent(first,second,first.TrailSpawnTime-second.TrailSpawnTime,first.SpawnedTessellationPoints);
   for(int i=1;i<n;i++) {
    var prev=newestToOldest[i-1];var curr=newestToOldest[i];
    if(i+1<n) {var next=newestToOldest[i+1];curr.Tangent=CalculateTangent(prev,next,curr.TrailSpawnTime-next.TrailSpawnTime,curr.SpawnedTessellationPoints);}
    else curr.Tangent=CalculateTangent(prev,curr,prev.TrailSpawnTime-curr.TrailSpawnTime,curr.SpawnedTessellationPoints);
   }
  }
  static V3 CalculateTangent(Endpoint prev,Endpoint next,float currentNextDelta,int spawnedPoints) {
   float d=prev.TrailSpawnTime-next.TrailSpawnTime;d=d==0?.0032f:Math.Abs(d);
   if(spawnedPoints<=0)throw new InvalidOperationException("Source spawned tessellation count must be positive.");
   return (prev.Position-next.Position)*(currentNextDelta/d/spawnedPoints);
  }

  internal static V3 Cubic(V3 p0,V3 t0,V3 p1,V3 t1,float a) {
   float a2=a*a,a3=a2*a;
   return p0*(2*a3-3*a2+1)+t0*(a3-2*a2+a)+p1*(-2*a3+3*a2)+t1*(a3-a2);
  }
  internal static V3 CubicDerivative(V3 p0,V3 t0,V3 p1,V3 t1,float a) {
   float a2=a*a;
   return p0*(6*a2-6*a)+t0*(3*a2-4*a+1)+p1*(-6*a2+6*a)+t1*(3*a2-2*a);
  }
  static float Clamp01(float t) {return t<0?0:t>1?1:t;}

  // Source reference defaults plus the asset's explicit overrides. Fields absent
  // in the cooked asset are REFERENCE CDO values, not a proved EL shipping CDO.
  internal sealed class RibbonSettings {
   internal float UnitScalar=100,SpawnPerUnit=10,MaxFrameDistance=100; // asset67
   internal float TangentSpawningScalar=20; // asset75
   internal bool SpawnInitialParticle=true; // asset75
   internal float DistanceTessellationStepSize=15,TangentTessellationScalar=5; // reference ctor
   internal bool EnableTangentDiffInterpScale=false; // reference zero-initialized CDO
   internal int MaxParticleInTrailCount=250; // asset75; driver must kill oldest before clamp
   internal bool SkipSpawnInterpolation=true; // source CVar r.Emitter.SkipRibbonSpawnInterp default1
  }

  // One instance per source trail. Last* advances on successful movement spawn,
  // not on every frame. ObserveSource implements the ordinary valid-particle path
  // of UpdateSourceData. Driver calls ResetSource on first/new source selection.
  internal sealed class MovementState {
   internal V3 LastPosition,CurrentPosition,LastTangent,CurrentTangent;
   internal float LastSpawnTime,TravelLeftover;
   internal bool Ready;
   internal void ResetSource(V3 position,float runningTime) {
    LastPosition=CurrentPosition=position;LastTangent=CurrentTangent=V3.Zero;
    LastSpawnTime=runningTime;Ready=true;
    // Deliberately do not silently reset TravelLeftover: reference source switching
    // does not reset SourceDistanceTraveled in UpdateSourceData's first-time path.
   }
   internal void ObserveSource(V3 position,float runningTime) {
    if(!Ready){ResetSource(position,runningTime);return;}
    CurrentPosition=position;float diff=runningTime-LastSpawnTime;
    CurrentTangent=diff!=0?(CurrentPosition-LastPosition)/diff:new V3(1,0,0);
   }
   internal MovementPlan Plan(float dt,float runningTime,int activeCount,RibbonSettings settings) {
    if(!Ready)throw new InvalidOperationException("Observe/reset source first.");
    if(dt<0||runningTime<LastSpawnTime)throw new ArgumentOutOfRangeException();
    var plan=new MovementPlan {State=this,DeltaTime=dt,RunningTime=runningTime,StartPosition=LastPosition,EndPosition=CurrentPosition,SkipSpawnInterpolation=settings.SkipSpawnInterpolation};
    V3 delta=CurrentPosition-LastPosition;float distance=delta.Length;
    if((settings.MaxFrameDistance>0&&distance>settings.MaxFrameDistance)||distance>1048576) {
     // Reference also zeros SpawnPerUnit's separate CurrentDistanceTravelled
     // payload; SourceDistanceTraveled (TravelLeftover here) is NOT that payload.
     LastPosition=CurrentPosition;plan.Discontinuity=true;return plan;
    }
    float tangentCheck=0;
    if(settings.TangentSpawningScalar>0) {
     if(activeCount==0)LastTangent=delta/(runningTime==0?1e-4f:runningTime);
     float divisor=runningTime-LastSpawnTime;if(divisor==0)divisor=1e-4f;
     var current=(delta/divisor).Normalized;var previous=LastTangent.Normalized;
     tangentCheck=(V3.Dot(current,previous)-1)*-.5f;
    }
    plan.StartTangent=LastTangent;plan.EndTangent=CurrentTangent;
    plan.SourceTimeSpan=runningTime-LastSpawnTime;
    float perUnit=settings.SpawnPerUnit/settings.UnitScalar;
    if(distance>0&&perUnit>=0) {
     float amount=(distance+TravelLeftover)*perUnit+tangentCheck*settings.TangentSpawningScalar;
     plan.Count=settings.SpawnInitialParticle&&activeCount==0&&amount<1?1:(int)Math.Floor(amount);
     plan.Count=Math.Max(0,plan.Count);
     // Exact reference formula, including its UnitScalar subtraction. Do NOT
     // replace with Count/perUnit or a conventional fixed-step residual scheme.
     TravelLeftover=Math.Max(0,distance+TravelLeftover-plan.Count*settings.UnitScalar);
    }
    return plan;
   }
  }

  internal struct SpawnSample {
   internal V3 Position,Tangent;
   internal float PartialSeconds,TrailSpawnTime,SpawnDelta,InterpolationPercentage;
   internal int SpawnedTessellationPoints;
  }
  internal sealed class MovementPlan {
   internal MovementState State;
   internal V3 StartPosition,EndPosition,StartTangent,EndTangent;
   internal float RunningTime,DeltaTime,SourceTimeSpan;
   internal int Count;
   internal bool Discontinuity;
   internal bool SkipSpawnInterpolation;
   // If capacity handling changes Count, assign the FINAL count before Sample.
   // Source kills old particles first, then clamps Count to MaxParticles-active.
   internal SpawnSample Sample(int oldestFirstIndex) {
    if(Count<=0||oldestFirstIndex<0||oldestFirstIndex>=Count)throw new ArgumentOutOfRangeException();
    float inv=1f/Count,t=inv;for(int i=0;i<oldestFirstIndex;i++)t+=inv;t=Clamp01(t);
    V3 t0=StartTangent*SourceTimeSpan,t1=EndTangent*SourceTimeSpan;
    return new SpawnSample {
     Position=Cubic(StartPosition,t0,EndPosition,t1,t),
     Tangent=CubicDerivative(StartPosition,t0,EndPosition,t1,t)*inv,
     PartialSeconds=DeltaTime-oldestFirstIndex*(DeltaTime/Count),
     TrailSpawnTime=RunningTime-SourceTimeSpan*(1-t),
     SpawnDelta=SourceTimeSpan*t,InterpolationPercentage=SkipSpawnInterpolation?0:1-(oldestFirstIndex+1)/(float)Count,
     SpawnedTessellationPoints=Count
    };
   }
   internal void CommitSuccessfulMovementSpawn() {
    if(Count<=0)return;
    State.LastPosition=EndPosition;State.LastTangent=EndTangent;State.LastSpawnTime=RunningTime;
   }
  }
  internal static V3 PostSpawnCorrection(V3 oldOwnerPosition,V3 currentOwnerPosition,SpawnSample sample) {
   var delta=oldOwnerPosition-currentOwnerPosition;
   return V3.Dot(delta,delta)>1?delta*sample.InterpolationPercentage:V3.Zero;
  }

  // DetermineVertexAndTriangleCount equivalent for one adjacent pair. Ref engine
  // cvar caps default to MAX_TRAIL_INDICES; supply them explicitly if overridden.
  internal static int RenderingInterpolationCount(Endpoint a,Endpoint b,RibbonSettings settings,
      int maxDistanceTessellation=65535,int maxTangentTessellation=65535) {
   float check=(V3.Dot(a.Tangent.Normalized,b.Tangent.Normalized)-1)*-.5f;
   float distance=(a.Position-b.Position).Length;
   float d=Math.Abs(settings.DistanceTessellationStepSize)>1e-8f?distance/settings.DistanceTessellationStepSize:0;
   if(settings.EnableTangentDiffInterpScale&&check<.5f)d*=2*Math.Max(0,Math.Min(.5f,check));
   int count=Math.Min((int)d,maxDistanceTessellation)+Math.Min((int)(check*settings.TangentTessellationScalar),maxTangentTessellation);
   return Math.Max(1,count);
  }

  // Source FillVertexData emits the newest/head point once, then samples each
  // older endpoint's interval in this order. WeightTowardNewer is also the exact
  // linear weight for endpoint color, dynamic parameter, width and camera-Up.
  // Do not recompute a nonlinear material curve at a linearly interpolated age.
  internal struct RenderCenterSample {internal V3 Position;internal float WeightTowardNewer;}
  internal static RenderCenterSample RenderInterval(Endpoint newer,Endpoint older,
      int interpolationCount,int emittedIndexFromNewer) {
   if(interpolationCount<=0||emittedIndexFromNewer<0||emittedIndexFromNewer>=interpolationCount)throw new ArgumentOutOfRangeException();
   float t=(1f/interpolationCount)*(interpolationCount-1-emittedIndexFromNewer);
   return new RenderCenterSample {Position=Cubic(older.Position,older.Tangent,newer.Position,newer.Tangent,t),WeightTowardNewer=t};
  }
 }
}
