using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using LilyMod;
internal static class KnightBladeChecks
{
    internal static void Run(Action<bool,string> check)
    {
        check(KnightBladeSource.All.Length==5,"五刀原始资源齐全");
        foreach(float body in new[]{337.0275f,74.27893f,-152.7021f,-337.6171f,-431.2373f,-658.3373f})
        {
            float right=KnightBladeAnchor.HorizontalOffset(4,body,-9.18869f,.004416f,-1f);
            float left=KnightBladeAnchor.HorizontalOffset(4,body,-9.18869f,.004416f,1f);
            check(Math.Abs(right+left)<.00001f,"第五刀身体位移左右镜像");
            check(Math.Abs(right-(body+9.18869f)*-.004416f)<.00001f,"身体位移只应用角色比例而非刀光放大倍数");
            for(int segment=0;segment<4;segment++)
                check(KnightBladeAnchor.HorizontalOffset(segment,body,-9.18869f,.004416f,-1f)==0,"前四刀挂点不受影响");
        }
        check(KnightBladeAnchor.HorizontalOffset(4,-9.18869f,-9.18869f,.004416f,-1f)==0,"绑定姿势不重复附加偏移");
        check(Math.Abs(KnightBladeAnchor.HorizontalOffset(4,-337.6171f,-9.18869f,.004416f,-1f)-1.45034f)<.0001f,"地面第五刀实际落斩位移约1.45034单位");
        check(KnightBladeBrightness.Gain(0)>1f,"残弧适度提亮");
        check(KnightBladeBrightness.Gain(1)>KnightBladeBrightness.Gain(0),"伴随亮刃高于残弧");
        check(KnightBladeBrightness.Gain(2)>KnightBladeBrightness.Gain(1),"主刃亮度优先");
        check(KnightBladeBrightness.Gain(-1)==1f && KnightBladeBrightness.Gain(3)==1f,"亮度非法层安全回退");
        for(int s=0;s<5;s++)
        {
            check(BladePresentation.UseOriginalKnightBlade(s),"五刀启用独立原图 segment="+s);
            check(KnightBladeSource.All[s].Length==3,"每刀保持三层 segment="+s);
            foreach(bool air in new[]{false,true})
            {
                var p=FxBladeData.Place((air?"attack_air_":"attack_")+(char)('A'+s));
                for(int l=0;l<3;l++)
                {
                    var ly=KnightBladeSource.All[s][l];
                    check(ly.Life>0 && p.sx>0 && p.sy>0,"寿命与通知缩放有效");
                    foreach(float rate in new[]{.5f,1f,2f,4f})
                    {
                        float end=KnightBladeBrightness.VisualLife(ly.Life,l,rate);
                        check(Math.Abs((end-ly.Life)/rate-KnightBladeBrightness.TailSeconds(l))<.00001f,"残影尾段不被动作加速压缩");
                        check(Math.Abs(KnightBladeBrightness.MaterialTime(ly.Life*.35f,ly.Life,l,rate)-.35f)<.00001f,"起手材质时间不延迟");
                        check(KnightBladeBrightness.MaterialTime(end,ly.Life,l,rate)>.99999f,"寿命末材质完全结束");
                        float previous=-1; bool monotonic=true;
                        for(int k=0;k<=100;k++) {float t=KnightBladeBrightness.MaterialTime(end*k/100f,ly.Life,l,rate); monotonic &= t>=previous && t>=0 && t<=1; previous=t;}
                        check(monotonic,"视觉尾段连续单调不回闪");
                    }
                    foreach(float t in new[]{0f,.016666667f,.05f,.10f,.2f,.4f})
                    {
                        float x,y,mx,my;
                        KnightBladeGeometry.Point(ly,p,t,.87f,.63f,1,out x,out y);
                        KnightBladeGeometry.Point(ly,p,t,.87f,.63f,-1,out mx,out my);
                        check(!float.IsNaN(x) && !float.IsNaN(y) && Math.Abs(x+mx)<.0001f && Math.Abs(y-my)<.0001f,"地空五刀左右镜像 s="+s+" l="+l+" t="+t);
                    }
                    check(Math.Abs(KnightBladeGeometry.Pitch(ly,ly.Life)-KnightBladeGeometry.Pitch(ly,ly.Life+1))<.0001f,"寿命后不额外旋转");
                }
            }
        }
        var b=KnightBladeSource.All[1][2];
        check(Math.Abs(KnightBladeGeometry.Pitch(b,0)-.55f*2f*(float)Math.PI)<.00001f,"初始转角按圈而非弧度解码");
        check(!KnightBladeSource.All[1][0].RateEnabled,"第二刀暗影原旋转模块禁用");
        check(Math.Abs(KnightBladeGeometry.Pitch(KnightBladeSource.All[1][0],0)-KnightBladeGeometry.Pitch(KnightBladeSource.All[1][0],.3f))<.00001f,"禁用旋转不随年龄变化");
        var synthetic=new KnightBladeSource.Layer{SizeX=1,SizeZ=1,PitchTurns=.25f,YawTurns=0};
        var scale=new FxBladeData.Placement{sx=2,sy=1};
        float qx,qy; KnightBladeGeometry.Point(synthetic,scale,0,.5f,1,1,out qx,out qy);
        check(Math.Abs(qx+4f)<.0001f && Math.Abs(qy)<.0001f,"先局部旋转后非均匀发射器缩放");
        check(!BladePresentation.UseOriginalKnightBlade(-1) && !BladePresentation.UseOriginalKnightBlade(5),"五刀索引边界");
    }
    internal static void Export(string path)
    {
        var samples=new List<object>();
        for(int s=0;s<5;s++) foreach(bool air in new[]{false,true}) foreach(int facing in new[]{1,-1})
        {
            string animation=(air?"attack_air_":"attack_")+(char)('A'+s);
            var place=FxBladeData.Place(animation);
            for(int frame=0;frame<=30;frame++)
            {
                float age=frame/60f; var layers=new List<object>();
                for(int l=0;l<3;l++)
                {
                    var ly=KnightBladeSource.All[s][l];
                    if(age>=KnightBladeBrightness.VisualLife(ly.Life,l,1f))continue;
                    var vertices=new float[4][];
                    for(int k=0;k<4;k++)
                    {
                        float x,y; KnightBladeGeometry.Point(ly,place,age,k&1,k/2,facing,out x,out y);
                        vertices[k]=new[]{x+place.x*.005f*KnightBladeGeometry.PresentationScale*facing,y+place.y*.005f*KnightBladeGeometry.PresentationScale};
                    }
                    layers.Add(new{layer=l,gain=KnightBladeBrightness.Gain(l),atlas=ly.Atlas,cell=Math.Min(31,(int)(KnightBladeBrightness.MaterialTime(age,ly.Life,l,1f)*31)),vertices});
                }
                samples.Add(new{segment=s,air,facing,frame,age,layers});
            }
        }
        File.WriteAllText(path,JsonSerializer.Serialize(samples));
        Console.WriteLine("PREVIEW exported "+samples.Count+" samples: "+path);
    }
}
