using System;
using System.Collections.Generic;
using LilyMod;
class SpiritTests
{
    static int n;
    static void Check(bool ok,string name) { if(!ok) throw new Exception(name); Console.WriteLine("PASS "+name); n++; }
    static void Main(string[] args)
    {
        if(args.Length==2 && args[0]=="--export-blades") { KnightBladeChecks.Export(args[1]); return; }
        EleineComboChecks.Run(Check);
        KnightBladeChecks.Run(Check);
        LilyDodgeChecks.Run(Check);
        Check(!SpiritCastPolicy.Allows(SpiritCastKind.Exclusive,true),"不可插入类拒绝其他技能忙碌");
        Check(SpiritCastPolicy.Allows(SpiritCastKind.Exclusive,false),"不可插入类空闲可施放");
        Check(SpiritCastPolicy.Allows(SpiritCastKind.Insertable,true),"可插入类允许其他技能忙碌");
        Check(SpiritCastPolicy.Allows(SpiritCastKind.Insertable,false),"可插入类空闲可施放");
        const float companionMin=0.28f, companionMax=4f;
        Check(!CompanionMotePolicy.ShouldReappear(true,4.1f,true,true,companionMin,companionMax),"西方商人驻场超过四秒仍隐藏对应伴随光");
        Check(!CompanionMotePolicy.ShouldReappear(true,4.6f,true,true,companionMin,companionMax),"西方商人淡出完成前仍隐藏对应伴随光");
        Check(!CompanionMotePolicy.ShouldReappear(true,120f,false,true,companionMin,companionMax),"持续召唤自身状态保持隐藏不依赖全局忙碌");
        Check(CompanionMotePolicy.ShouldReappear(true,4.6f,false,false,companionMin,companionMax),"西方商人本体结束后恢复伴随光");
        Check(!CompanionMotePolicy.ShouldReappear(true,3.99f,true,false,companionMin,companionMax),"普通灵体未到四秒且仍忙碌时保留兜底隐藏");
        Check(CompanionMotePolicy.ShouldReappear(true,4.01f,true,false,companionMin,companionMax),"普通灵体四秒兜底仍正常恢复");
        Check(!CompanionMotePolicy.ShouldReappear(false,8f,false,false,companionMin,companionMax),"已显示的伴随光不重复进入恢复流程");
        Check(CompanionMotePolicy.ShouldReappear(true,.8f,false,false,companionMin,companionMax),"普通灵体自身结束即可恢复无需等待四秒");
        Check(!CompanionMotePolicy.ShouldReappear(true,.279f,false,false,companionMin,companionMax),"短动作仍保留最小召唤隐藏时长");
        Check(CompanionMotePolicy.ShouldReappear(true,.281f,false,false,companionMin,companionMax),"最小隐藏时长结束后无额外等待");
        bool wallDashRight;
        Check(!WallDashDirection.TryChoose(false,true,false,false,out wallDashRight),"普通冲刺不受墙边朝向修正");
        Check(WallDashDirection.TryChoose(true,false,false,false,out wallDashRight) && !wallDashRight,"右墙松手后无左右输入向左冲刺");
        Check(WallDashDirection.TryChoose(true,true,false,false,out wallDashRight) && wallDashRight,"左墙松手或主动转右后无输入仍向右冲刺");
        Check(WallDashDirection.TryChoose(true,false,false,true,out wallDashRight) && wallDashRight,"墙边冲刺明确右输入优先");
        Check(WallDashDirection.TryChoose(true,true,true,false,out wallDashRight) && !wallDashRight,"墙边冲刺明确左输入优先");
        Check(WallDashDirection.TryChoose(true,false,true,true,out wallDashRight) && wallDashRight,"左右同时按下遵循宿主向右优先");
        Check(new SpiritDefinition("default","default",true,-1,0).CastKind==SpiritCastKind.Exclusive,"新技能默认不可插入");
        // A detached summon's animation/cooldown must not occupy the melee slot:
        // this was the bug that forced the Knight to wait for the executioner CD.
        Check(!SpiritCastPolicy.OtherBusy(false,true,false,false,true),"脱手技演出中不阻塞黑骑士近战");
        Check(!SpiritCastPolicy.OtherBusy(false,true,false,false,false),"脱手技演出中不阻塞魔女");
        Check(SpiritCastPolicy.OtherBusy(true,true,false,false,true),"魔女演出仍阻塞不可插入技能");
        Check(SpiritCastPolicy.OtherBusy(false,false,true,false,true),"黑骑士连段锁仍生效");
        Check(SpiritCastPolicy.OtherBusy(false,true,false,true,false),"黑骑士攻击窗口仍阻塞魔女");
        Check(!SpiritCastPolicy.OtherBusy(false,true,false,true,true),"黑骑士自身窗口不额外阻塞连段");
        foreach(bool offHand in new[]{false,true})foreach(bool combo in new[]{false,true})
            Check(SpiritCastPolicy.OtherBusy(false,offHand,combo,false,true)==combo,
                "脱手技不改变连段锁判定 offHand="+offHand+" combo="+combo);
        // User 2026-11-08: a fully disappeared Knight AND a successfully cast
        // executioner must both break the chain (next attack restarts at 0).
        Check(KnightComboWindow.ShouldBreak(true,false),"黑骑士消失断连段");
        Check(KnightComboWindow.ShouldBreak(false,true),"斩首者施放断连段");
        Check(KnightComboWindow.ShouldBreak(true,true),"两者同时仍断连段");
        Check(!KnightComboWindow.ShouldBreak(false,false),"平时不误断连段");
        Check(KnightComboWindow.Next(KnightComboWindow.Broken,5,true)==0,"断连后窗口内下一刀回到第一刀");
        Check(KnightComboWindow.Next(KnightComboWindow.Broken,5,false)==0,"断连后窗口外仍回第一刀");
        Check(KnightComboWindow.Next(0,5,true)==1 && KnightComboWindow.Next(3,5,true)==4,"窗口内正常递进");
        Check(KnightComboWindow.Next(4,5,true)==0,"第五刀后循环回第一刀");
        Check(KnightComboWindow.Next(2,5,false)==0,"超过连段窗口重置");
        Check(KnightComboWindow.Next(KnightComboWindow.Broken,3,true)==0,"空中链断连后回第一段");
        Check(KnightComboWindow.Next(1,3,true)==2 && KnightComboWindow.Next(2,3,true)==0,"空中链三段循环");
        Check(KnightComboWindow.Next(-9,5,true)==0,"非法索引安全回到第一刀");
        Check(KnightComboWindow.Next(1,0,true)==0,"零长度链不越界");
        foreach(int len in new[]{3,5}) {
            int idx=KnightComboWindow.Broken;
            for(int i=0;i<len*3;i++)idx=KnightComboWindow.Next(idx,len,true);
            Check(idx>=0 && idx<len,"连段索引始终在范围内 len="+len);
        }
        // Off-hand casts consume the melee input for one frame only, and never
        // write Lily's attack cooldown; pogo and independent slot keys are exempt.
        Check(!IndependentAttackGate.ShouldMark(false,true,0,false),"非脱手技不标记近战消费");
        Check(!IndependentAttackGate.ShouldMark(true,false,0,false),"未按下不标记近战消费");
        Check(!IndependentAttackGate.ShouldMark(true,true,1,false),"槽1独立键不进入近战入口");
        Check(!IndependentAttackGate.ShouldMark(true,true,2,false),"槽2独立键不进入近战入口");
        Check(!IndependentAttackGate.ShouldMark(true,true,0,true),"脱手技不吞下劈");
        Check(IndependentAttackGate.ShouldMark(true,true,0,false),"攻击键上的脱手技标记近战消费");
        Check(!IndependentAttackGate.Consumed(700),"未施放时无消费标记");
        IndependentAttackGate.Mark(700);
        Check(IndependentAttackGate.Consumed(700),"同帧消费近战输入");
        Check(!IndependentAttackGate.Consumed(701),"下一帧不再抑制黑骑士出刀");
        Check(IndependentAttackGate.ShouldConsume(false,700),"同帧非下劈由脱手技消费");
        Check(!IndependentAttackGate.ShouldConsume(true,700),"下劈始终放行");
        Check(!IndependentAttackGate.ShouldConsume(false,701),"跨帧不消费近战");
        var insertLoadout=new SpiritLoadout();
        insertLoadout.Register(new SpiritDefinition("insert","insert",true,2,1,SpiritCastKind.Insertable));
        insertLoadout.Equip(0,0,"insert",true);
        Check(insertLoadout.CommitCast(0,0) && insertLoadout.Remaining("insert")==1,"插入技能仍消耗次数");
        Check(!insertLoadout.CanCast(0,.5f),"插入技能仍受自身冷却限制");
        Check(insertLoadout.CommitCast(0,1) && !insertLoadout.CanCast(0,2),"插入技能耗尽不能施放");
        Check(SpiritLoadout.NavigateIndex(1,1,3)==2,"技能导航可从魔女移动到格罗亚");
        Check(SpiritLoadout.NavigateIndex(2,1,3)==2,"技能导航右边界钳制");
        Check(SpiritLoadout.NavigateIndex(2,-1,3)==1,"技能导航可从格罗亚返回魔女");
        Check(SpiritLoadout.NavigateIndex(0,-1,3)==0,"技能导航左边界钳制");
        Check(SpiritLoadout.NavigateIndex(2,1,4)==3,"技能导航自动支持新增第四技能");
        Check(ShadowData.Level==6 && ShadowData.MaxUses==40 && ShadowData.Cooldown==1.2f,"处刑人固定满级次数冷却");
        Check(ShadowData.AttackFactor==2f && ShadowData.HitDamageRate==.95f,"处刑人等级系数与攻击倍率分开保留");
        Check(ShadowData.Animation=="attack_B" && ShadowData.AnimationStart==.1f,"处刑人按实际命令引用B动画而非名称推测Lv3");
        Check(ShadowData.HitFrom==.2f && ShadowData.HitTo==.35f,"处刑人原始伤害窗口");
        Check(ShadowData.Effects.Length==2 && ShadowData.Effects[0].Time<ShadowData.Effects[1].Time,"处刑人瞬移与斩击特效各自时序");
        Check(ShadowData.Moves.Length==3 && ShadowData.Moves[0].X<0 && ShadowData.Moves[1].X>0,"处刑人原始后撤再前斩运动");
        Check(ShadowData.Moves[2].To==0f,"处刑人末段零结束值保留待解释不可当立即结束");
        var shadowCurve=ShadowData.Moves[0].Curve;
        Check(Math.Abs(ShadowMotion.Sample(shadowCurve,0)-1)<.00001f && Math.Abs(ShadowMotion.Sample(shadowCurve,1))<.00001f,"处刑人运动曲线端点");
        Check(Math.Abs(ShadowMotion.Integrate(shadowCurve,0,.4f)+ShadowMotion.Integrate(shadowCurve,.4f,1)-ShadowMotion.Integrate(shadowCurve,0,1))<.00001f,"处刑人位移积分分段一致");
        Check(!ShadowMotion.InHitWindow(.199f) && ShadowMotion.InHitWindow(.2f) && !ShadowMotion.InHitWindow(.35f),"处刑人判定边界独立于残影");
        foreach(float heroX in new[]{-100f,0f,100f})foreach(float gap in new[]{-12f,-1f,1f,12f})foreach(float facing in new[]{-1f,1f}) {
            float targetX=heroX+gap;float resolved=ShadowMotion.FallbackTargetFacing(heroX,targetX,facing);
            float summonX=targetX+ShadowData.WarpX*resolved*.02f;
            Check((summonX-targetX)*gap>0,"未知朝向在怪物远离主角一侧释放");
            Check(resolved==(gap>0?-1f:1f),"兜底朝向回指怪物而非沿主角前方挥空");
        }
        Check(ShadowMotion.FallbackTargetFacing(5,5,1)==-1 && ShadowMotion.FallbackTargetFacing(5,5,-1)==1,"水平重合时按主角朝向稳定选侧");
        foreach(int fps in new[]{15,30,60,144}) {
            float distance=0;for(int i=0;i<fps;i++)distance+=ShadowMotion.Integrate(shadowCurve,(float)i/fps,(float)(i+1)/fps);
            Check(Math.Abs(distance-ShadowMotion.Integrate(shadowCurve,0,1))<.00001f,"处刑人位移不随帧率变化 "+fps);
        }
        foreach(float warp in new[]{0f,.03f})foreach(int fps in new[]{15,30,60,144}) {
            float start=10f,duration=ShadowData.AnimationDuration-ShadowData.AnimationStart;
            float end=start+warp+duration;
            float due=start+warp+ShadowData.Effects[1].Time-ShadowData.AnimationStart;
            float now=start+(float)Math.Ceiling((due-start)*fps)/fps;
            float lag=ShadowMotion.EffectLateness(now,end,duration,ShadowData.AnimationStart,ShadowData.Effects[1].Time);
            Check(Math.Abs(now-lag-due)<.00001f,"处刑人刀光出生时刻不随帧率漂移 warp="+warp+" fps="+fps);
        }
        Check(ShadowMotion.EffectLateness(0,2,1,.1f,.3f)==0,"处刑人通知前不产生负粒子年龄");
        var shadowLoadout=new SpiritLoadout();
        shadowLoadout.Register(new SpiritDefinition(ShadowData.Id,"暗部处刑人",true,40,1.2f));
        Check(shadowLoadout.Equip(0,2,ShadowData.Id,true),"处刑人可装备第三槽");
        Check(shadowLoadout.CommitCast(2,0) && shadowLoadout.Remaining(ShadowData.Id)==39,"处刑人成功施放扣一次");
        Check(!shadowLoadout.CanCast(2,1f) && shadowLoadout.CanCast(2,1.21f),"处刑人满级冷却阻止连发");
        var m=new SpiritLoadout();
        m.Register(new SpiritDefinition("knight","黑骑士",true,-1,0));
        m.Register(new SpiritDefinition("test","仅测试技能",false,2,3));
        Check(!m.Equip(0,0,"knight",false),"禁止休息点外换装");
        Check(m.Equip(0,0,"knight",true),"装备黑骑士");
        Check(m.CommitCast(0,0)&&m.Remaining("knight")==-1,"无限次数");
        Check(m.Equip(0,1,"knight",true)&&m.Get(0,0)==null,"同组移动不复制");
        Check(m.Equip(0,2,"test",true)&&m.Equip(1,2,"test",true),"双组装备");
        Check(m.CommitCast(2,0)&&!m.CommitCast(2,1),"冷却阻止重复施放");
        Check(m.SwitchSet(false)&&!m.CanCast(2,1),"跨组共享冷却");
        Check(!m.SwitchSet(true)&&m.ActiveSet==1,"忙碌不能切组");
        Check(m.CommitCast(2,3)&&!m.CanCast(2,6),"次数耗尽");
        m.RefillAtRest(); Check(m.Remaining("test")==2&&m.CanCast(2,0),"休息补充");
        var snapshot=m.ExportSlots();
        Check(m.RestoreSlots(snapshot,0)&&m.ActiveSet==0,"快照恢复");
        snapshot[0]="unknown"; Check(!m.RestoreSlots(snapshot,1)&&m.ActiveSet==0,"无效快照原子拒绝");
        Check(m.Equip(0,1,null,true)&&!m.CanCast(1,10),"卸下不能施放");
        Check(!m.Equip(0,0,"unknown",true),"未注册技能拒绝");
        Check(m.RestoreUses("test",0)&&!m.CanCast(2,100),"恢复耗尽次数");
        Check(!m.RestoreUses("test",3)&&m.Remaining("test")==0,"拒绝超额次数");
        Check(Math.Abs(FxBladeData.Curve(new[]{0f,10f,20f},2f,.25f,.5f)-5f)<.0001f,"曲线使用偏置后索引而非重复归一化");
        Check(FxBladeData.Curve(new[]{2f,4f},1f,.5f,0f)==2f,"曲线起点钳制");
        Check(FxBladeData.Curve(new[]{2f,4f},1f,0f,10f)==4f,"曲线终点钳制");
        Check(FxBladeData.Curve(new[]{7f},0f,0f,1f)==7f,"常数曲线");
        Check(FxBladeData.Get(0,false).Length==3,"第一刀保留三层数据");
        Check(FxBladeData.Get(0,false)[2].col[0]==250f,"主刃HDR峰值不归一化");
        Check(Math.Abs(FxBladeData.Get(1,false)[0].col[0]-.8f)<.0001f,"第二刀同名发射器不串层");
        Check(FxBladeData.Get(4,false)[2].col[0]==300f,"第五刀独立HDR峰值");
        Check(FxBladeData.Get(0,false)[0].life==.4f,"阴影原始寿命独立保留");
        Check(FxBladeData.Get(0,false)[0].ang!=FxBladeData.Get(0,false)[2].ang,"阴影与主刃角度不强制合并");
        Check(FxBladeData.Get(0,false)[2].rotation[0]==-7f,"原始旋转曲线起点");
        Check(FxBladeData.Get(2,false)[0].rotation[0]==0f,"无旋转模块保持静止");
        string[] ground={"attack_A","attack_B","attack_C","attack_D","attack_E"};
        float[] groundTimes={.033333335f,.067190126f,.032308456f,.16666667f,.40000004f};
        for(int i=0;i<ground.Length;i++)
            Check(Math.Abs(FxBladeData.StrikeTime(ground[i])-groundTimes[i])<.00000001f,"地面逐刀通知精度 "+ground[i]);
        string[] air={"attack_air_A","attack_air_B","attack_air_C"};
        float[] airTimes={.032308456f,.06681067f,.0334521f};
        for(int i=0;i<air.Length;i++)
            Check(Math.Abs(FxBladeData.StrikeTime(air[i])-airTimes[i])<.00000001f,"空中逐刀通知精度 "+air[i]);
        Check(FxBladeData.StrikeTime("missing")==-1f,"未知动画不触发通知");
        Check(FxBladeData.Place("attack_B").x==50f && FxBladeData.Place("attack_stand_B").x==40f,"前进和站立动画通知不混用");
        Check(FxBladeData.Place("attack_air_C").x==-10f && FxBladeData.Place("attack_air_C").sy==.85f,"空中第三刀独立变换");
        Check(FxBladeData.Place("attack_A").sy==.48f,"视觉缩放不取伤害框倍率");
        Check(FxBladeData.Place("attack_A").angle==-5f,"通知角度保留有符号值");
        Check(FxBladeData.Place("missing").sx==1f && FxBladeData.Place("missing").sy==1f,"未知通知单位缩放");
        for(int i=0;i<ground.Length;i++)
            Check(FxBladeData.DamageEnd(ground[i])>FxBladeData.StrikeTime(ground[i]),"地面伤害窗口非空 "+ground[i]);
        for(int i=0;i<air.Length;i++)
            Check(FxBladeData.DamageEnd(air[i])==.2f,"空中原始关闭时点 "+air[i]);
        Check(FxBladeData.DamageEnd("attack_E")==.55f,"第五刀关闭时间独立于残影寿命");
        Check(FxBladeData.DamageEnd("missing")==-1f,"未知动画没有伤害窗口");
        Check(!FxBladeData.ShouldStrike(.02f,.03f,.2f,false,true,.016f),"前摇不触发");
        Check(FxBladeData.ShouldStrike(.03f,.03f,.2f,false,true,.016f),"开窗边界触发");
        Check(FxBladeData.ShouldStrike(.09f,.03f,.2f,false,true,.08f),"跨过起点仍在窗口内可触发");
        Check(!FxBladeData.ShouldStrike(.3f,.03f,.2f,false,true,.3f),"跨过完整窗口禁止补伤害");
        Check(!FxBladeData.ShouldStrike(.1f,.03f,.2f,true,true,.016f),"同刀只触发一次");
        Check(!FxBladeData.ShouldStrike(.1f,.03f,.2f,false,false,.016f),"旧动画轨道不触发");
        Check(!FxBladeData.ShouldStrike(.1f,.03f,.2f,false,true,0f),"暂停不触发");
        Check(!FxBladeData.InDamageWindow(.2f,.03f,.2f),"关闭边界不含伤害");
        Check(!FxBladeData.InDamageWindow(.1f,-1f,.2f),"取消标记禁用窗口");
        // 第五刀贴地冲击：只在实测砸地时刻之后放行。
        Check(!FxBladeData.GroundImpactReady(.1073459f,FxBladeData.GroundImpactAt),"起手剑已触地也不得提前放冲击");
        Check(!FxBladeData.GroundImpactReady(.400f,FxBladeData.GroundImpactAt),"原版通知时刻仍不满足砸地");
        Check(!FxBladeData.GroundImpactReady(.620f-0.13f,FxBladeData.GroundImpactAt),"任何早于砸地的时刻都不放行");
        Check(FxBladeData.GroundImpactReady(FxBladeData.GroundImpactAt,FxBladeData.GroundImpactAt),"砸地时刻放行");
        Check(FxBladeData.GroundImpactReady(.90f,FxBladeData.GroundImpactAt),"跨帧仍会放行");
        // Impact follows the rendered blade, independently of the animated actor root.
        Check(Math.Abs(FxBladeData.GroundBedCenter(130.26f,133.09f)-131.675f)<.001f,"左向落点取剑身中心而非身后根节点");
        Check(Math.Abs(FxBladeData.GroundBedCenter(-133.09f,-130.26f)+131.675f)<.001f,"右向落点保持镜像一致");
        Check(FxBladeData.GroundBedCenter(6f,2f)==4f,"剑区间端点顺序不改变落点");
        Check(FxBladeData.GroundBedCenter(3f,3f)==3f,"退化剑区间不引入根偏移");
        Check(FxBladeData.GroundVisualEnvelope(-.1f,1f)==0f,"地面粒子出生前不可见");
        Check(FxBladeData.GroundVisualEnvelope(0f,1f)==0f,"地面粒子出生从零起亮");
        Check(FxBladeData.GroundVisualEnvelope(.1f,1f)>.99f,"地面粒子保留短亮度平台");
        Check(FxBladeData.GroundVisualEnvelope(.8f,1f)<FxBladeData.GroundVisualEnvelope(.5f,1f),"地面粒子尾段连续消退");
        Check(FxBladeData.GroundVisualEnvelope(1f,1f)==0f && FxBladeData.GroundVisualEnvelope(.1f,0f)==0f,"寿命终止或无效时不可见");
        Check(FxBladeData.GroundEmberMix(.1f,0f)==0f && FxBladeData.GroundEmberMix(.8f,1f)==1f,"粉紫首段与暖红末段分离");
        Check(FxBladeData.GroundEmberMix(.3f,0f)>FxBladeData.GroundEmberMix(.3f,1f),"各簇色变错开而非同时切色");
        Check(Math.Abs(FxBladeData.GroundSparkHeight(.1f,3f,4.8f,.5f)-1f)<.001f,"火屑弹道按秒积分");
        Check(FxBladeData.GroundSparkHeight(.1f,3f,4.8f,-1f)==.1f,"未出生火屑不倒飞");
        foreach(float speed in new[]{.5f,1f,2f,4f})
        {
            bool fired=false; int hits=0;
            for(int frame=0;frame<120;frame++)
            {
                float trackTime=frame*(1f/120f)*speed;
                if(FxBladeData.ShouldStrike(trackTime,.067190126f,.25f,fired,true,1f/120f)) { fired=true; hits++; }
            }
            Check(hits==1,"变速时间轴只触发一次 x"+speed);
        }
        var noiseGrid=new float[]{0,1,2,3};
        Check(BladePresentation.RepeatBilinear(noiseGrid,2,2,.25f,.25f)==0,"噪声采样像素中心");
        Check(BladePresentation.RepeatBilinear(noiseGrid,2,2,.5f,.5f)==1.5f,"噪声双线性中点");
        Check(BladePresentation.RepeatBilinear(noiseGrid,2,2,-.25f,.25f)==1,"噪声负坐标重复");
        Check(BladePresentation.RepeatBilinear(noiseGrid,2,2,1.25f,.25f)==0,"噪声跨周期重复");
        Check(BladePresentation.ShadowDissolve(.5f,0f,2f)==1f,"原版溶解起始覆盖饱和");
        Check(BladePresentation.ShadowDissolve(.5f,1f,2f)==0f,"原版溶解结束透明");
        Check(Math.Abs(BladePresentation.ShadowDissolve(.5f,.5f,2f)-.5f)<.00001f,"原版平滑溶解中点");
        Check(BladePresentation.ShadowDissolve(.8f,.6f,2f)<BladePresentation.ShadowDissolve(.2f,.6f,2f),"原版噪声高值先消退");
        Check(BladePresentation.AngleOffset(0,false,1)==2f,"第一刀相对上一版上调12度");
        Check(BladePresentation.AngleOffset(0,true,1)==2f,"空中第一刀同向调整");
        Check(BladePresentation.AngleOffset(3,false,1)==-24f,"第四刀相对上一版下调14度");
        Check(BladePresentation.AngleOffset(3,false,-1)==24f,"第四刀左朝向镜像");
        Check(BladePresentation.AngleOffset(1,false,1)==-10f,"第二刀不受角度调整影响");
        for(int segment=0;segment<5;segment++)
            Check(BladePresentation.UseOriginalKnightBlade(segment),"五刀原版材质分支 segment="+segment);
        Check(BladePresentation.SecondBladeAngle(56f,1f)==-56f && BladePresentation.SecondBladeAngle(56f,-1f)==56f,"第二刀起始角左右镜像");
        foreach(bool airborne in new[]{false,true})
        {
            var second=FxBladeData.Get(1,airborne);
            var sharedPose=BladePresentation.SecondBladePose(second);
            Check(sharedPose.ang==second[2].ang && sharedPose.ang!=second[0].ang,"第二刀暗影不使用分离初始角 air="+airborne);
            Check(sharedPose.sx==second[2].sx && sharedPose.sy==second[2].sy && sharedPose.roll==second[2].roll,"第二刀三层共用主刃几何 air="+airborne);
            foreach(float sampleAge in new[]{0f,.04f,.08f,.11f,.2f,.39f})
            {
                float poseRotation=BladePresentation.SecondBladePoseRotation(second,sampleAge,1f);
                float mainRotation=BladePresentation.SecondBladeRotation(second[2],2,sampleAge,1f);
                Check(Math.Abs(poseRotation-mainRotation)<.00001f,"第二刀共享姿态全寿命贴合主刃 air="+airborne+" age="+sampleAge);
                Check(Math.Abs(poseRotation+BladePresentation.SecondBladePoseRotation(second,sampleAge,-1f))<.00001f,"第二刀共享姿态左右镜像 air="+airborne+" age="+sampleAge);
            }
            Check(Math.Abs(BladePresentation.SecondBladePoseRotation(second,second[0].life,1f)-BladePresentation.SecondBladePoseRotation(second,second[2].life,1f))<.00001f,"第二刀长寿命暗影停留主刃末姿态 air="+airborne);
            Check(second.Length==3 && second[0].tex=="t_sword04" && second[2].tex=="t_sword03","第二刀原版三层贴图 air="+airborne);
            Check(BladePresentation.SecondBladeRotation(second[0],0,.2f,1f)==0f,"第二刀原版暗影旋转模块禁用 air="+airborne);
            float up=BladePresentation.SecondBladeRotation(second[2],2,.08f,1f);
            Check(up>0f,"第二刀右向亮刃向上旋转 air="+airborne);
            Check(Math.Abs(up+BladePresentation.SecondBladeRotation(second[2],2,.08f,-1f))<.00001f,"第二刀左向旋转镜像 air="+airborne);
            Check(Math.Abs(BladePresentation.SecondBladeRotation(second[2],2,5f,1f)-BladePresentation.SecondBladeRotation(second[2],2,second[2].life,1f))<.00001f,"第二刀寿命结束不继续旋转 air="+airborne);
        }
        Check(!BladePresentation.MaterialVisible(.199f,.2f,.45f),"暗影延迟期间不可见");
        Check(BladePresentation.MaterialVisible(.2f,.2f,.45f),"暗影在原始延迟结束时出现");
        Check(BladePresentation.MaterialTime(.2f,.2f,.45f)==0f,"暗影出现时从首帧开始");
        Check(Math.Abs(BladePresentation.MaterialTime(.425f,.2f,.45f)-.5f)<.00001f,"暗影颜色与溶解共用局部时间");
        Check(!BladePresentation.MaterialVisible(.651f,.2f,.45f),"暗影寿命结束后不可见");
        Check(Math.Abs(BladePresentation.RotationIntegral(new float[]{2f},0,0,.1f,.2f)-.2f)<.00001f,"固定角速度积分");
        Check(Math.Abs(BladePresentation.RotationIntegral(new float[]{0f,2f},1,0,.2f,.2f)-.2f)<.00001f,"线性角速度精确积分");
        Check(Math.Abs(BladePresentation.RotationIntegral(new float[]{0f,2f},2,.25f,.2f,.2f)-.2f)<.00001f,"带偏置曲线积分含钳制区间");
        Check(BladePresentation.RotationIntegral(new float[]{2f},0,0,5f,.2f)==.4f,"残影不继续积累旋转");
        Check(BladePresentation.RotationIntegral(new float[]{2f},0,0,-1f,.2f)==0f,"负时间旋转钳制");
        foreach (int fps in new int[]{15,30,60,144})
        {
            float angle=0f;
            for(int frame=0;frame<=fps;frame++) angle=BladePresentation.RotationIntegral(new float[]{0f,2f,1f},2,0,(float)frame/fps,.155f);
            Check(Math.Abs(angle-.19375f)<.00001f,"跨运动末帧旋转一致 fps="+fps);
        }
        Check(LedgeData.Low.InputLock==.1f && !LedgeData.Low.UseIK,"低攀原始输入锁与IK标志");
        Check(LedgeData.Middle.Animation==LedgeData.High.Animation,"中攀实际复用高攀动画");
        Check(LedgeData.High.InputLock==.35f && LedgeData.High.UseIK,"高攀原始输入锁与IK标志");
        Check(Math.Abs(LedgeData.Sample(LedgeData.Low,1,.06665f)-.5f)<.00001f,"低攀位移曲线插值");
        Check(LedgeData.Sample(LedgeData.High,1,.12f)==.1f,"高攀中段停顿保留");
        Check(LedgeData.Sample(LedgeData.High,2,1f)==1f,"高攀末端钳制");
        Check(LedgeData.Sample(LedgeData.High,2,-1f)==0f,"高攀起点钳制");
        foreach(var p in new[]{LedgeData.Low,LedgeData.High})
        {
            Check(LedgeMotion.Horizontal(p,0f)==0f,"攀沿起始横向进度为零 "+p.Animation);
            Check(LedgeMotion.Horizontal(p,LedgeMotion.Duration(p))==1f,"原曲线末端完成视觉前移 "+p.Animation);
            Check(LedgeMotion.Vertical(p,2f)==1f,"攀沿纵向终点钳制 "+p.Animation);
            Check(LedgeMotion.Horizontal(p,2f)==1f,"攀沿横向终点钳制 "+p.Animation);
            Check(LedgeMotion.Horizontal(p,-1f)==0f,"负时间横向进度钳制为零 "+p.Animation);
        }
        Check(!LedgeMotion.CanCatch(6f),"上升不抢跳跃");
        Check(!LedgeMotion.CanCatch(0f),"最高点不触发攀沿");
        Check(!LedgeMotion.CanCatch(-0.1f),"最高点微小速度不触发");
        Check(LedgeMotion.CanCatch(-0.2f),"明确下落才允许抓沿");
        Check(LedgeMotion.AnimationTime(0f,0.6f,0.5f)==0f,"抓沿出生显示首帧");
        Check(Math.Abs(LedgeMotion.AnimationTime(0.3f,0.6f,0.5f)-0.25f)<0.00001f,"动画位移共享进度");
        Check(LedgeMotion.AnimationTime(1f,0.6f,0.5f)==0.5f,"攀沿末帧钳制");
        foreach(var p in new[]{LedgeData.Low,LedgeData.High})
        {
            float clear=LedgeMotion.ClearanceTime(p), end=LedgeMotion.Duration(p);
            Check(LedgeMotion.BodyTransfer(p,clear)==0f,"碰撞框清边前不越墙 "+p.Animation);
            Check(LedgeMotion.BodyLift(p,clear)==1f,"清边时碰撞框已完全升高 "+p.Animation);
            Check(LedgeMotion.BodyTransfer(p,end)==1f,"碰撞和视觉同点结束 "+p.Animation);
            Check(Math.Abs(LedgeMotion.ClimbAnimationTime(p,0.2f,0.5f)-0.2f)<0.00001f,"动画不再按比例变速 "+p.Animation);
            Check(LedgeMotion.ClimbAnimationTime(p,2f,0.5f)==0.5f,"动画末帧钳制 "+p.Animation);
            Check(LedgeMotion.BodyLift(p,0f)==0f && LedgeMotion.BodyTransfer(p,0f)==0f,"碰撞框起点连续 "+p.Animation);
            bool valid=true;
            for(int i=0;i<=1000;i++) {
                float t=end*i/1000f;
                if(LedgeMotion.BodyTransfer(p,t)>0f && LedgeMotion.BodyLift(p,t)<0.99999f) valid=false;
            }
            Check(valid,"整条路径必须清边后才越墙 "+p.Animation);
        }
        Check(Math.Abs(LedgeMotion.TotalDuration(LedgeData.High,0.5f)-0.5f)<0.00001f,"高攀恢复0.5秒");
        Check(Math.Abs(LedgeMotion.TotalDuration(LedgeData.Low,0.367f)-0.367f)<0.00001f,"低攀保留位移后收势");
        Check(Math.Abs(LedgeMotion.Horizontal(LedgeData.High,0.233f)-0.47f)<0.00001f,"高攀中段已前移47%而非等最后");
        Check(GroaData.SourceRendererScale==.2f && GroaData.SourceRendererOffsetZ==-60f,"格罗亚继承缩放与自身脚底偏移");
        Check(Math.Abs(GroaData.WorldUnitsPerSourceUnit(.0048f)-.02f)<.000001f,"格罗亚原生1.2数据缩放与0.2渲染缩放分离");
        Check(Math.Abs(GroaData.WorldUnitsPerSourceUnit(.0096f)-.04f)<.000001f,"格罗亚判定尺寸随校准比例变化");
        Check(Math.Abs(GroaData.SkeletonScaleForLily(.004784f)-.0048f)<.000001f,"原生莉莉与格罗亚相同世界单位映射");
        foreach(float invalid in new[]{0f,-1f,float.NaN,float.PositiveInfinity}) {
            bool rejected=false;try { GroaData.WorldUnitsPerSourceUnit(invalid); } catch(ArgumentOutOfRangeException) { rejected=true; }
            Check(rejected,"格罗亚拒绝非法缩放 "+invalid);
        }
        Check(GroaData.MaxUses==15 && GroaData.Cooldown==4f,"格罗亚原版次数与冷却");
        for(int level=1;level<=6;level++) {
            var groaGround=GroaData.ForLevel(level,false);var groaAir=GroaData.ForLevel(level,true);
            int count=level>=6?3:level>=4?2:1;
            Check(groaGround.Windows.Length==count && groaAir.Windows.Length==count,"格罗亚等级连击数 "+level);
            Check(groaGround.Animation.Contains("attack_C") && groaAir.Animation.Contains("attack_D"),"格罗亚地空动作独立 "+level);
            foreach(var p in new[]{groaGround,groaAir}) {
                float end=-1;
                foreach(var w in p.Windows) {
                    Check(w.From>end && w.To>w.From && w.Bone=="Weapon_02","格罗亚窗口独立且绑定武器 "+level);
                    end=w.To;
                }
            }
        }
        Check(Math.Abs(GroaData.ForLevel(6,false).Windows[2].From-.7f)<.00001f && Math.Abs(GroaData.ForLevel(6,true).Windows[2].From-.62f)<.00001f,"格罗亚第三击地空时序不混用");
        // ---- EL animation notify audio ----
        // A cue fires exactly once at its own notify time, even when the
        // animation starts at 0.1s (no-warp executioner) or one frame jumps
        // the whole clip. This was the "sometimes no sound" regression.
        List<string> Simulate(SpiritAudioTracker t,string role,string anim,float start,float end) {
            var played=new List<string>();
            for(float x=start;x<=end+1e-6f;x+=1f/120f)played.AddRange(t.Advance(role,anim,x));
            return played;
        }
        var audio=new SpiritAudioTracker();
        var noWarp=Simulate(audio,"shadow","attack_B",.1f,1.2f);
        Check(noWarp.Count==3 && noWarp.Contains("spirit_8.wav") && noWarp.Contains("spirit_5.wav") && noWarp.Contains("spirit_2.wav"),"无瞬移斩首者三个音效全部触发");
        var warpCast=Simulate(audio,"shadow","attack_B",0f,1.2f);
        Check(warpCast.Count==3,"有瞬移斩首者再召唤仍三个音效");
        var timed=new List<float>();var timing=new SpiritAudioTracker();
        for(float x=0f;x<=1.2f;x+=1f/120f)if(timing.Advance("shadow","attack_B",x).Length>0)timed.Add(x);
        Check(timed.Count==3 && Math.Abs(timed[0]-.110613845f)<.02f && Math.Abs(timed[1]-.16214985f)<.02f && Math.Abs(timed[2]-.33184156f)<.02f,"斩首者音效按原版通知时间分散而非挤首帧");
        var fifth=Simulate(new SpiritAudioTracker(),"knight","attack_E",0f,1f);
        Check(fifth.Count==3 && fifth.Contains("spirit_0.wav") && fifth.Contains("spirit_5.wav") && fifth.Contains("spirit_4.wav"),"黑骑士第五刀三个音效");
        int knightFrames=0;var knightTiming=new SpiritAudioTracker();
        for(float x=0f;x<=1f;x+=1f/120f)if(knightTiming.Advance("knight","attack_E",x).Length>0)knightFrames++;
        Check(knightFrames==3,"黑骑士三个音效分布在不同帧");
        var witch=Simulate(new SpiritAudioTracker(),"witch","attack_C",0f,.9f);
        Check(witch.Count==2 && witch.Contains("spirit_1.wav") && witch.Contains("spirit_6.wav"),"魔女C动作两个音效");
        var jump=new SpiritAudioTracker();
        Check(jump.Advance("shadow","attack_B",1f).Length==3,"单帧跳过整段动画仍不丢音效");
        Check(jump.Advance("shadow","attack_B",1f).Length==0,"同一动画时间不重复播放");
        Check(jump.Advance("shadow","attack_B",0f).Length==0,"会话回退首帧未到通知时间");
        Check(jump.Advance("shadow","attack_B",.12f).Length==1,"新会话按通知重新触发");
        Check(audio.Advance("shadow","attack_B",float.NaN).Length==0 && audio.Advance("shadow","attack_B",float.PositiveInfinity).Length==0,"非法动画时间不播音效");
        Check(new SpiritAudioTracker().Advance("groa","attack_C",1f).Length==0,"未登记动画不误播音效");
        foreach(var cue in SpiritAudioData.All)Check(cue.Time>0f && cue.Time<2f && cue.File.EndsWith(".wav"),"音效通知时间与文件名有效 "+cue.Role+"/"+cue.Animation);
        Console.WriteLine("TOTAL "+n+" passed");
    }
}
