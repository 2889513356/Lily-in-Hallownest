using System;
using LilyMod;
internal static class LilyDodgeChecks {
 internal static void Run(Action<bool,string> check) {
  var w=new LilyDodgeWindow();
  check(!w.Blocks(0,1,true),"未冲刺不产生无敌");
  foreach(bool air in new[]{false,true}) {
   w.Begin(0);
   check(!w.Blocks(-.001,1,false),"起手前不无敌 air="+air);
   check(w.Blocks(0,1,false),"起手立即无敌 air="+air);
   check(w.Blocks(.339999,1,false),"攻击无敌窗口末端之前 air="+air);
   check(!w.Blocks(.34,1,false),"攻击无敌在0.34秒结束 air="+air);
   check(w.Blocks(.34,1,true),"身体接触独立延续 air="+air);
   check(w.Blocks(.439999,1,true),"身体接触窗口末端之前 air="+air);
   check(!w.Blocks(.44,1,true),"身体接触忽略在0.44秒结束 air="+air);
   foreach(int hazard in new[]{0,2,3,4,5,99})
    check(!w.Blocks(.1,hazard,true),"不把地形或未知伤害当敌人无敌 hazard="+hazard+" air="+air);
   check(!w.Blocks(double.NaN,1,true)&&!w.Blocks(double.PositiveInfinity,1,true),"非法时间不产生无敌");
   w.Cancel();check(!w.Blocks(.1,1,true),"中断立即清除窗口 air="+air);
   w.Begin(.5);check(w.Blocks(.5,1,false),"第二次冲刺不等待暗影充能 air="+air);
   check(!w.Blocks(.49,1,false),"新冲刺不继承旧窗口 air="+air);
   check(!w.Blocks(.841,1,false),"第二次攻击窗口正常结束 air="+air);
   w.Cancel();w.Cancel();check(!w.Blocks(.6,1,true),"重复清理幂等 air="+air);
  }
  foreach(int fps in new[]{15,30,50,60,120,144}) {
   w.Begin(0);
   for(int frame=0;frame<=fps;frame++) {
    double now=(double)frame/fps;
    check(w.Blocks(now,1,false)==(now<LilyDodgeWindow.DodgeTo),"攻击窗口按秒而非帧数 fps="+fps+" frame="+frame);
    check(w.Blocks(now,1,true)==(now<LilyDodgeWindow.ContactTo),"接触窗口按秒而非帧数 fps="+fps+" frame="+frame);
   }
  }
  w.Begin(100000);check(w.Blocks(100000.3399,1,false)&&!w.Blocks(100000.3401,1,false),"长时间运行仍保持窗口精度");
 }
}
