using System;
using System.Collections.Generic;
using System.Linq;
using LilyMod;
using HutongGames.PlayMaker;
// Production sources + deterministic host stubs. NOT a live PlayMaker/game test.
namespace HarmonyLib {}
namespace UnityEngine {
 public static class Time {public static double timeAsDouble;public static float deltaTime=.016f;}
 public class Transform {public PlayMakerFSM Fsm;public T[] GetComponents<T>(){return new[]{(T)(object)Fsm};}}
}
namespace HutongGames.PlayMaker {
 public class FsmStateAction {public Fsm Fsm;public virtual void Init(FsmState s){Fsm=s.Fsm;}public virtual void OnEnter(){}public virtual void OnUpdate(){}public virtual void OnExit(){}}
 public class FsmTransition {public string EventName,ToState;public FsmState ToFsmState;}
 public class FsmState {public string Name;public Fsm Fsm;public FsmStateAction[] Actions;public FsmTransition[] Transitions=Array.Empty<FsmTransition>();}
 public class Fsm {public TestFsmVariables Variables=new TestFsmVariables();public string LastEvent;public Action<string> EventHandler;public void Event(string e){LastEvent=e;EventHandler?.Invoke(e);}}
}
public class TestFsmBool {public bool Value=true;}
public class TestFsmInt {public int Value;} public class TestFsmVariables {public TestFsmInt Amount=new TestFsmInt();public TestFsmInt FindFsmInt(string n){return Amount;}public TestFsmBool Repeat=new TestFsmBool();public TestFsmBool FindFsmBool(string n){return n=="Didnt Hit Full HP"?Repeat:null;}}
public class PlayMakerFSM {public string FsmName="Spell Control",ActiveStateName="Inactive";public FsmState[] FsmStates;public Fsm Fsm=new Fsm();public TestFsmVariables FsmVariables=new TestFsmVariables();public void SendEvent(string e){Fsm.Event(e);}}
public class GameManager {public static GameManager instance=new GameManager();public PlayMakerFSM soulOrb_fsm=new PlayMakerFSM();}
public class PlayerData {public static PlayerData instance=new PlayerData();public int Cost=33,Soul=99,health=1,CurrentMaxHealth=9;public int GetInt(string n){return n=="focusMP_amount"?Cost:Soul;}}
public class HeroController {public bool Allowed=true;public bool CanFocus(){return Allowed;}public int Stopped,Drained;public Action OnStopDrain;public void StopMPDrain(){OnStopDrain?.Invoke();Stopped++;}public void TakeMP(int n){Drained+=n;PlayerData.instance.Soul-=n;}}
public class Animation {public float Duration=1.5f;}
public class AnimData {public bool Missing;public Animation FindAnimation(string n){return Missing?null:new Animation();}}
public class Track {public float MixDuration,TrackTime;}
public class AnimState {public Track T=new Track();public Track GetCurrent(int n){return T;}}
// Type names intentionally match native action classes; identity is checked.
public class SetFloatValue:FsmStateAction{}public class SetBoolValue:FsmStateAction{}public class CallMethodProper:FsmStateAction{}
public class SendMessage:FsmStateAction{}public class SetVelocity2d:FsmStateAction{}public class ListenForCast:FsmStateAction{}
public class GetPosition:FsmStateAction{}public class GetPlayerDataInt:FsmStateAction{}public class SetVector3Value:FsmStateAction{}public class FadeAudio:FsmStateAction{}
public class VibrationPlayerStop:FsmStateAction{}public class SendEventByName:FsmStateAction{}public class SetParticleEmissionRate:FsmStateAction{}
public class SetFsmBool:FsmStateAction{}public class Wait:FsmStateAction{}public class Tk2dPlayAnimation:FsmStateAction{}
public class Tk2dPlayAnimationWithEvents:FsmStateAction{}public class iTweenMoveBy:FsmStateAction{}public class SpawnObjectFromGlobalPool:FsmStateAction{}
namespace LilyMod {
 public static class ModLog {public static void Info(string s){}public static void Error(string s){}}
 public partial class LilyActor {
  public bool isActiveAndEnabled=true,PoundActive,LedgeClimbing,WallGrabbing,LedgeSettling,Sitting;
  bool legacyAttackWindow;public bool KnightControlled;public double KnightAttackLockUntil,KnightMoveLockUntil;public int KnightCancels;
  public bool AttackWindowActive {get=>KnightControlled?UnityEngine.Time.timeAsDouble<KnightMoveLockUntil:legacyAttackWindow;set=>legacyAttackWindow=value;}
  public bool ExclusiveAttackLocked=>KnightControlled?UnityEngine.Time.timeAsDouble<KnightAttackLockUntil:AttackWindowActive;
  void CancelKnightCombat(){if(!KnightControlled)return;KnightCancels++;KnightControlled=false;KnightAttackLockUntil=KnightMoveLockUntil=0;}
  public bool TraversalOwnsMovement => LedgeClimbing||WallGrabbing||LedgeSettling;
  public Dictionary<string,bool> Flags=new Dictionary<string,bool>{{"onGround",true}};
  UnityEngine.Transform _hero;AnimData _data=new AnimData();AnimState _state=new AnimState();string _curAnim;float _landTimer;
  public HeroController Hero=new HeroController();
  object Obj(){return Hero;}bool CS(string n){return Flags.TryGetValue(n,out bool b)&&b;}bool IsSitting(){return Sitting;}
  public void Setup(PlayMakerFSM f){_hero=new UnityEngine.Transform{Fsm=f};}
  public void Install(){InstallHealing();}public void Restore(){RestoreHealing();}
  public bool Begin(){return BeginELHeal();}public int Tick(){return TickELHeal();}public void End(){EndELHeal();}
  public void UpdateTest(){UpdateHealing();}public LilyHealTimeline Clock=>healClock;
  public string AnimationName=>healAnimation;public void Missing(){_data.Missing=true;}
  public float Sync(){_curAnim=healAnimation;SyncHealAnimation();return _state.T.TrackTime;}
 }
}

namespace LilyMod {
 public sealed class LilyVitals {
  public static LilyVitals Instance=new LilyVitals();
  public readonly LilyVitalModel Model=new LilyVitalModel();
  public bool CanHeal=>Model.CanHeal(PlayerData.instance.health,PlayerData.instance.CurrentMaxHealth);
  public Action BeforeConsumeFlower;
  public bool ConsumeFlower(){BeforeConsumeFlower?.Invoke();return Model.ConsumeForHeal(PlayerData.instance.health,PlayerData.instance.CurrentMaxHealth)>0;}
 }
}
