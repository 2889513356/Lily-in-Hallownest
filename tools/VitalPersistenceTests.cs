using System;
using System.IO;
using System.Reflection;
using System.Xml.Serialization;
using LilyMod;
class VitalPersistenceTests {
 static int checks;
 static void Check(bool ok,string name){checks++;if(!ok)throw new Exception(name);}
 static object Call(string name,params object[] args)=>typeof(LilyVitals).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Public|BindingFlags.Static|BindingFlags.Instance).Invoke(name=="NativeLoad"||name=="NativeSave"||name=="NewGame"||name=="GainSoul"?null:LilyVitals.Instance,args);
 static string PathFor(int slot)=>Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"vital-profile-"+slot+".xml");
 static LilyVitalSave Saved(int slot){using(var s=File.OpenRead(PathFor(slot)))return (LilyVitalSave)new XmlSerializer(typeof(LilyVitalSave)).Deserialize(s);}
 static void Main(){
  for(int bits=0;bits<32;bits++){bool a=(bits&1)!=0,g=(bits&2)!=0,h=(bits&4)!=0,m=(bits&8)!=0,r=(bits&16)!=0;Check(LilyVitalHudPolicy.Visible(a,g,h,m,r)==(bits==23),"HUD visibility combination "+bits);}
  for(int bits=0;bits<8;bits++)Check(LilyVitalHudPolicy.OwnsNative((bits&1)!=0,(bits&2)!=0,(bits&4)!=0)==(bits==3),"native HUD takeover combination "+bits);
  foreach(int slot in new[]{2,3})using(var s=File.Create(PathFor(slot)))new XmlSerializer(typeof(LilyVitalSave)).Serialize(s,new LilyVitalSave());
  var v=new LilyVitals();CallOn(v,"Awake");var pd=new PlayerData();PlayerData.instance=pd;var gm=GameManager.instance;
  Call("NewGame");Call("Update");Check(v.Ready&&v.Model.Flowers==1&&v.Model.Capacity==1,"new game starts one flower");
  pd.MPReserveMax=99;Call("Update");Check(v.Model.Capacity==4,"three reserve upgrades make four slots");
  v.Model.Restore(0,99);pd.MPCharge=92;object[] gain={pd,11,false};Call("GainSoul",gain);Check(v.Model.Flowers==1&&pd.MPCharge==4&&(bool)gain[2],"threshold hit converts without losing remainder");
  pd.MPCharge=37;Call("NativeSave");Check(Saved(1).Soul==37&&Saved(1).Flowers==1,"native save stores partial soul and flowers");
  bool callback=false;object[] load={new Action<bool>(ok=>callback=ok)};Call("NativeLoad",load);pd.MPCharge=88;Call("Update");Check(!v.Ready&&pd.MPCharge==88,"loading never restores stale player");
  var pd2=new PlayerData{MPReserveMax=66};PlayerData.instance=pd2;gm.profileID=2;((Action<bool>)load[0])(true);Call("Update");Check(callback&&v.Ready&&v.Model.Capacity==3,"callback enables correct destination slot");
  v.Model.Restore(2,66);pd2.MPCharge=21;Call("NativeSave");
  object[] back={null};Call("NativeLoad",back);PlayerData.instance=pd;gm.profileID=1;((Action<bool>)back[0])(true);Call("Update");Check(v.Model.Flowers==1&&pd.MPCharge==37,"return to first slot restores its resources");
  object[] failed={new Action<bool>(ok=>Check(!ok,"failure passed to original callback"))};Call("NativeLoad",failed);((Action<bool>)failed[0])(false);Call("Update");Check(!v.Ready,"failed load stays disabled");
  Call("NewGame");PlayerData.instance=new PlayerData();Call("Update");Check(v.Ready&&v.Model.Flowers==1&&PlayerData.instance.MPCharge==0&&Saved(1).Soul==0,"new game overwrites old slot resources");
  PlayerData.instance.MPReserveMax=99;v.Model.Restore(4,99);PlayerData.instance.MPCharge=99;gain=new object[]{PlayerData.instance,11,false};Call("GainSoul",gain);Check(v.Model.Flowers==4&&PlayerData.instance.MPCharge==99,"full flowers retain full tank");
  PlayerData.instance.health=1;Check(v.ConsumeFlower(),"consume flower");Call("Update");Check(v.Model.Flowers==4&&PlayerData.instance.MPCharge==0,"full tank refills newly empty slot once");Call("Update");Check(v.Model.Flowers==4&&PlayerData.instance.MPCharge==0,"no repeated conversion");
  v.Model.Restore(0,99);LilyActor.Instance.AtRest=true;Call("Update");Check(v.Model.Flowers==4,"bench refills unlocked slots");LilyActor.Instance.AtRest=false;Call("Update");
  gm.profileID=3;PlayerData.instance=new PlayerData{MPReserve=66,MPCharge=40,MPReserveMax=99};Call("Update");Check(v.Model.Flowers==2&&PlayerData.instance.MPCharge==7&&PlayerData.instance.MPReserve==0,"legacy reserve migrates once");
  gm.profileID=4;File.WriteAllText(PathFor(4),"invalid-test-save");PlayerData.instance=new PlayerData();Call("Update");Call("NativeSave");Check(File.ReadAllText(PathFor(4))=="invalid-test-save","corrupt sidecar is not overwritten");
  CallOn(v,"OnDestroy");Check(LilyVitals.Instance==null,"controller detaches");
  Console.WriteLine("VITAL PERSISTENCE PASS: "+checks+" checks; production controller with host stubs, not live acceptance.");
 }
 static void CallOn(object o,string name)=>typeof(LilyVitals).GetMethod(name,BindingFlags.NonPublic|BindingFlags.Instance).Invoke(o,null);
}
namespace UnityEngine {
 public class MonoBehaviour {public GameObject gameObject=new GameObject();}
 public class GameObject {public T AddComponent<T>() where T:new()=>new T();}
 public class DefaultExecutionOrder:Attribute {public DefaultExecutionOrder(int n){}}
 public static class Time {public static float time=1;}
}
namespace HarmonyLib {
 public class Harmony {public Harmony(string id){}public void Patch(MethodInfo m,HarmonyMethod prefix=null,HarmonyMethod postfix=null){}public void UnpatchSelf(){}}
 public class HarmonyMethod {public HarmonyMethod(Type t,string n){}}
 public static class AccessTools {public static MethodInfo Method(Type t,string n,Type[] a)=>null;}
}
namespace LilyMod {
 public class LilyPlugin{} public class LilyVitalHud {public static LilyVitalHud Instance;public void ShowHealing(int before,int after){}public void ShowDamage(int lost){}}
 public class LilyActor {public static LilyActor Instance=new LilyActor();public bool isActiveAndEnabled=true,AtRest,SpiritSummonSuspended,SpiritSummonDead;}
 public static class ModLog {public static void Info(string s){}public static void Error(string s){Console.WriteLine("EXPECTED PROTECTION: "+s);}}
}
public class PlayerData {public static PlayerData instance;public int MPCharge,MPReserve,MPReserveMax,maxMP=99,health=1,healthBlue,CurrentMaxHealth=9;public bool atBench;public bool GetBool(string n)=>false;}
public class GameManager {public static GameManager instance=new GameManager();public static GameManager UnsafeInstance=>instance;public int profileID=1;public bool IsGameplayScene()=>true;}

public class HeroController {public static HeroController SilentInstance=new HeroController();}
namespace GlobalEnums {public enum CollisionSide { left,right,top,bottom }}
