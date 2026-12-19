// 自动生成：EL 黑骑士刀光三层网格参数（tools/el_extract/build_blade_table.py）
// 来源：EL 原始 ps_s5000_* 的 LineShadow / LineLight / Main 网格发射器
// 每层每次挥砍只发射 1 个网格粒子（Rate=0, Burst{Count:1,Time:0}），
// 弧线形状来自贴图本身，四边形只做定角摆放 + 轻微转动。
// 原始HDR样本保持不变；索引 = clamp((time-TimeBias)*TimeScale, 0, count-1)。
using System;

namespace LilyMod
{
    public static class FxBladeData
    {
        public struct Layer
        {
            public string tex;      // skin/fx/*.png 基名
            public float life;      // 粒子寿命（秒）
            public int count;       // 本次发射的粒子数（EL 实为 1）
            public float ang;       // 画面内摆放角（度，Yaw）
            public float roll;      // 出画倾角（弧度，用于纵向透视压缩 cos）
            public float r0, r1;    // 角速度曲线端点（rad/s）
            public float rts;       // 角速度曲线 TimeScale
            public float[] rotation; public float rotationScale, rotationBias;
            public float sx, sy;    // 相对 mesh(100UE) 的尺寸倍率
            public float[] col;     // 颜色曲线（N*3，RGB 0-1）
            public float[] alp;     // 透明度曲线（N）
            public float cts, ctb;  // 颜色曲线 TimeScale / TimeBias
            public float ats, atb;  // 透明度曲线 TimeScale / TimeBias
        }

        public static float StrikeTime(string animation) { switch(animation) {
            case "attack_A": return 0.033333335f;
            case "attack_B": return 0.067190126f;
            case "attack_C": return 0.032308456f;
            case "attack_stand_A": return 0.033333335f;
            case "attack_stand_B": return 0.066667f;
            case "attack_stand_C": return 0.033333f;
            case "attack_air_A": return 0.032308456f;
            case "attack_air_B": return 0.06681067f;
            case "attack_air_C": return 0.0334521f;
            case "attack_D": return 0.16666667f;
            case "attack_E": return 0.40000004f;
            case "attack_air_D": return 0.1672605f;
            case "attack_air_E": return 0.4334052f;
            case "attack_stand_E": return 0.401227f;
            case "attack_stand_D": return 0.16666667f;
            case "attack_SP_Lv1": return 0.01830373f;
            case "attack_SP_Lv2": return 0.018304f;
            case "attack_air_SP_Lv1": return 0.018304f;
            case "attack_SP_Lv3": return 0.018304f;
            case "attack_air_SP_Lv2": return 0.018304f;
            case "attack_air_SP_Lv3": return 0.018304f;
            default: return -1f; } }
        public static float DamageEnd(string animation) { switch(animation) {
            case "attack_air_A": return 0.2f;
            case "attack_air_B": return 0.2f;
            case "attack_air_C": return 0.2f;
            case "attack_air_D": return 0.35f;
            case "attack_air_E": return 0.55f;
            case "attack_A": return 0.2f;
            case "attack_B": return 0.25f;
            case "attack_C": return 0.2f;
            case "attack_D": return 0.35f;
            case "attack_E": return 0.55f;
            case "attack_stand_A": return 0.2f;
            case "attack_stand_B": return 0.25f;
            case "attack_stand_C": return 0.2f;
            case "attack_stand_D": return 0.35f;
            case "attack_stand_E": return 0.55f;
            default: return -1f; } }
        public struct Placement { public float x,y,sx,sy,angle; }
        public static Placement Place(string animation) { switch(animation) {
            case "attack_A": return new Placement { x=0f,y=120f,sx=1f,sy=0.48f,angle=-5f };
            case "attack_B": return new Placement { x=50f,y=130f,sx=0.9f,sy=0.65f,angle=-12f };
            case "attack_C": return new Placement { x=10f,y=110f,sx=1f,sy=0.65f,angle=0f };
            case "attack_stand_A": return new Placement { x=0f,y=120f,sx=1f,sy=0.48f,angle=-5f };
            case "attack_stand_B": return new Placement { x=40f,y=130f,sx=0.9f,sy=0.65f,angle=0f };
            case "attack_stand_C": return new Placement { x=10f,y=110f,sx=1f,sy=0.65f,angle=0f };
            case "attack_air_A": return new Placement { x=25f,y=128f,sx=1f,sy=0.48f,angle=-5f };
            case "attack_air_B": return new Placement { x=30f,y=130f,sx=0.9f,sy=0.65f,angle=-12f };
            case "attack_air_C": return new Placement { x=-10f,y=135f,sx=1.15f,sy=0.85f,angle=-10f };
            case "attack_D": return new Placement { x=50f,y=103f,sx=1f,sy=0.25f,angle=-10f };
            case "attack_E": return new Placement { x=0f,y=100f,sx=1.2f,sy=1.2f,angle=0f };
            case "attack_air_D": return new Placement { x=50f,y=115f,sx=1f,sy=0.25f,angle=-10f };
            case "attack_air_E": return new Placement { x=40f,y=100f,sx=1.2f,sy=1.2f,angle=20f };
            case "attack_stand_E": return new Placement { x=50f,y=100f,sx=1.2f,sy=1.2f,angle=0f };
            case "attack_stand_D": return new Placement { x=50f,y=103f,sx=1f,sy=0.25f,angle=-10f };
            case "attack_SP_Lv1": return new Placement { x=0f,y=5f,sx=1f,sy=1f,angle=0f };
            case "attack_SP_Lv2": return new Placement { x=0f,y=5f,sx=1f,sy=1f,angle=0f };
            case "attack_air_SP_Lv1": return new Placement { x=0f,y=5f,sx=1f,sy=1f,angle=0f };
            case "attack_SP_Lv3": return new Placement { x=0f,y=5f,sx=1f,sy=1f,angle=0f };
            case "attack_air_SP_Lv2": return new Placement { x=0f,y=5f,sx=1f,sy=1f,angle=0f };
            case "attack_air_SP_Lv3": return new Placement { x=0f,y=5f,sx=1f,sy=1f,angle=0f };
            default: return new Placement {sx=1f,sy=1f}; } }
        // A skipped complete window must never create a late hit.
        public static bool InDamageWindow(float time, float start, float end) {
            return start >= 0f && end > start && time >= start && time < end; }
        /// <summary>
        /// 第五刀贴地冲击的放行时刻（秒，动画本地时间）。
        /// 由 probe-sword 在骨骼上实测：大剑最低点 t=0.467 时离地 0.64u、
        /// t=0.490 时 0.17u、t=0.513 时 -0.02u，即真正砸地约在 0.51。
        /// 原先用"剑尖触地"判定永远过不了——剑平躺时 UV 剑尖点始终悬空约 0.16u，
        /// 于是每次都掉进 0.62 兜底，比真实砸地晚 0.11 秒才起特效。
        /// </summary>
        public const float GroundImpactAt = 0.495f;
        public static bool GroundImpactReady(float time, float impactAt) {
            return time >= impactAt; }
        /// <summary>
        /// 第五刀地面光柱丛的中心相对骑士脚下的前移量。
        /// 以当前剑网格世界坐标范围定位，不把角色根节点误当动画中的脚底。
        /// 2026-11-01 实机截图及日志证实根节点偏移把特效放到了莉莉一侧。
        /// 使用区间中心自然支持左右镜像，不再另乘朝向或重复加根节点。
        /// </summary>
        public static float GroundBedCenter(float bladeLo,float bladeHi) {
            return bladeLo*.5f+bladeHi*.5f; }
        // Screenshot-guided host presentation, not recovered UE shader constants.
        // Particle age is seconds since birth; no damage/animation timing uses these.
        public static float GroundVisualEnvelope(float age,float life) {
            if(life<=0f || age<=0f || age>=life)return 0f;
            float t=age/life;
            float rise=System.Math.Min(1f,age/.025f);
            float tail=System.Math.Max(0f,System.Math.Min(1f,(1f-t)/.65f));
            return rise*tail*tail*(3f-2f*tail); }
        public static float GroundEmberMix(float elapsed,float variation) {
            float t=System.Math.Max(0f,System.Math.Min(1f,(elapsed-.16f-variation*.09f)/.34f));
            return t*t*(3f-2f*t); }
        public static float GroundSparkHeight(float y,float speed,float gravity,float age) {
            float t=System.Math.Max(0f,age);
            return y+speed*t-.5f*gravity*t*t; }
        public static bool ShouldStrike(float time, float start, float end, bool fired, bool sameTrack, float delta) {
            return !fired && sameTrack && delta > 0f && InDamageWindow(time,start,end); }
        public const int CurveN = 8;

