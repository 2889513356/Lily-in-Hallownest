using System;
using System.Collections.Generic;
using System.Linq;
using LilyMod;
namespace UnityEngine {public class MeshRenderer {}}
namespace LilyMod {
 public class LilyHealParticles {
  public static readonly List<LilyHealParticles> All=new List<LilyHealParticles>();
  public static bool Fail;public bool Execute,Stopped,Immediate;
  public static LilyHealParticles Create(LilyActor o,UnityEngine.MeshRenderer r,bool execute){if(Fail)throw new Exception("test missing renderer");var f=new LilyHealParticles{Execute=execute};All.Add(f);return f;}
  public void Stop(bool immediate=false){Stopped=true;Immediate|=immediate;}
 }
 public partial class LilyActor {
  UnityEngine.MeshRenderer _renderer=new UnityEngine.MeshRenderer();
  UnityEngine.Transform transform=new UnityEngine.Transform();
  public void CommitVisualTest(){CommitHealVisual();}
  public void TickVisualTest(){TickHealVisual();}
  public int TailCountTest=>healVisualTails.Count;
 }
}
class HealVisualTests {
 static int checks;static void Check(bool v,string s){checks++;if(!v)throw new Exception(s);}
 static void Main(){
  var a=new LilyActor();PlayerData.instance.Cost=33;
  for(int i=0;i<100;i++){
   PlayerData.instance.Soul=99;UnityEngine.Time.timeAsDouble=i*3;UnityEngine.Time.deltaTime=.016f;
   int count=LilyHealParticles.All.Count;Check(a.Begin(),"valid heal begins");
   Check(LilyHealParticles.All.Count==count+1&&!LilyHealParticles.All.Last().Execute,"charge starts once after permission");
   UnityEngine.Time.timeAsDouble+=.999;Check(a.Tick()==0,"no early commit");Check(LilyHealParticles.All.Count==count+1,"no early execute effect");
   UnityEngine.Time.timeAsDouble=i*3+1;Check(a.Tick()==1,"commit at one second");
   a.CommitVisualTest();a.CommitVisualTest();Check(LilyHealParticles.All.Count==count+2&&LilyHealParticles.All.Last().Execute,"execute only once per cycle");
   var execute=LilyHealParticles.All.Last();UnityEngine.Time.timeAsDouble=i*3+1.5;a.End();
   Check(execute.Stopped&&!execute.Immediate,"normal end preserves natural tail");
   a.Flags["transitioning"]=true;a.TickVisualTest();Check(execute.Immediate&&a.TailCountTest==0,"scene exit clears detached tails");a.Flags["transitioning"]=false;
  }
  PlayerData.instance.Soul=99;UnityEngine.Time.timeAsDouble=400;a.Begin();var charge=LilyHealParticles.All.Last();
  a.Flags["recoiling"]=true;Check(a.Tick()==-1,"damage interrupts heal");a.End();Check(charge.Immediate,"damage cancels charge immediately");a.Flags["recoiling"]=false;
  int before=LilyHealParticles.All.Count;PlayerData.instance.Soul=0;Check(!a.Begin()&&LilyHealParticles.All.Count==before,"insufficient soul creates no visual");
  PlayerData.instance.Soul=99;LilyHealParticles.Fail=true;Check(a.Begin(),"renderer failure cannot block heal");UnityEngine.Time.timeAsDouble=401;Check(a.Tick()==1,"renderer failure preserves heal timing");a.CommitVisualTest();a.End();LilyHealParticles.Fail=false;
  PlayerData.instance.Soul=99;UnityEngine.Time.timeAsDouble=500;a.Begin();charge=LilyHealParticles.All.Last();UnityEngine.Time.deltaTime=0;Check(a.Tick()==0&&!charge.Stopped,"paused heal retains charge");UnityEngine.Time.deltaTime=.016f;a.Restore();Check(charge.Immediate&&!a.HealingActive,"disable restores and clears visuals");
  PlayerData.instance.Soul=99;UnityEngine.Time.timeAsDouble=600;a.Begin();UnityEngine.Time.timeAsDouble=601;a.Tick();a.CommitVisualTest();var old=LilyHealParticles.All.Last();UnityEngine.Time.timeAsDouble=601.5;a.End();Check(a.Begin(),"immediate next round begins");var next=LilyHealParticles.All.Last();Check(old.Stopped&&!old.Immediate&&!next.Stopped,"new charge independent of previous tail");a.Restore();Check(old.Immediate&&next.Immediate,"all overlapping cycles cleared on teardown");
  Console.WriteLine("HEAL VISUAL PASS: "+checks+" checks; production lifecycle + renderer stubs, not live graphics acceptance.");
 }
}
