using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
// Offline harness: production LilyLanding.cs with host/API stubs, NOT a live Harmony integration test.
namespace HarmonyLib {
 public class Harmony { public Harmony(string id){} public void UnpatchSelf(){} public void Patch(MethodInfo m,HarmonyMethod prefix=null,HarmonyMethod transpiler=null){} }
 public class HarmonyMethod { public HarmonyMethod(Type t,string n){} }
 public class CodeInstruction { public OpCode opcode;public object operand;public CodeInstruction(OpCode op,object o=null){opcode=op;operand=o;} }
 public static class AccessTools { public static MethodInfo Method(Type t,string n,Type[] args=null){return args==null?t.GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static):t.GetMethod(n,BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static,null,args,null);} }
}
public class Vibration { public void PlaySoftLand(){} }
public class HeroController {
 public float BIG_FALL_TIME=1,fallTimer,hardLandingTimer;public bool willHardLand,hardLanded,fallRumble;public int cancelled;public Vibration vibrationCtrl=new Vibration();
 public void FallCheck(){} public bool ShouldHardLand(){return true;} public void ForceHardLanding(){} public void DoHardLanding(){} public void StartFallRumble(){}
 public void ResetHardLandingTimer(){fallTimer=hardLandingTimer=0;willHardLand=hardLanded=false;}
 public void CancelFallEffects(){fallRumble=false;cancelled++;}
}
namespace LilyMod {
 public static class ModLog {public static void Info(string s){}public static void Warn(string s){throw new Exception(s);}}
 public partial class LilyActor {
  public static LilyActor Instance;public bool isActiveAndEnabled=true;public HeroController hero=new HeroController();
  object Obj(){return hero;}static FieldInfo Field(Type t,string n){return t.GetField(n);}
  static LilyActor DodgeOwner(object h){return Instance!=null&&Instance.isActiveAndEnabled&&ReferenceEquals(Instance.hero,h)?Instance:null;}
  public void InstallTest(){InstallLanding();}
 }
}
class LandingTests {
 static int count;static void Check(bool b,string name){count++;if(!b)throw new Exception(name);}
 static void Main(){
  var a=new LilyMod.LilyActor();LilyMod.LilyActor.Instance=a;var other=new HeroController();a.InstallTest();
  foreach(float elapsed in new[]{0f,0.2f,1f,10f,1000f,float.MaxValue,float.PositiveInfinity})Check(!(elapsed>LilyMod.LilyActor.LandingFallThreshold(1,a.hero)),"all heights disabled");
  Check(LilyMod.LilyActor.LandingFallThreshold(1,other)==1,"native threshold preserved");
  bool result=true;a.hero.willHardLand=a.hero.hardLanded=a.hero.fallRumble=true;a.hero.fallTimer=999;a.hero.hardLandingTimer=2;
  Check(!LilyMod.LilyActor.LandingShouldPrefix(a.hero,ref result)&&!result,"no hard landing");
  Check(!a.hero.willHardLand&&!a.hero.hardLanded&&!a.hero.fallRumble&&a.hero.fallTimer==0&&a.hero.hardLandingTimer==0&&a.hero.cancelled==1,"cleanup");
  Check(LilyMod.LilyActor.LandingShouldPrefix(other,ref result),"native should pass");
  Check(!LilyMod.LilyActor.LandingHardPrefix(a.hero)&&LilyMod.LilyActor.LandingHardPrefix(other),"force and direct entry scope");
  Check(!LilyMod.LilyActor.LandingRumblePrefix(a.hero)&&LilyMod.LilyActor.LandingRumblePrefix(other),"fall rumble scope");
  Check(!LilyMod.LilyActor.LandingSoftVibrationPrefix(a.hero.vibrationCtrl)&&LilyMod.LilyActor.LandingSoftVibrationPrefix(other.vibrationCtrl),"landing vibration scope");
  a.isActiveAndEnabled=false;Check(LilyMod.LilyActor.LandingFallThreshold(1,a.hero)==1&&LilyMod.LilyActor.LandingHardPrefix(a.hero)&&LilyMod.LilyActor.LandingSoftVibrationPrefix(a.hero.vibrationCtrl),"disabled restores native");a.isActiveAndEnabled=true;
  var field=typeof(HeroController).GetField("BIG_FALL_TIME");var input=new[]{new HarmonyLib.CodeInstruction(OpCodes.Ldarg_0),new HarmonyLib.CodeInstruction(OpCodes.Ldfld,field),new HarmonyLib.CodeInstruction(OpCodes.Ret)};
  var output=LilyMod.LilyActor.LandingFallTranspiler(input).ToArray();Check(output.Length==5&&ReferenceEquals(output[0],input[0])&&ReferenceEquals(output[1],input[1])&&ReferenceEquals(output[4],input[2])&&output[2].opcode==OpCodes.Ldarg_0&&output[3].opcode==OpCodes.Call,"only insert filter");
  foreach(var bad in new[]{new HarmonyLib.CodeInstruction[0],new[]{input[1],input[1]}}){bool failed=false;try{LilyMod.LilyActor.LandingFallTranspiler(bad).ToArray();}catch(InvalidOperationException){failed=true;}Check(failed,"reject changed IL pattern");}
  LilyMod.LilyActor.Instance=null;Check(LilyMod.LilyActor.LandingHardPrefix(a.hero)&&LilyMod.LilyActor.LandingRumblePrefix(a.hero)&&LilyMod.LilyActor.LandingSoftVibrationPrefix(a.hero.vibrationCtrl),"no Lily native pass");
  Console.WriteLine("LANDING HARNESS PASS: "+count+" checks; live Harmony/game validation still required.");
 }
}