        // ps_s5000_a
        static readonly Layer[] SA = new Layer[]
        {
            new Layer { tex="t_sword02", life=0.4f, count=1, ang=37.8152148f, roll=0f,
                r0=-2f, r1=-0.1f, rts=3.3333f, sx=5f, sy=2.5f,
                cts=1.6666666f, ctb=0.2f, ats=6.6666665f, atb=0f,
                rotation=new float[]{-2f,-0.1f}, rotationScale=3.3333333f, rotationBias=0f,
                col=new float[] { 0.8f,0f,0f,0.05f,0f,0f },
                alp=new float[] { 0f,1f } },
            new Layer { tex="t_sword02", life=0.16f, count=1, ang=0f, roll=0f,
                r0=-7f, r1=-0.2f, rts=1.3333f, sx=5f, sy=2.5f,
                cts=127f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-7f,-0.2f}, rotationScale=1.3333334f, rotationBias=0f,
                col=new float[] { 1f,0f,15f,1.183727f,0f,14.805775f,1.367454f,0f,14.611548f,1.5511811f,0f,14.417323f,1.7349081f,0f,14.223097f,1.9186351f,0f,14.028872f,2.1023622f,0f,13.834645f,2.2860892f,0f,13.64042f,2.4698162f,0f,13.446195f,2.653543f,0f,13.251968f,2.8372703f,0f,13.057743f,3.0209973f,0f,12.863517f,3.2047243f,0f,12.6692915f,3.3884513f,0f,12.475065f,3.5721784f,0f,12.28084f,3.7559054f,0f,12.086615f,3.9396324f,0f,11.892388f,4.1233597f,0f,11.698163f,4.307086f,0f,11.503937f,4.4908133f,0f,11.309711f,4.6745405f,0f,11.115486f,4.858268f,0f,10.92126f,5.0419946f,0f,10.727034f,5.225722f,0f,10.532808f,5.4094486f,0f,10.338583f,5.5931754f,0f,10.144358f,5.7769027f,0f,9.950131f,5.9606295f,0f,9.755905f,6.1443567f,0f,9.56168f,6.328084f,0f,9.367455f,6.511811f,0f,9.173228f,6.695538f,0f,8.979002f,6.879265f,0f,8.784777f,7.0629916f,0f,8.590551f,7.246719f,0f,8.396326f,7.4304457f,0f,8.202101f,7.6141725f,0f,8.0078745f,7.7979f,0f,7.813648f,7.981627f,0f,7.6194224f,8.165354f,0f,7.4251966f,8.349081f,0f,7.2309713f,8.532807f,0f,7.036746f,8.716536f,0f,6.8425198f,8.900262f,0f,6.6482944f,9.083989f,0f,6.454068f,9.267716f,0f,6.259842f,9.451444f,0f,6.0656166f,9.63517f,0f,5.8713913f,9.818897f,0f,5.677165f,10.0026245f,0f,5.4829397f,10.186351f,0f,5.2887144f,10.370078f,0f,5.094488f,10.553805f,0f,4.900263f,10.737533f,0f,4.7060366f,10.921259f,0f,4.5118113f,11.104987f,0f,4.317585f,11.288713f,0f,4.1233597f,11.47244f,0f,3.9291344f,11.656168f,0f,3.734908f,11.839894f,0f,3.5406828f,12.023622f,0f,3.3464565f,12.207349f,0f,3.1522312f,12.391076f,0f,2.958005f,12.574802f,0f,2.7637796f,12.75853f,0f,2.5695543f,12.942257f,0f,2.375328f,13.125983f,0f,2.1811028f,13.3097105f,0f,1.9868774f,13.493438f,0f,1.7926512f,13.677164f,0f,1.5984259f,13.860891f,0f,1.4042006f,14.044619f,0f,1.2099743f,14.228345f,0f,1.015749f,14.412073f,0f,0.82152176f,14.5958f,0f,0.62729645f,14.779528f,0f,0.43307018f,14.963254f,0f,0.23884487f,14.92126f,0f,0.1968504f,14.822835f,0f,0.1929134f,14.72441f,0f,0.18897639f,14.625984f,0f,0.18503939f,14.527559f,0f,0.18110238f,14.429134f,0f,0.17716537f,14.330709f,0f,0.17322837f,14.232284f,0f,0.16929136f,14.133859f,0f,0.16535436f,14.035434f,0f,0.16141735f,13.937009f,0f,0.15748034f,13.838583f,0f,0.15354331f,13.740157f,0f,0.14960629f,13.641732f,0f,0.14566928f,13.543307f,0f,0.14173228f,13.444881f,0f,0.13779527f,13.346457f,0f,0.13385826f,13.248032f,0f,0.12992126f,13.149607f,0f,0.12598425f,13.051182f,0f,0.12204725f,12.952756f,0f,0.11811025f,12.854331f,0f,0.11417324f,12.755906f,0f,0.110236235f,12.65748f,0f,0.10629923f,12.559055f,0f,0.10236222f,12.46063f,0f,0.09842521f,12.3622055f,0f,0.0944882f,12.26378f,0f,0.0905512f,12.165354f,0f,0.08661417f,12.066929f,0f,0.08267716f,11.968504f,0f,0.07874016f,11.870079f,0f,0.074803144f,11.771654f,0f,0.07086614f,11.673228f,0f,0.06692913f,11.574803f,0f,0.062992126f,11.476378f,0f,0.05905512f,11.377953f,0f,0.055118114f,11.279528f,0f,0.051181108f,11.181103f,0f,0.0472441f,11.082678f,0f,0.043307096f,10.984253f,0f,0.03937009f,10.885827f,0f,0.035433084f,10.787402f,0f,0.031496078f,10.688976f,0f,0.027559042f,10.590551f,0f,0.023622036f,10.4921255f,0f,0.01968503f,10.393701f,0f,0.015748024f,10.295276f,0f,0.011811018f,10.19685f,0f,0.007874012f,10.098425f,0f,0.003937006f,10f,0f,0f },
                alp=new float[] { 1f } },
            new Layer { tex="t_sword01", life=0.155f, count=1, ang=0f, roll=0f,
                r0=-7f, r1=-0.2f, rts=1.3333f, sx=5f, sy=2.5f,
                cts=1f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-7f,-0.2f}, rotationScale=1.3333334f, rotationBias=0f,
                col=new float[] { 250f,20f,10f,1f,0f,0f },
                alp=new float[] { 1f } },
        };

        // ps_s5000_b
        static readonly Layer[] SB = new Layer[]
        {
            new Layer { tex="t_sword04", life=0.4f, count=1, ang=56.1498644f, roll=0.5f,
                r0=-9f, r1=-0.1f, rts=7.6923f, sx=5f, sy=2.5f,
                cts=1.6666666f, ctb=0.2f, ats=6.6666665f, atb=0f,
                rotation=new float[]{-9f,-0.1f}, rotationScale=7.692308f, rotationBias=0.12f,
                col=new float[] { 0.8f,0f,0f,0.05f,0f,0f },
                alp=new float[] { 0f,1f } },
            new Layer { tex="t_sword04", life=0.12f, count=1, ang=31.512679f, roll=0.5f,
                r0=-9f, r1=0f, rts=1.25f, sx=5f, sy=2.5f,
                cts=127f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-9f,0f}, rotationScale=1.2500001f, rotationBias=0.1f,
                col=new float[] { 1f,0f,15f,1.183727f,0f,14.805775f,1.367454f,0f,14.611548f,1.5511811f,0f,14.417323f,1.7349081f,0f,14.223097f,1.9186351f,0f,14.028872f,2.1023622f,0f,13.834645f,2.2860892f,0f,13.64042f,2.4698162f,0f,13.446195f,2.653543f,0f,13.251968f,2.8372703f,0f,13.057743f,3.0209973f,0f,12.863517f,3.2047243f,0f,12.6692915f,3.3884513f,0f,12.475065f,3.5721784f,0f,12.28084f,3.7559054f,0f,12.086615f,3.9396324f,0f,11.892388f,4.1233597f,0f,11.698163f,4.307086f,0f,11.503937f,4.4908133f,0f,11.309711f,4.6745405f,0f,11.115486f,4.858268f,0f,10.92126f,5.0419946f,0f,10.727034f,5.225722f,0f,10.532808f,5.4094486f,0f,10.338583f,5.5931754f,0f,10.144358f,5.7769027f,0f,9.950131f,5.9606295f,0f,9.755905f,6.1443567f,0f,9.56168f,6.328084f,0f,9.367455f,6.511811f,0f,9.173228f,6.695538f,0f,8.979002f,6.879265f,0f,8.784777f,7.0629916f,0f,8.590551f,7.246719f,0f,8.396326f,7.4304457f,0f,8.202101f,7.6141725f,0f,8.0078745f,7.7979f,0f,7.813648f,7.981627f,0f,7.6194224f,8.165354f,0f,7.4251966f,8.349081f,0f,7.2309713f,8.532807f,0f,7.036746f,8.716536f,0f,6.8425198f,8.900262f,0f,6.6482944f,9.083989f,0f,6.454068f,9.267716f,0f,6.259842f,9.451444f,0f,6.0656166f,9.63517f,0f,5.8713913f,9.818897f,0f,5.677165f,10.0026245f,0f,5.4829397f,10.186351f,0f,5.2887144f,10.370078f,0f,5.094488f,10.553805f,0f,4.900263f,10.737533f,0f,4.7060366f,10.921259f,0f,4.5118113f,11.104987f,0f,4.317585f,11.288713f,0f,4.1233597f,11.47244f,0f,3.9291344f,11.656168f,0f,3.734908f,11.839894f,0f,3.5406828f,12.023622f,0f,3.3464565f,12.207349f,0f,3.1522312f,12.391076f,0f,2.958005f,12.574802f,0f,2.7637796f,12.75853f,0f,2.5695543f,12.942257f,0f,2.375328f,13.125983f,0f,2.1811028f,13.3097105f,0f,1.9868774f,13.493438f,0f,1.7926512f,13.677164f,0f,1.5984259f,13.860891f,0f,1.4042006f,14.044619f,0f,1.2099743f,14.228345f,0f,1.015749f,14.412073f,0f,0.82152176f,14.5958f,0f,0.62729645f,14.779528f,0f,0.43307018f,14.963254f,0f,0.23884487f,14.92126f,0f,0.1968504f,14.822835f,0f,0.1929134f,14.72441f,0f,0.18897639f,14.625984f,0f,0.18503939f,14.527559f,0f,0.18110238f,14.429134f,0f,0.17716537f,14.330709f,0f,0.17322837f,14.232284f,0f,0.16929136f,14.133859f,0f,0.16535436f,14.035434f,0f,0.16141735f,13.937009f,0f,0.15748034f,13.838583f,0f,0.15354331f,13.740157f,0f,0.14960629f,13.641732f,0f,0.14566928f,13.543307f,0f,0.14173228f,13.444881f,0f,0.13779527f,13.346457f,0f,0.13385826f,13.248032f,0f,0.12992126f,13.149607f,0f,0.12598425f,13.051182f,0f,0.12204725f,12.952756f,0f,0.11811025f,12.854331f,0f,0.11417324f,12.755906f,0f,0.110236235f,12.65748f,0f,0.10629923f,12.559055f,0f,0.10236222f,12.46063f,0f,0.09842521f,12.3622055f,0f,0.0944882f,12.26378f,0f,0.0905512f,12.165354f,0f,0.08661417f,12.066929f,0f,0.08267716f,11.968504f,0f,0.07874016f,11.870079f,0f,0.074803144f,11.771654f,0f,0.07086614f,11.673228f,0f,0.06692913f,11.574803f,0f,0.062992126f,11.476378f,0f,0.05905512f,11.377953f,0f,0.055118114f,11.279528f,0f,0.051181108f,11.181103f,0f,0.0472441f,11.082678f,0f,0.043307096f,10.984253f,0f,0.03937009f,10.885827f,0f,0.035433084f,10.787402f,0f,0.031496078f,10.688976f,0f,0.027559042f,10.590551f,0f,0.023622036f,10.4921255f,0f,0.01968503f,10.393701f,0f,0.015748024f,10.295276f,0f,0.011811018f,10.19685f,0f,0.007874012f,10.098425f,0f,0.003937006f,10f,0f,0f },
                alp=new float[] { 1f } },
            new Layer { tex="t_sword03", life=0.11f, count=1, ang=31.512679f, roll=0.5f,
                r0=-10f, r1=0f, rts=1.25f, sx=5f, sy=2.5f,
                cts=1f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=1.2500001f, rotationBias=0.1f,
                col=new float[] { 250f,20f,10f,1f,0f,0f },
                alp=new float[] { 1f } },
        };

        // ps_s5000_c
        static readonly Layer[] SC = new Layer[]
        {
            new Layer { tex="t_sword04", life=0.4f, count=1, ang=46.9825396f, roll=0f,
                r0=0f, r1=0f, rts=1f, sx=5f, sy=2.5f,
                cts=1.6666666f, ctb=0.2f, ats=6.6666665f, atb=0f,
                rotation=new float[]{0f}, rotationScale=0f, rotationBias=0f,
                col=new float[] { 0.8f,0f,0f,0.05f,0f,0f },
                alp=new float[] { 0f,1f } },
            new Layer { tex="t_sword04", life=0.18f, count=1, ang=4.5836624f, roll=0f,
                r0=-10f, r1=0f, rts=4.3478f, sx=5f, sy=2.5f,
                cts=127f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=4.347826f, rotationBias=0f,
                col=new float[] { 1f,0f,15f,1.183727f,0f,14.805775f,1.367454f,0f,14.611548f,1.5511811f,0f,14.417323f,1.7349081f,0f,14.223097f,1.9186351f,0f,14.028872f,2.1023622f,0f,13.834645f,2.2860892f,0f,13.64042f,2.4698162f,0f,13.446195f,2.653543f,0f,13.251968f,2.8372703f,0f,13.057743f,3.0209973f,0f,12.863517f,3.2047243f,0f,12.6692915f,3.3884513f,0f,12.475065f,3.5721784f,0f,12.28084f,3.7559054f,0f,12.086615f,3.9396324f,0f,11.892388f,4.1233597f,0f,11.698163f,4.307086f,0f,11.503937f,4.4908133f,0f,11.309711f,4.6745405f,0f,11.115486f,4.858268f,0f,10.92126f,5.0419946f,0f,10.727034f,5.225722f,0f,10.532808f,5.4094486f,0f,10.338583f,5.5931754f,0f,10.144358f,5.7769027f,0f,9.950131f,5.9606295f,0f,9.755905f,6.1443567f,0f,9.56168f,6.328084f,0f,9.367455f,6.511811f,0f,9.173228f,6.695538f,0f,8.979002f,6.879265f,0f,8.784777f,7.0629916f,0f,8.590551f,7.246719f,0f,8.396326f,7.4304457f,0f,8.202101f,7.6141725f,0f,8.0078745f,7.7979f,0f,7.813648f,7.981627f,0f,7.6194224f,8.165354f,0f,7.4251966f,8.349081f,0f,7.2309713f,8.532807f,0f,7.036746f,8.716536f,0f,6.8425198f,8.900262f,0f,6.6482944f,9.083989f,0f,6.454068f,9.267716f,0f,6.259842f,9.451444f,0f,6.0656166f,9.63517f,0f,5.8713913f,9.818897f,0f,5.677165f,10.0026245f,0f,5.4829397f,10.186351f,0f,5.2887144f,10.370078f,0f,5.094488f,10.553805f,0f,4.900263f,10.737533f,0f,4.7060366f,10.921259f,0f,4.5118113f,11.104987f,0f,4.317585f,11.288713f,0f,4.1233597f,11.47244f,0f,3.9291344f,11.656168f,0f,3.734908f,11.839894f,0f,3.5406828f,12.023622f,0f,3.3464565f,12.207349f,0f,3.1522312f,12.391076f,0f,2.958005f,12.574802f,0f,2.7637796f,12.75853f,0f,2.5695543f,12.942257f,0f,2.375328f,13.125983f,0f,2.1811028f,13.3097105f,0f,1.9868774f,13.493438f,0f,1.7926512f,13.677164f,0f,1.5984259f,13.860891f,0f,1.4042006f,14.044619f,0f,1.2099743f,14.228345f,0f,1.015749f,14.412073f,0f,0.82152176f,14.5958f,0f,0.62729645f,14.779528f,0f,0.43307018f,14.963254f,0f,0.23884487f,14.92126f,0f,0.1968504f,14.822835f,0f,0.1929134f,14.72441f,0f,0.18897639f,14.625984f,0f,0.18503939f,14.527559f,0f,0.18110238f,14.429134f,0f,0.17716537f,14.330709f,0f,0.17322837f,14.232284f,0f,0.16929136f,14.133859f,0f,0.16535436f,14.035434f,0f,0.16141735f,13.937009f,0f,0.15748034f,13.838583f,0f,0.15354331f,13.740157f,0f,0.14960629f,13.641732f,0f,0.14566928f,13.543307f,0f,0.14173228f,13.444881f,0f,0.13779527f,13.346457f,0f,0.13385826f,13.248032f,0f,0.12992126f,13.149607f,0f,0.12598425f,13.051182f,0f,0.12204725f,12.952756f,0f,0.11811025f,12.854331f,0f,0.11417324f,12.755906f,0f,0.110236235f,12.65748f,0f,0.10629923f,12.559055f,0f,0.10236222f,12.46063f,0f,0.09842521f,12.3622055f,0f,0.0944882f,12.26378f,0f,0.0905512f,12.165354f,0f,0.08661417f,12.066929f,0f,0.08267716f,11.968504f,0f,0.07874016f,11.870079f,0f,0.074803144f,11.771654f,0f,0.07086614f,11.673228f,0f,0.06692913f,11.574803f,0f,0.062992126f,11.476378f,0f,0.05905512f,11.377953f,0f,0.055118114f,11.279528f,0f,0.051181108f,11.181103f,0f,0.0472441f,11.082678f,0f,0.043307096f,10.984253f,0f,0.03937009f,10.885827f,0f,0.035433084f,10.787402f,0f,0.031496078f,10.688976f,0f,0.027559042f,10.590551f,0f,0.023622036f,10.4921255f,0f,0.01968503f,10.393701f,0f,0.015748024f,10.295276f,0f,0.011811018f,10.19685f,0f,0.007874012f,10.098425f,0f,0.003937006f,10f,0f,0f },
                alp=new float[] { 1f } },
            new Layer { tex="t_sword03", life=0.155f, count=1, ang=2.864789f, roll=0f,
                r0=-10f, r1=0f, rts=4.3478f, sx=5f, sy=2.5f,
                cts=1f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=4.347826f, rotationBias=0f,
                col=new float[] { 250f,20f,10f,1f,0f,0f },
                alp=new float[] { 1f } },
        };

        // ps_s5000_d
        static readonly Layer[] SD = new Layer[]
        {
            new Layer { tex="t_sword04", life=0.4f, count=1, ang=27.5019744f, roll=0.5f,
                r0=0f, r1=0f, rts=1f, sx=5f, sy=2.5f,
                cts=1.6666666f, ctb=0.2f, ats=6.6666665f, atb=0f,
                rotation=new float[]{0f}, rotationScale=0f, rotationBias=0f,
                col=new float[] { 0.8f,0f,0f,0.05f,0f,0f },
                alp=new float[] { 0f,1f } },
            new Layer { tex="t_sword04", life=0.155f, count=1, ang=56.1498644f, roll=0.5f,
                r0=-10f, r1=0f, rts=1.7241f, sx=5f, sy=2.5f,
                cts=127f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=1.724138f, rotationBias=0f,
                col=new float[] { 1f,0f,15f,1.183727f,0f,14.805775f,1.367454f,0f,14.611548f,1.5511811f,0f,14.417323f,1.7349081f,0f,14.223097f,1.9186351f,0f,14.028872f,2.1023622f,0f,13.834645f,2.2860892f,0f,13.64042f,2.4698162f,0f,13.446195f,2.653543f,0f,13.251968f,2.8372703f,0f,13.057743f,3.0209973f,0f,12.863517f,3.2047243f,0f,12.6692915f,3.3884513f,0f,12.475065f,3.5721784f,0f,12.28084f,3.7559054f,0f,12.086615f,3.9396324f,0f,11.892388f,4.1233597f,0f,11.698163f,4.307086f,0f,11.503937f,4.4908133f,0f,11.309711f,4.6745405f,0f,11.115486f,4.858268f,0f,10.92126f,5.0419946f,0f,10.727034f,5.225722f,0f,10.532808f,5.4094486f,0f,10.338583f,5.5931754f,0f,10.144358f,5.7769027f,0f,9.950131f,5.9606295f,0f,9.755905f,6.1443567f,0f,9.56168f,6.328084f,0f,9.367455f,6.511811f,0f,9.173228f,6.695538f,0f,8.979002f,6.879265f,0f,8.784777f,7.0629916f,0f,8.590551f,7.246719f,0f,8.396326f,7.4304457f,0f,8.202101f,7.6141725f,0f,8.0078745f,7.7979f,0f,7.813648f,7.981627f,0f,7.6194224f,8.165354f,0f,7.4251966f,8.349081f,0f,7.2309713f,8.532807f,0f,7.036746f,8.716536f,0f,6.8425198f,8.900262f,0f,6.6482944f,9.083989f,0f,6.454068f,9.267716f,0f,6.259842f,9.451444f,0f,6.0656166f,9.63517f,0f,5.8713913f,9.818897f,0f,5.677165f,10.0026245f,0f,5.4829397f,10.186351f,0f,5.2887144f,10.370078f,0f,5.094488f,10.553805f,0f,4.900263f,10.737533f,0f,4.7060366f,10.921259f,0f,4.5118113f,11.104987f,0f,4.317585f,11.288713f,0f,4.1233597f,11.47244f,0f,3.9291344f,11.656168f,0f,3.734908f,11.839894f,0f,3.5406828f,12.023622f,0f,3.3464565f,12.207349f,0f,3.1522312f,12.391076f,0f,2.958005f,12.574802f,0f,2.7637796f,12.75853f,0f,2.5695543f,12.942257f,0f,2.375328f,13.125983f,0f,2.1811028f,13.3097105f,0f,1.9868774f,13.493438f,0f,1.7926512f,13.677164f,0f,1.5984259f,13.860891f,0f,1.4042006f,14.044619f,0f,1.2099743f,14.228345f,0f,1.015749f,14.412073f,0f,0.82152176f,14.5958f,0f,0.62729645f,14.779528f,0f,0.43307018f,14.963254f,0f,0.23884487f,14.92126f,0f,0.1968504f,14.822835f,0f,0.1929134f,14.72441f,0f,0.18897639f,14.625984f,0f,0.18503939f,14.527559f,0f,0.18110238f,14.429134f,0f,0.17716537f,14.330709f,0f,0.17322837f,14.232284f,0f,0.16929136f,14.133859f,0f,0.16535436f,14.035434f,0f,0.16141735f,13.937009f,0f,0.15748034f,13.838583f,0f,0.15354331f,13.740157f,0f,0.14960629f,13.641732f,0f,0.14566928f,13.543307f,0f,0.14173228f,13.444881f,0f,0.13779527f,13.346457f,0f,0.13385826f,13.248032f,0f,0.12992126f,13.149607f,0f,0.12598425f,13.051182f,0f,0.12204725f,12.952756f,0f,0.11811025f,12.854331f,0f,0.11417324f,12.755906f,0f,0.110236235f,12.65748f,0f,0.10629923f,12.559055f,0f,0.10236222f,12.46063f,0f,0.09842521f,12.3622055f,0f,0.0944882f,12.26378f,0f,0.0905512f,12.165354f,0f,0.08661417f,12.066929f,0f,0.08267716f,11.968504f,0f,0.07874016f,11.870079f,0f,0.074803144f,11.771654f,0f,0.07086614f,11.673228f,0f,0.06692913f,11.574803f,0f,0.062992126f,11.476378f,0f,0.05905512f,11.377953f,0f,0.055118114f,11.279528f,0f,0.051181108f,11.181103f,0f,0.0472441f,11.082678f,0f,0.043307096f,10.984253f,0f,0.03937009f,10.885827f,0f,0.035433084f,10.787402f,0f,0.031496078f,10.688976f,0f,0.027559042f,10.590551f,0f,0.023622036f,10.4921255f,0f,0.01968503f,10.393701f,0f,0.015748024f,10.295276f,0f,0.011811018f,10.19685f,0f,0.007874012f,10.098425f,0f,0.003937006f,10f,0f,0f },
                alp=new float[] { 1f } },
            new Layer { tex="t_sword03", life=0.155f, count=1, ang=56.1498644f, roll=0.5f,
                r0=-10f, r1=0f, rts=1.7241f, sx=5f, sy=2.5f,
                cts=1f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=1.724138f, rotationBias=0f,
                col=new float[] { 250f,20f,10f,1f,0f,0f },
                alp=new float[] { 1f } },
        };

        // ps_s5000_e_01
        static readonly Layer[] SE = new Layer[]
        {
            new Layer { tex="t_sword04", life=0.4f, count=1, ang=51.566202f, roll=0f,
                r0=0f, r1=0f, rts=1f, sx=5f, sy=2.5f,
                cts=1.6666666f, ctb=0.2f, ats=6.6666665f, atb=0f,
                rotation=new float[]{0f}, rotationScale=0f, rotationBias=0f,
                col=new float[] { 0.8f,0f,0f,0.05f,0f,0f },
                alp=new float[] { 0f,1f } },
            new Layer { tex="t_sword04", life=0.155f, count=1, ang=8.594367f, roll=0f,
                r0=-10f, r1=0f, rts=3.5714f, sx=5f, sy=2.5f,
                cts=127f, ctb=0f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=3.5714285f, rotationBias=0f,
                col=new float[] { 1f,0f,15f,1.183727f,0f,14.805775f,1.367454f,0f,14.611548f,1.5511811f,0f,14.417323f,1.7349081f,0f,14.223097f,1.9186351f,0f,14.028872f,2.1023622f,0f,13.834645f,2.2860892f,0f,13.64042f,2.4698162f,0f,13.446195f,2.653543f,0f,13.251968f,2.8372703f,0f,13.057743f,3.0209973f,0f,12.863517f,3.2047243f,0f,12.6692915f,3.3884513f,0f,12.475065f,3.5721784f,0f,12.28084f,3.7559054f,0f,12.086615f,3.9396324f,0f,11.892388f,4.1233597f,0f,11.698163f,4.307086f,0f,11.503937f,4.4908133f,0f,11.309711f,4.6745405f,0f,11.115486f,4.858268f,0f,10.92126f,5.0419946f,0f,10.727034f,5.225722f,0f,10.532808f,5.4094486f,0f,10.338583f,5.5931754f,0f,10.144358f,5.7769027f,0f,9.950131f,5.9606295f,0f,9.755905f,6.1443567f,0f,9.56168f,6.328084f,0f,9.367455f,6.511811f,0f,9.173228f,6.695538f,0f,8.979002f,6.879265f,0f,8.784777f,7.0629916f,0f,8.590551f,7.246719f,0f,8.396326f,7.4304457f,0f,8.202101f,7.6141725f,0f,8.0078745f,7.7979f,0f,7.813648f,7.981627f,0f,7.6194224f,8.165354f,0f,7.4251966f,8.349081f,0f,7.2309713f,8.532807f,0f,7.036746f,8.716536f,0f,6.8425198f,8.900262f,0f,6.6482944f,9.083989f,0f,6.454068f,9.267716f,0f,6.259842f,9.451444f,0f,6.0656166f,9.63517f,0f,5.8713913f,9.818897f,0f,5.677165f,10.0026245f,0f,5.4829397f,10.186351f,0f,5.2887144f,10.370078f,0f,5.094488f,10.553805f,0f,4.900263f,10.737533f,0f,4.7060366f,10.921259f,0f,4.5118113f,11.104987f,0f,4.317585f,11.288713f,0f,4.1233597f,11.47244f,0f,3.9291344f,11.656168f,0f,3.734908f,11.839894f,0f,3.5406828f,12.023622f,0f,3.3464565f,12.207349f,0f,3.1522312f,12.391076f,0f,2.958005f,12.574802f,0f,2.7637796f,12.75853f,0f,2.5695543f,12.942257f,0f,2.375328f,13.125983f,0f,2.1811028f,13.3097105f,0f,1.9868774f,13.493438f,0f,1.7926512f,13.677164f,0f,1.5984259f,13.860891f,0f,1.4042006f,14.044619f,0f,1.2099743f,14.228345f,0f,1.015749f,14.412073f,0f,0.82152176f,14.5958f,0f,0.62729645f,14.779528f,0f,0.43307018f,14.963254f,0f,0.23884487f,14.92126f,0f,0.1968504f,14.822835f,0f,0.1929134f,14.72441f,0f,0.18897639f,14.625984f,0f,0.18503939f,14.527559f,0f,0.18110238f,14.429134f,0f,0.17716537f,14.330709f,0f,0.17322837f,14.232284f,0f,0.16929136f,14.133859f,0f,0.16535436f,14.035434f,0f,0.16141735f,13.937009f,0f,0.15748034f,13.838583f,0f,0.15354331f,13.740157f,0f,0.14960629f,13.641732f,0f,0.14566928f,13.543307f,0f,0.14173228f,13.444881f,0f,0.13779527f,13.346457f,0f,0.13385826f,13.248032f,0f,0.12992126f,13.149607f,0f,0.12598425f,13.051182f,0f,0.12204725f,12.952756f,0f,0.11811025f,12.854331f,0f,0.11417324f,12.755906f,0f,0.110236235f,12.65748f,0f,0.10629923f,12.559055f,0f,0.10236222f,12.46063f,0f,0.09842521f,12.3622055f,0f,0.0944882f,12.26378f,0f,0.0905512f,12.165354f,0f,0.08661417f,12.066929f,0f,0.08267716f,11.968504f,0f,0.07874016f,11.870079f,0f,0.074803144f,11.771654f,0f,0.07086614f,11.673228f,0f,0.06692913f,11.574803f,0f,0.062992126f,11.476378f,0f,0.05905512f,11.377953f,0f,0.055118114f,11.279528f,0f,0.051181108f,11.181103f,0f,0.0472441f,11.082678f,0f,0.043307096f,10.984253f,0f,0.03937009f,10.885827f,0f,0.035433084f,10.787402f,0f,0.031496078f,10.688976f,0f,0.027559042f,10.590551f,0f,0.023622036f,10.4921255f,0f,0.01968503f,10.393701f,0f,0.015748024f,10.295276f,0f,0.011811018f,10.19685f,0f,0.007874012f,10.098425f,0f,0.003937006f,10f,0f,0f },
                alp=new float[] { 1f } },
            new Layer { tex="t_sword03", life=0.155f, count=1, ang=8.594367f, roll=0f,
                r0=-10f, r1=0f, rts=3.5714f, sx=5f, sy=2.5f,
                cts=1.25f, ctb=0.2f, ats=0f, atb=0f,
                rotation=new float[]{-10f,0f}, rotationScale=3.5714285f, rotationBias=0f,
                col=new float[] { 300f,20f,10f,1f,0f,0f },
                alp=new float[] { 1f } },
        };

        /// <summary>总表：索引 0-4 = 地面连段 a-e，5-7 = 空中 a-c</summary>
        public static readonly Layer[][] All = new Layer[][]
            { SA, SB, SC, SD, SE, SA, SB, SC };

        /// <summary>按连段与是否空中取刀光层。idx 超范围时退回第一刀。</summary>
        public static Layer[] Get(int idx, bool air)
        {
            int i = air ? 5 + idx : idx;
            if (i < 0 || i >= All.Length) i = 0;
            return All[i];
        }

        /// <summary>按归一化寿命 t 采样曲线（还原 EL 的 TimeScale/TimeBias 时间域）</summary>
        public static float Curve(float[] v, float ts, float tb, float t)
        {
            if (v == null || v.Length == 0) return 0f;
            if (v.Length == 1) return v[0];
            float x = Math.Max(0f, Math.Min((t - tb) * ts, v.Length - 1));
            if (x >= v.Length - 1) return v[v.Length - 1];
            int i = (int)x;
            return v[i] + (v[i + 1] - v[i]) * (x - i);
        }
    }
}