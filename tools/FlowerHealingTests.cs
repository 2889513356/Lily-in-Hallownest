using System;using System.Linq;using LilyMod;using HutongGames.PlayMaker;
class FlowerHealingTests {
 static int checks;static void Check(bool v,string message){checks++;if(!v)throw new Exception(message);}
 static PlayMakerFSM Fixture(){var f=new PlayMakerFSM();f.FsmStates=new[]{"Focus Start","Focus","Focus Heal","Focus Cancel","Focus Get Finish","Spore Cloud","Set HP Amount","Regain Control","Can Focus?","Full HP?","Can Cast?","Can Cast? QC","Button Down"}.Select(n=>new FsmState{Name=n,Fsm=f.Fsm,Actions=new FsmStateAction[]{new CallMethodProper(),new SetBoolValue()}}).ToArray();f.FsmStates[0].Transitions=new[]{new FsmTransition{EventName="FINISHED",ToState="Set Focus Speed",ToFsmState=new FsmState{Name="Set Focus Speed"}}};f.FsmStates[1].Transitions=new[]{new FsmTransition{EventName="BUTTON UP",ToState="Grace Check",ToFsmState=new FsmState{Name="Grace Check"}},new FsmTransition{EventName="LEFT GROUND",ToState="Grace Check",ToFsmState=new FsmState{Name="Grace Check"}}};f.FsmStates[12].Transitions=new[]{new FsmTransition{EventName="BUTTON UP",ToState="Can Cast?",ToFsmState=new FsmState{Name="Can Cast?"}},new FsmTransition{EventName="FOCUS START",ToState="Can Focus?",ToFsmState=new FsmState{Name="Can Focus?"}}};return f;}
 static void Main(){
  KnightFlowerHealingAdmission();
  for(int reserve=0;reserve<=120;reserve++){var m=new LilyVitalModel();m.Restore(4,reserve);Check(m.Capacity==1+Math.Min(3,reserve/33),"capacity mapping");Check(m.Flowers==m.Capacity,"restore clamp");}
  for(int cap=0;cap<4;cap++)for(int soul=0;soul<500;soul++){var m=new LilyVitalModel();m.Restore(0,cap*33);int remainder=soul;while(m.Convert(ref remainder)){}Check(m.Flowers==Math.Min(cap+1,soul/99),"conversion capacity");Check(remainder==soul-m.Flowers*99,"no lost conversion budget");}
  for(int hp=0;hp<=9;hp++){var m=new LilyVitalModel();m.Restore(4,99);int n=m.ConsumeForHeal(hp,9);Check(n==(hp>0&&hp<9?Math.Min(3,9-hp):0),"three masks with full/dead guard");Check(m.Flowers==(n>0?3:4),"one flower only");}
  for(int masks=1;masks<=12;masks++)Check(Math.Abs(LilyVitalModel.BarWidth(masks,832)-832*masks/9f)<.001f,"fixed segment width");
  var a=new LilyActor();var f=Fixture();var originals=f.FsmStates.ToDictionary(x=>x.Name,x=>x.Actions);a.Setup(f);a.Install();
  FsmStateAction Gate(string name)=>f.FsmStates.Single(s=>s.Name==name).Actions.Last();
  void RunGate(string name){var g=Gate(name);g.OnEnter();g.OnUpdate();}
  var pd=PlayerData.instance;var v=LilyVitals.Instance;pd.Soul=0;pd.health=1;v.Model.Restore(4,99);
  var tapEntry=f.FsmStates.Single(s=>s.Name=="Button Down").Transitions.Single(t=>t.EventName=="BUTTON UP");
  Check(tapEntry.ToState=="Can Focus?"&&ReferenceEquals(tapEntry.ToFsmState,f.FsmStates.Single(s=>s.Name=="Can Focus?")),"tap enters recovery instead of disabled spell");
  foreach(var n in new[]{"Focus Start","Focus"})Check(!f.FsmStates.Single(s=>s.Name==n).Actions.Any(x=>x is ListenForCast),"release cannot cancel in-progress recovery");
  a.PoundActive=true;RunGate("Can Focus?");Check(f.Fsm.LastEvent=="CANCEL","pound recovery owns input even on the ground");
  a.PoundActive=false;
  RunGate("Can Focus?");Check(f.Fsm.LastEvent=="FINISHED","zero soul permits flower healing");
  foreach(string name in new[]{"Can Cast?","Can Cast? QC"}){pd.Soul=99;RunGate(name);Check(f.Fsm.LastEvent=="CANCEL","native spells blocked");}
  a.Hero.Allowed=false;RunGate("Can Focus?");Check(f.Fsm.LastEvent=="CANCEL","native input safety retained");a.Hero.Allowed=true;
  for(int fps=15;fps<=240;fps+=15){
   v.Model.Restore(4,99);pd.health=1;pd.Soul=37;UnityEngine.Time.timeAsDouble=1000+fps*3;double start=UnityEngine.Time.timeAsDouble;Check(a.Begin(),"flower charge begins");int commits=0;
   for(int frame=0;frame<=fps;frame++){UnityEngine.Time.timeAsDouble=start+(double)frame/fps;int result=a.Tick();if(result==1)commits++;if(frame<fps)Check(v.Model.Flowers==4&&result==0,"no early consume");}
   Check(commits==1&&v.Model.Flowers==3&&pd.Soul==37&&a.Hero.Drained==0,"one flower at one second no soul loss");Check(a.Tick()==0&&v.Model.Flowers==3,"idempotent commit");RunGate("Set HP Amount");Check(f.Fsm.Variables.Amount.Value==3,"native AddHealth receives exactly three");UnityEngine.Time.timeAsDouble=start+1.5;Check(a.Clock.Complete(UnityEngine.Time.timeAsDouble),"original recovery duration");a.End();
  }
  foreach(double stop in new[]{0,.3,.999}){v.Model.Restore(1,0);pd.health=1;UnityEngine.Time.timeAsDouble=2000;Check(a.Begin(),"cancel setup");UnityEngine.Time.timeAsDouble+=stop;a.Flags["recoiling"]=true;Check(a.Tick()==-1&&v.Model.Flowers==1,"interrupt before heal retains flower");a.End();a.Flags["recoiling"]=false;}
  v.Model.Restore(4,99);pd.health=1;pd.CurrentMaxHealth=20;
  for(int round=0;round<4;round++){UnityEngine.Time.timeAsDouble=3000+round*2;Check(a.Begin(),"consecutive charge allowed");UnityEngine.Time.timeAsDouble+=1;Check(a.Tick()==1,"consecutive commit");pd.health+=3;UnityEngine.Time.timeAsDouble+=.5;a.End();Check(v.Model.Flowers==3-round,"consecutive flower budget");}
  Check(!a.Begin(),"empty flowers rejects next cycle");RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","exhausted cycle returns native cleanup");int soul2=99;Check(v.Model.Convert(ref soul2),"new soul refills one flower");Check(a.Begin(),"regained flower can heal again");a.End();
  v.Model.Restore(1,0);pd.health=pd.CurrentMaxHealth;Check(!a.Begin(),"full HP does not waste flowers");pd.health=1;UnityEngine.Time.deltaTime=0;var gate=Gate("Can Focus?");gate.OnEnter();f.Fsm.LastEvent=null;gate.OnUpdate();Check(f.Fsm.LastEvent==null,"paused gates do not progress");UnityEngine.Time.deltaTime=.016f;
  // Tap = one cycle. Held cast = consecutive cycles until resources run out.
  bool castHeld=false;LilyActor.CastHeldProvider=()=>castHeld;
  v.Model.Restore(4,99);pd.health=1;pd.CurrentMaxHealth=20;
  castHeld=false;RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","tap ends after exactly one recovery");
  castHeld=true;RunGate("Full HP?");Check(f.Fsm.LastEvent=="FINISHED","held cast chains another recovery");
  for(int round=0;round<4;round++){
   RunGate("Full HP?");Check(f.Fsm.LastEvent=="FINISHED","held chain gate "+round);
   UnityEngine.Time.timeAsDouble=5000+round*2;
   Check(a.Begin(),"held cycle begins "+round);
   UnityEngine.Time.timeAsDouble+=1;Check(a.Tick()==1,"held cycle commits "+round);
   pd.health+=3;UnityEngine.Time.timeAsDouble+=.5;a.End();
   Check(v.Model.Flowers==3-round,"held cycle spends one flower "+round);
  }
  RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","held cast stops when flowers run out");
  castHeld=false;v.Model.Restore(4,99);pd.health=1;
  RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","single tap never chains");
  castHeld=true;pd.health=pd.CurrentMaxHealth;RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","full HP stops held cast");pd.health=1;
  a.Flags["recoiling"]=true;RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","hurt stops held cast");a.Flags["recoiling"]=false;
  a.AttackWindowActive=true;RunGate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","attack window stops held cast");a.AttackWindowActive=false;
  LilyActor.CastHeldProvider=null;Check(!LilyActor.CastHeld,"missing host input safely reads as released");
  a.Restore();foreach(var s in f.FsmStates)Check(ReferenceEquals(originals[s.Name],s.Actions),"restore original gate/actions");
  Check(f.FsmStates.Single(s=>s.Name=="Button Down").Transitions[0].ToState=="Can Cast?","restore native tap entry");
  Console.WriteLine("FLOWER HEALING PASS: "+checks+" checks; production healing + flower hooks with host stubs, not live acceptance.");
 }
 static void KnightFlowerHealingAdmission(){
  var a=new LilyActor();var f=Fixture();a.Setup(f);a.Install();
  void Gate(string name){var g=f.FsmStates.Single(s=>s.Name==name).Actions.Last();g.OnEnter();g.OnUpdate();}
  var pd=PlayerData.instance;var v=LilyVitals.Instance;pd.health=1;pd.CurrentMaxHealth=9;pd.Soul=0;v.Model.Restore(1,0);
  UnityEngine.Time.deltaTime=.016f;a.KnightControlled=true;a.KnightAttackLockUntil=100;a.KnightMoveLockUntil=100.25;
  LilyActor.CastHeldProvider=()=>true;UnityEngine.Time.timeAsDouble=99.999;
  Check(a.ExclusiveAttackLocked&&a.AttackWindowActive,"flower host double separates knight attack and move deadlines");
  Gate("Can Focus?");Check(f.Fsm.LastEvent=="CANCEL","flower entry gate refuses just before attack unlock");
  Gate("Full HP?");Check(f.Fsm.LastEvent=="CANCEL","held flower gate respects the active attack lock");
  Check(!a.Begin()&&a.KnightControlled&&a.KnightCancels==0&&v.Model.Flowers==1,"attack-locked flower attempt preserves knight and flower");
  UnityEngine.Time.timeAsDouble=100;
  Check(!a.ExclusiveAttackLocked&&a.AttackWindowActive,"flower exact attack boundary opens before movement lock ends");
  Gate("Can Focus?");Check(f.Fsm.LastEvent=="FINISHED","flower entry ignores remaining movement lock once attack gate opens");
  Gate("Full HP?");Check(f.Fsm.LastEvent=="FINISHED","held flower continuation ignores remaining movement lock");
  Check(a.KnightControlled&&a.KnightCancels==0,"flower admission gates alone do not cancel a knight action");
  v.Model.Restore(0,0);Gate("Can Focus?");Check(f.Fsm.LastEvent=="CANCEL","no-flower resource gate rejects at open attack boundary");
  Check(!a.Begin()&&a.KnightControlled&&a.KnightCancels==0&&!a.HealingActive,"insufficient flowers do not cancel knight or begin healing");
  Check(a.Hero.Stopped==0&&a.Hero.Drained==0&&pd.Soul==0,"failed flower attempt leaves native drain and soul untouched");
  v.Model.Restore(1,0);
  a.Hero.OnStopDrain=()=>Check(!a.KnightControlled&&a.KnightCancels==1,"flower healing cancels knight before native focus ownership");
  v.BeforeConsumeFlower=()=>Check(!a.KnightControlled&&a.KnightCancels==1,"flower consumption occurs after knight cancellation");
  Check(a.Begin()&&a.HealingActive&&!a.KnightControlled&&a.KnightCancels==1,"flower healing replaces knight at exact attack unlock");
  Check(v.Model.Flowers==1&&pd.Soul==0,"flower begin cancels knight without early resource consumption");
  UnityEngine.Time.timeAsDouble=101;
  Check(a.Tick()==1&&v.Model.Flowers==0&&pd.Soul==0&&a.Hero.Drained==0,"flower healing spends one flower at one second with zero soul");
  Check(a.Tick()==0&&a.KnightCancels==1,"flower success neither repeats heal nor cancels knight twice");
  a.Hero.OnStopDrain=null;v.BeforeConsumeFlower=null;LilyActor.CastHeldProvider=null;a.End();a.Restore();
 }
}
