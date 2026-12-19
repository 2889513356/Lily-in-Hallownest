using System;
using LilyMod;
using UnityEngine;
namespace UnityEngine {
 [Flags] public enum RigidbodyConstraints2D {None=0,FreezePositionX=1,FreezePositionY=2,FreezeRotation=4,FreezePosition=3,FreezeAll=7}
 public class Rigidbody2D {public RigidbodyConstraints2D constraints;public float gravityScale;}
}
namespace HarmonyLib {
 public class Harmony {public Harmony(string id){}public void Patch(object m,HarmonyMethod postfix){}public void UnpatchSelf(){}}
 public class HarmonyMethod {public HarmonyMethod(Type t,string n){}}
 public static class AccessTools {public static object Method(Type t,string n,Type[] p)=>new object();}
}
namespace LilyMod {
 public static class ModLog {public static void Info(string s){}public static void Error(string s){}}
 public partial class LilyActor {
  public static LilyActor Instance;public bool isActiveAndEnabled=true,WallGrabbing;public object Hero=new object();
  internal readonly LedgeLifecycle Lifecycle=new LedgeLifecycle();
  public bool TraversalOwnsMovement=>WallGrabbing||Lifecycle.BlocksFocus;
  object Obj()=>Hero;
 }
}
class TraversalTests {
 static int count;static void Check(bool b,string n){count++;if(!b)throw new Exception(n);}
 static bool Focus(LilyActor a,bool native=true){LilyActor.TraversalCanFocusPostfix(a.Hero,ref native);return native;}
 static void Main(){
  for(int i=0;i<200;i++){
   var b=new Rigidbody2D{constraints=RigidbodyConstraints2D.FreezeRotation,gravityScale=1.5f};
   var wall=new TraversalPhysicsLease();var ledge=new TraversalPhysicsLease();
   // Attack hover owns Y. Production releases it BEFORE acquiring wall/ledge.
   b.constraints|=RigidbodyConstraints2D.FreezePositionY;b.constraints&=~RigidbodyConstraints2D.FreezePositionY;
   wall.Acquire(b,RigidbodyConstraints2D.FreezePositionY,true);
   Check(b.gravityScale==0&&(b.constraints&RigidbodyConstraints2D.FreezePositionY)!=0,"wall freezes");
   wall.SetVerticalFreeze(false);Check(b.constraints==RigidbodyConstraints2D.FreezeRotation,"upward climb releases owned Y");
   wall.SetVerticalFreeze(true);wall.Release();wall.Release();
   Check(b.constraints==RigidbodyConstraints2D.FreezeRotation&&b.gravityScale==1.5f,"wall handoff removes temporary freeze");
   var a=new LilyActor();LilyActor.Instance=a;Check(a.Lifecycle.Begin(.5f),"begin ledge");
   ledge.Acquire(b,RigidbodyConstraints2D.FreezeAll,false);Check(!Focus(a),"focus blocked before native relinquish");
   for(int step=1;step<=60;step++)a.Lifecycle.AdvanceTo(step/120f);
   ledge.Release();a.Lifecycle.Release(10,true);Check(!Focus(a),"focus blocked during settle");
   a.Lifecycle.Settle(10,true);Check(!Focus(a),"same frame stale ground cannot unlock focus");
   a.Lifecycle.Settle(10.02f,false);Check(!Focus(a),"not grounded yet");
   a.Lifecycle.Settle(10.04f,true);Check(Focus(a),"focus enabled after settled landing");
   Check(!Focus(a,false),"native focus rejection never overridden");
   Check(b.constraints==RigidbodyConstraints2D.FreezeRotation&&b.gravityScale==1.5f,"no residual freeze after platform");
   ledge.Release();Check(b.constraints==RigidbodyConstraints2D.FreezeRotation,"double cleanup harmless");
  }
  foreach(var before in new[]{RigidbodyConstraints2D.None,RigidbodyConstraints2D.FreezeRotation,RigidbodyConstraints2D.FreezePositionX}){
   var b=new Rigidbody2D{constraints=before,gravityScale=2};var lease=new TraversalPhysicsLease();
   lease.Acquire(b,RigidbodyConstraints2D.FreezePositionY,true);b.constraints|=RigidbodyConstraints2D.FreezeRotation;b.gravityScale=3;lease.Release();
   Check(b.constraints==(before|RigidbodyConstraints2D.FreezeRotation),"unrelated new constraints preserved");Check(b.gravityScale==3,"later gravity owner preserved");
  }
  var body=new Rigidbody2D{constraints=RigidbodyConstraints2D.FreezeRotation,gravityScale=1};var lockState=new TraversalPhysicsLease();
  lockState.Acquire(body,RigidbodyConstraints2D.FreezeAll,false);bool threw=false;try{lockState.Acquire(body,RigidbodyConstraints2D.FreezeAll,false);}catch(InvalidOperationException){threw=true;}
  Check(threw,"double acquisition rejected");lockState.Release();Check(body.constraints==RigidbodyConstraints2D.FreezeRotation,"failed reacquisition retains original ownership");
  foreach(float duration in new[]{float.NaN,float.PositiveInfinity,0,-1})Check(!new LedgeLifecycle().Begin(duration),"invalid duration rejected");
  var actor=new LilyActor();LilyActor.Instance=actor;actor.WallGrabbing=true;Check(!Focus(actor),"wall blocks focus");actor.WallGrabbing=false;
  foreach(bool settle in new[]{false,true}){actor.Lifecycle.Begin(.5f);actor.Lifecycle.Release(20,settle);actor.Lifecycle.Settle(20.6f,false);Check(Focus(actor),"interruption or failed landing cannot leave custom lock");}
  actor.Lifecycle.Begin(.5f);bool foreign=true;LilyActor.TraversalCanFocusPostfix(new object(),ref foreign);Check(foreign,"foreign hero untouched");
  actor.isActiveAndEnabled=false;Check(Focus(actor),"disabled actor does not block native control");
  Console.WriteLine("TRAVERSAL HARNESS PASS: "+count+" checks; production lifecycle/physics lease/gate with host doubles, not live Unity physics.");
 }
}
