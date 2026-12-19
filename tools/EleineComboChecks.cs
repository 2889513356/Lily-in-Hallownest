using System;
using LilyMod;
static class EleineComboChecks
{
    public static void Run(Action<bool,string> check)
    {
        int[] expected={0,1,0,1,2}; float[] fire={.25f,.17f,.25f,.17f,.30f};
        check(EleineComboData.Count==5,"魔女满级五段");
        for(int i=0;i<5;i++)
        {
            check(EleineComboData.Stage(i)==expected[i],"魔女动作段"+i);
            check(Math.Abs(EleineComboData.FireDelay(i)-fire[i])<1e-6,"魔女原包发射时间"+i);
            check(EleineComboData.FireDelay(i)<EleineComboData.Recovery(i),"发射先于允许下一段"+i);
            check(!EleineComboData.AirExhausted(i),"空中允许第"+(i+1)+"发");
        }
        check(EleineComboData.AirExhausted(5),"空中五发后限制继续悬停");
        check(!EleineComboData.AirExhausted(0),"落地额度复位后可用");
        check(Math.Abs(EleineComboData.HoverDuration(4,5)-.60f)<1e-6,"末段悬停按原包0.6秒结束");
        foreach(int fps in new[]{15,30,60,120,240})
        {
            int shots=0;
            for(int step=0;step<5;step++)
            {
                bool fired=false;
                for(int frame=0;frame<=Math.Ceiling(EleineComboData.Recovery(step)*fps)+1;frame++)
                    if(!fired && frame/(float)fps>=EleineComboData.FireDelay(step)){fired=true;shots++;}
            }
            check(shots==5,"发射门限模拟每段一次 FPS="+fps);
        }
        // Input dispatch and charge consumption remain in the existing SpiritMenu path.
        check(EleineComboData.Stage(0)==EleineComboData.Stage(2) && EleineComboData.Stage(1)==EleineComboData.Stage(3),"复用AB而非错误添加DE动画");
    }
}
