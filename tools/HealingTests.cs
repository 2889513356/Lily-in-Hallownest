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
 public class Fsm {public string LastEvent;public Action<string> EventHandler;public void Event(string e){LastEvent=e;EventHandler?.Invoke(e);}}
}
public class TestFsmBool {public bool Value=true;}
public class TestFsmVariables {public TestFsmBool Repeat=new TestFsmBool();public TestFsmBool FindFsmBool(string n){return n=="Didnt Hit Full HP"?Repeat:null;}}
public class PlayMakerFSM {public string FsmName="Spell Control",ActiveStateName="Inactive";public FsmState[] FsmStates;public Fsm Fsm=new Fsm();public TestFsmVariables FsmVariables=new TestFsmVariables();public void SendEvent(string e){Fsm.Event(e);}}
public class GameManager {public static GameManager instance=new GameManager();public PlayMakerFSM soulOrb_fsm=new PlayMakerFSM();}
public class PlayerData {public static PlayerData instance=new PlayerData();public int Cost=33,Soul=99;public int GetInt(string n){return n=="focusMP_amount"?Cost:Soul;}}
public class HeroController {public int Stopped,Drained;public Action OnStopDrain,OnTakeMP;public void StopMPDrain(){OnStopDrain?.Invoke();Stopped++;}public void TakeMP(int n){OnTakeMP?.Invoke();Drained+=n;PlayerData.instance.Soul-=n;}}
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
class HealingTests {
 static int count;static void Check(bool b,string n){count++;if(!b)throw new Exception(n);}
 static FsmState State(PlayMakerFSM f,string name,params FsmStateAction[] a){return new FsmState{Name=name,Fsm=f.Fsm,Actions=a};}
 static PlayMakerFSM Fixture(){
  var f=new PlayMakerFSM();
  f.FsmStates=new[]{
   State(f,"Focus Start",new SetFloatValue(),new SetBoolValue(),new CallMethodProper(),new GetPosition(),new SendMessage(),new SetVelocity2d(),new Tk2dPlayAnimation(),new ListenForCast(),new Wait()),
   State(f,"Focus",new GetPlayerDataInt(),new SetBoolValue(),new iTweenMoveBy(),new CallMethodProper(),new ListenForCast()),
   State(f,"Focus Heal",new CallMethodProper(),new CallMethodProper(),new GetPlayerDataInt(),new Tk2dPlayAnimation(),new SpawnObjectFromGlobalPool(),new Wait()),
   State(f,"Focus Cancel",new CallMethodProper(),new SetFsmBool(),new Tk2dPlayAnimationWithEvents()),
   State(f,"Focus Get Finish",new CallMethodProper(),new SetBoolValue(),new Tk2dPlayAnimationWithEvents(),new Wait()),
   State(f,"Spore Cloud",new SetBoolValue()),State(f,"Set HP Amount",new SetFloatValue()),State(f,"Regain Control",new SendMessage()),
   State(f,"Button Down",new ListenForCast(),new SetBoolValue()),State(f,"Can Focus?",new SetBoolValue())};
  f.FsmStates[0].Transitions=new[]{new FsmTransition{EventName="FINISHED",ToState="Set Focus Speed"}};
  f.FsmStates[1].Transitions=new[]{new FsmTransition{EventName="BUTTON UP",ToState="Grace Check"},new FsmTransition{EventName="LEFT GROUND",ToState="Grace Check"},new FsmTransition{EventName="FOCUS COMPLETED",ToState="Spore Cloud"}};
  f.FsmStates[8].Transitions=new[]{new FsmTransition{EventName="BUTTON UP",ToState="Can Cast?"},new FsmTransition{EventName="FOCUS START",ToState="Can Focus?"}};
  foreach(var s in f.FsmStates)foreach(var t in s.Transitions)t.ToFsmState=f.FsmStates.FirstOrDefault(x=>x.Name==t.ToState)??State(f,t.ToState);
  return f;
 }
 static void Main(){
  KnightHealingAdmission();
  foreach(int fps in new[]{15,30,60,120,240})foreach(int cost in new[]{1,11,33,66}) {
   var t=new LilyHealTimeline();t.Begin(0,cost);int spent=0,commits=0;
   for(int frame=0;frame<=fps*2;frame++){double now=(double)frame/fps;int due=t.DrainDue(now);Check(due>=0,"nonnegative drain");t.RecordDrain(due);spent+=due;bool heal=t.TryCommit(now);if(heal)commits++;if(now<1)Check(!heal,"no early healing");if(now<1.5)Check(!t.Complete(now),"no early recovery end");}
   Check(spent==cost&&commits==1,"exact cost and one commit per heal");Check(t.Complete(2),"recovery completes");t.Cancel();Check(!t.Active&&!t.TryCommit(3)&&t.DrainDue(3)==0,"cancel no late heal");
  }
  foreach(double cancel in new[]{0,.1,.5,.999999}){var t=new LilyHealTimeline();t.Begin(0,33);t.RecordDrain(t.DrainDue(cancel));t.Cancel();Check(!t.TryCommit(10),"cancel before heal");t.Begin(20,33);Check(t.DrainDue(20)==0&&!t.Committed,"new attempt resets");}
  var f=Fixture();var originals=f.FsmStates.ToDictionary(s=>s.Name,s=>s.Actions);var a=new LilyActor();a.Setup(f);a.Install();
  Check(f.FsmStates[0].Transitions[0].ToState=="Spore Cloud","native HP chain retained");
  Check(ReferenceEquals(f.FsmStates[0].Transitions[0].ToFsmState,f.FsmStates[5]),"runtime cache points to native HP chain, not old focus speed");
  foreach(var t in f.FsmStates[1].Transitions.Take(2))Check(ReferenceEquals(t.ToFsmState,f.FsmStates[3]),"runtime cancel bypasses old grace path");
  Check(f.FsmStates[0].Actions.OfType<GetPosition>().Single()==originals["Focus Start"].OfType<GetPosition>().Single(),"camera start Z capture retained");
  Check(f.FsmStates[1].Transitions[0].ToState=="Focus Cancel","no stale native grace");
  var tap=f.FsmStates[8].Transitions.Single(t=>t.EventName=="BUTTON UP");
  Check(tap.ToState=="Can Focus?"&&ReferenceEquals(tap.ToFsmState,f.FsmStates[9]),"short press enters recovery instead of disabled spell");
  Check(f.FsmStates[8].Transitions.Single(t=>t.EventName=="FOCUS START").ToState=="Can Focus?","held cast keeps recovery entry");
  foreach(var s in f.FsmStates.Take(2))Check(!s.Actions.Any(x=>x is ListenForCast),"release cannot cancel in-progress recovery");
  Check(!LilyActor.CastHeld,"missing host input safely reads as released");
  bool castHeld=false;LilyActor.CastHeldProvider=()=>castHeld;
  Check(!LilyActor.CastHeld,"tap reads released");castHeld=true;Check(LilyActor.CastHeld,"hold reads pressed");castHeld=false;
  LilyActor.CastHeldProvider=null;Check(!LilyActor.CastHeld,"provider reset is safe");
  Check(ReferenceEquals(originals["Set HP Amount"],f.FsmStates[6].Actions),"native charm amount logic untouched");
  Check(ReferenceEquals(originals["Spore Cloud"],f.FsmStates[5].Actions),"native charm effect logic untouched");
  Check(f.FsmStates[2].Actions.OfType<CallMethodProper>().SequenceEqual(originals["Focus Heal"].OfType<CallMethodProper>()),"original AddHealth and StopMPDrain actions retained");
  foreach(var s in f.FsmStates.Take(5))Check(!s.Actions.Any(x=>x is Wait||x is Tk2dPlayAnimation||x is Tk2dPlayAnimationWithEvents||x is iTweenMoveBy),"no old animation/timer/zoom");
  var installed=f.FsmStates[0].Actions;a.Install();Check(ReferenceEquals(installed,f.FsmStates[0].Actions),"idempotent install");
  UnityEngine.Time.timeAsDouble=100;PlayerData.instance.Soul=99;Check(a.Begin(),"begin valid heal");Check(a.AnimationName=="ACTION/recovery","correct ground clip");
  UnityEngine.Time.timeAsDouble=100.5;Check(a.Tick()==0&&a.Hero.Drained==16,"partial drain no healing");
  Check(Math.Abs(a.Sync()-.5f)<.0001f,"animation time synchronized");
  UnityEngine.Time.timeAsDouble=101;Check(a.Tick()==1&&a.Hero.Drained==33,"heal at exactly one second");Check(a.Tick()==0,"not repeated same frame");
  UnityEngine.Time.timeAsDouble=101.49;Check(!a.Clock.Complete(UnityEngine.Time.timeAsDouble),"recovery tail retained");
  UnityEngine.Time.timeAsDouble=101.5;Check(a.Clock.Complete(UnityEngine.Time.timeAsDouble),"full animation duration");a.End();
  foreach(string flag in new[]{"dead","recoiling","hazardDeath","hazardRespawning","transitioning","dashing","shadowDashing"}){a.Flags[flag]=true;Check(!a.Begin(),"reject interrupted start "+flag);a.Flags[flag]=false;}
  PlayerData.instance.Soul=32;Check(!a.Begin(),"insufficient soul rejected");PlayerData.instance.Soul=99;
  a.Begin();a.Flags["recoiling"]=true;Check(a.Tick()==-1,"hurt cancels before commit");a.Flags["recoiling"]=false;a.End();
  a.Begin();UnityEngine.Time.deltaTime=0;UnityEngine.Time.timeAsDouble+=.5;int before=a.Hero.Drained;Check(a.Tick()==0&&a.Hero.Drained==before,"paused no drain");UnityEngine.Time.deltaTime=.016f;a.End();
  a.Flags["swimming"]=true;a.Begin();Check(a.AnimationName=="ACTION/recovery_dive","correct water clip");a.End();a.Flags["swimming"]=false;
  a.Begin();f.ActiveStateName="Reset Cam Zoom";a.UpdateTest();Check(!a.HealingActive,"external state exit clears clock");
  var charge=f.FsmStates[0].Actions.Last();UnityEngine.Time.timeAsDouble=200;charge.OnEnter();UnityEngine.Time.timeAsDouble=201;charge.OnUpdate();Check(f.Fsm.LastEvent=="FINISHED"&&a.Clock.Committed,"charge hands off once");charge.OnExit();Check(a.HealingActive,"handoff preserves recovery");
  var recovery=f.FsmStates[2].Actions.Last();recovery.OnEnter();a.Flags["recoiling"]=true;recovery.OnUpdate();Check(f.Fsm.LastEvent=="FSM CANCEL"&&!a.HealingActive,"hurt recovery cannot restart heal");a.Flags["recoiling"]=false;
  PlayerData.instance.Soul=99;UnityEngine.Time.timeAsDouble=300;a.Begin();recovery.OnEnter();
  UnityEngine.Time.timeAsDouble=301;Check(a.Tick()==1,"repeat scenario commits initial heal");
  int completedEvents=0;f.Fsm.EventHandler=e=>{if(e=="WAIT"){completedEvents++;charge.OnEnter();}};
  UnityEngine.Time.timeAsDouble=301.5;recovery.OnUpdate();recovery.OnExit();recovery.OnUpdate();
  Check(completedEvents==1&&a.HealingActive&&!a.Clock.Committed,"outgoing recovery does not clear synchronous next charge");
  Check(a.Clock.Age(UnityEngine.Time.timeAsDouble)==0,"new cycle gets full recovery timeline");
  f.Fsm.EventHandler=null;a.End();
  Check(f.FsmStates[1].Actions.OfType<SetBoolValue>().SequenceEqual(originals["Focus"].OfType<SetBoolValue>()),"repeat restores native Focusing flag");
  var repeatCharge=f.FsmStates[1].Actions.Last();
  for(int round=0;round<100;round++){
   PlayerData.instance.Soul=99;UnityEngine.Time.timeAsDouble=400+round*2;f.FsmVariables.Repeat.Value=true;
   repeatCharge.OnEnter();double start=UnityEngine.Time.timeAsDouble;int events=0;
   f.Fsm.EventHandler=e=>{if(e=="FOCUS COMPLETED")events++;};
   UnityEngine.Time.timeAsDouble=start+1;repeatCharge.OnUpdate();repeatCharge.OnUpdate();
   Check(events==1&&a.Clock.Committed,"held charge commits once");repeatCharge.OnExit();recovery.OnEnter();
   UnityEngine.Time.timeAsDouble=start+1.5;int next=0;
   f.Fsm.EventHandler=e=>{if(e=="WAIT"){next++;repeatCharge.OnEnter();}};
   recovery.OnUpdate();recovery.OnExit();recovery.OnUpdate();
   Check(next==1&&a.HealingActive&&!a.Clock.Committed,"held repeat remains active after prior recovery exit");
   Check(f.FsmVariables.Repeat.Value,"successful repeat does not disable holding");f.Fsm.EventHandler=null;a.End();
  }
  var finish=f.FsmStates[3].Actions.Last();
  foreach(string cause in new[]{"soul","attack","air","hurt"}){
   PlayerData.instance.Soul=cause=="soul"?0:99;a.AttackWindowActive=cause=="attack";a.Flags["onGround"]=cause!="air";a.Flags["recoiling"]=cause=="hurt";
   f.FsmVariables.Repeat.Value=true;int cancels=0,exits=0,restarts=0;
   f.Fsm.EventHandler=e=>{if(e=="BUTTON UP"){cancels++;repeatCharge.OnExit();finish.OnEnter();}if(e=="ANIM END"){exits++;if(f.FsmVariables.Repeat.Value)restarts++;}};
   repeatCharge.OnEnter();Check(cancels==0&&!f.FsmVariables.Repeat.Value,"failed begin does not synchronously recurse: "+cause);
   repeatCharge.OnUpdate();repeatCharge.OnUpdate();Check(cancels==1&&exits==0,"failure reaches cleanup only once: "+cause);
   finish.OnUpdate();finish.OnUpdate();Check(exits==1&&restarts==0&&!a.HealingActive,"held cancellation releases control without restart: "+cause);
   f.Fsm.EventHandler=null;a.AttackWindowActive=false;a.Flags["onGround"]=true;a.Flags["recoiling"]=false;
  }
  PlayerData.instance.Soul=99;f.FsmVariables.Repeat.Value=true;finish.OnEnter();f.Fsm.LastEvent=null;UnityEngine.Time.deltaTime=0;finish.OnUpdate();Check(f.Fsm.LastEvent==null,"paused finish does not switch states");UnityEngine.Time.deltaTime=.016f;finish.OnUpdate();Check(f.Fsm.LastEvent=="ANIM END","finish resumes after pause");
  PlayerData.instance.Soul=99;a.Begin();a.Restore();Check(f.Fsm.LastEvent=="FSM CANCEL","disable cancels live focus");foreach(var s in f.FsmStates)Check(ReferenceEquals(s.Actions,originals[s.Name]),"original actions restored");Check(f.FsmStates[0].Transitions[0].ToState=="Set Focus Speed"&&f.FsmStates[1].Transitions[0].ToState=="Grace Check"&&f.FsmStates[8].Transitions[0].ToState=="Can Cast?","transitions restored including tap entry");
  Check(f.FsmStates[0].Transitions[0].ToFsmState.Name=="Set Focus Speed"&&f.FsmStates[1].Transitions[0].ToFsmState.Name=="Grace Check","native runtime targets restored on disable");
  PlayerData.instance.Soul=99;
  a.WallGrabbing=true;Check(!a.Begin(),"wall ownership blocks heal before charging");a.WallGrabbing=false;
  a.LedgeClimbing=true;Check(!a.Begin(),"ledge ownership blocks heal before charging");a.LedgeClimbing=false;
  a.LedgeSettling=true;Check(!a.Begin(),"settling blocks stale grounded focus");a.LedgeSettling=false;
  Check(a.Begin(),"heal allowed once traversal released");a.End();
  // Real soul budget across consecutive cycles (the earlier loop reset soul each round).
  var held=new LilyActor();var hf=Fixture();held.Setup(hf);held.Install();
  var hc=hf.FsmStates[1].Actions.Last();var hr=hf.FsmStates[2].Actions.Last();var hfinish=hf.FsmStates[3].Actions.Last();
  int drainEvents=0,displaySoul=99;PlayerData.instance.Soul=99;PlayerData.instance.Cost=33;
  GameManager.instance.soulOrb_fsm.Fsm.EventHandler=e=>{Check(e=="MP DRAIN","focus never sends spell MP LOSE");drainEvents++;displaySoul--;};
  for(int round=0;round<3;round++){
   UnityEngine.Time.timeAsDouble=1000+round*2;hc.OnEnter();Check(held.HealingActive,"consecutive charge begins with remaining budget");
   UnityEngine.Time.timeAsDouble+=1;hc.OnUpdate();Check(held.Clock.Committed,"consecutive charge commits");hc.OnExit();hr.OnEnter();
   UnityEngine.Time.timeAsDouble+=.5;hr.OnUpdate();hr.OnExit();
   Check(PlayerData.instance.Soul==99-33*(round+1),"exact cumulative HK soul cost");Check(displaySoul==PlayerData.instance.Soul,"display matches actual soul after every heal");
  }
  Check(drainEvents==99&&!held.HealingActive,"all 99 individual drains notify soul orb");
  hc.OnEnter();hc.OnUpdate();Check(hf.Fsm.LastEvent=="BUTTON UP"&&!held.HealingActive,"empty budget cancels fourth heal without stale busy");
  hfinish.OnEnter();hfinish.OnUpdate();Check(hf.Fsm.LastEvent=="ANIM END","empty budget cleanup releases through native exit");
  PlayerData.instance.Soul=33;UnityEngine.Time.timeAsDouble=1010;hc.OnEnter();Check(held.HealingActive,"soul refill permits healing again");held.End();
  GameManager.instance.soulOrb_fsm.Fsm.EventHandler=null;
  var bad=new LilyActor();var bf=Fixture();bad.Setup(bf);bad.Missing();var ba=bf.FsmStates[0].Actions;bad.Install();Check(ReferenceEquals(ba,bf.FsmStates[0].Actions),"missing source animation leaves native focus intact");
  Console.WriteLine("HEALING HARNESS PASS: "+count+" checks. Production timeline/integration with host stubs; live PlayMaker/game acceptance still required.");
 }
 static void KnightHealingAdmission(){
  var a=new LilyActor();a.Setup(Fixture());a.Install();
  PlayerData.instance.Cost=33;PlayerData.instance.Soul=99;UnityEngine.Time.deltaTime=.016f;
  a.KnightControlled=true;a.KnightAttackLockUntil=100;a.KnightMoveLockUntil=100.25;
  UnityEngine.Time.timeAsDouble=99.999;
  Check(a.ExclusiveAttackLocked&&a.AttackWindowActive,"host double independently exposes active knight attack and move locks");
  Check(!a.Begin()&&a.KnightControlled&&a.KnightCancels==0&&!a.HealingActive,"heal rejects just before attack unlock without cancelling knight");
  Check(PlayerData.instance.Soul==99&&a.Hero.Drained==0&&a.Hero.Stopped==0,"attack-lock rejection leaves resources and drain state untouched");
  UnityEngine.Time.timeAsDouble=100;PlayerData.instance.Soul=32;
  Check(!a.ExclusiveAttackLocked&&a.AttackWindowActive,"exact attack unlock permits admission while move lock still runs");
  Check(!a.Begin()&&a.KnightControlled&&a.KnightCancels==0&&!a.HealingActive,"insufficient soul at open attack gate does not cancel knight");
  Check(PlayerData.instance.Soul==32&&a.Hero.Drained==0&&a.Hero.Stopped==0,"insufficient soul does not alter resources or native drain state");
  PlayerData.instance.Soul=33;
  a.Hero.OnStopDrain=()=>Check(!a.KnightControlled&&a.KnightCancels==1,"successful heal cancels knight before taking native focus ownership");
  a.Hero.OnTakeMP=()=>Check(!a.KnightControlled&&a.KnightCancels==1,"soul spending occurs only after knight cancellation");
  Check(a.Begin()&&a.HealingActive&&!a.KnightControlled&&a.KnightCancels==1,"heal starts at exact attack unlock despite unfinished movement lock");
  Check(PlayerData.instance.Soul==33&&a.Hero.Drained==0,"successful begin cancels knight without prematurely spending soul");
  UnityEngine.Time.timeAsDouble=101;
  Check(a.Tick()==1&&PlayerData.instance.Soul==0&&a.Hero.Drained==33&&a.KnightCancels==1,"successful heal spends exact cost once after source heal delay");
  a.Hero.OnStopDrain=null;a.Hero.OnTakeMP=null;a.End();a.Restore();PlayerData.instance.Soul=99;
 }
}
