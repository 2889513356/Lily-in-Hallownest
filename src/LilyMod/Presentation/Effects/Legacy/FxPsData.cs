// 自动生成：EL 黑骑士斩击特效六发射器参数（tools/el_extract/build_cs_table.py 从 unity_fx.json 提取）
// 数据来源：EL pak 的 ps_s5000_* Cascade 粒子系统，单位 UE（÷200 ≈ HK units）
using System;
using UnityEngine;

namespace LilyMod
{
    public static class FxPsData
    {
        public struct Em
        {
            public string tex;    // 贴图基名（skin/fx/*.png）
            public float dur;    // 发射器持续（s）
            public float delay;  // 发射延迟（s）
            public float rate;   // 持续发射率（/s，0=纯爆发）
            public int burst;    // 首发爆发数
            public float life0, life1;
            public float sx, sy; // 粒子尺寸（UE）
            public float cr0, cg0, cb0, cr1, cg1, cb1; // 颜色曲线端点（EL 原始值）
            public float a0, a1; // alpha 曲线端点
            public float rot0, rot1; // 自旋角速度（rad/s）
            public float vx0, vy0, vx1, vy1; // 初速度范围（UE/s）
            public float ox, oy; // 位置偏移范围（UE）
            public float orbit; // 轨道幅度（UE）
            public bool local;  // 局部空间（贴挥砍轨迹）
            public bool stretch; // 速度对齐拉伸（PSA_Velocity）
        }

        public static readonly Em[] Ground0 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0.15f, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=-80, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword02", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=-2, rot1=-0.1f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword02", dur=0.15f, delay=0, rate=0, burst=1, life0=0.16f, life1=0.16f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-7, rot1=-0.2f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword01", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-7, rot1=-0.2f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Ground1 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=0, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=-9, rot1=-0.1f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.12f, life1=0.12f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-9, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword03", dur=0.15f, delay=0, rate=0, burst=1, life0=0.11f, life1=0.11f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Ground2 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=0, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=0, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.18f, life1=0.18f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword03", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Ground3 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=0, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=0, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword03", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Ground4 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=0, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=0, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword03", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=300, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Air0 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0.15f, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=-80, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword02", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=-2, rot1=-0.1f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword02", dur=0.15f, delay=0, rate=0, burst=1, life0=0.16f, life1=0.16f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-7, rot1=-0.2f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword01", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-7, rot1=-0.2f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Air1 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=0, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=-9, rot1=-0.1f, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.12f, life1=0.12f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-9, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword03", dur=0.15f, delay=0, rate=0, burst=1, life0=0.11f, life1=0.11f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

        public static readonly Em[] Air2 = new Em[]
        {
            new Em { tex="t_sword02", dur=0.4f, delay=0, rate=16, burst=2, life0=0.15f, life1=0.25f, sx=150, sy=150, cr0=0.16f, cg0=0.02f, cb0=0.02f, cr1=0.05f, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=25, vy0=0, vx1=150, vy1=0, ox=-50, oy=0, orbit=20, local=false, stretch=false },
            new Em { tex="t_liquid", dur=0.1f, delay=0, rate=60, burst=4, life0=0.4f, life1=0.6f, sx=50, sy=50, cr0=0, cg0=0.5f, cb0=2, cr1=0, cg1=0, cb1=0, a0=1, a1=0, rot0=0, rot1=0, vx0=-200, vy0=-10, vx1=200, vy1=10, ox=-20, oy=0, orbit=0, local=false, stretch=true },
            new Em { tex="t_hahen100_a", dur=0.25f, delay=0, rate=50, burst=0, life0=0.5f, life1=1, sx=2, sy=2, cr0=0.1f, cg0=10, cb0=11, cr1=101, cg1=0, cb1=0, a0=1, a1=1, rot0=0, rot1=0, vx0=-40, vy0=-20, vx1=40, vy1=20, ox=0, oy=0, orbit=0, local=false, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.4f, life1=0.4f, sx=5, sy=2.5f, cr0=0.8f, cg0=0, cb0=0, cr1=0.05f, cg1=0, cb1=0, a0=0, a1=1, rot0=0, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword04", dur=0.15f, delay=0, rate=0, burst=1, life0=0.18f, life1=0.18f, sx=5, sy=2.5f, cr0=1, cg0=0, cb0=15, cr1=10, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
            new Em { tex="t_sword03", dur=0.15f, delay=0, rate=0, burst=1, life0=0.155f, life1=0.155f, sx=5, sy=2.5f, cr0=250, cg0=20, cb0=10, cr1=1, cg1=0, cb1=0, a0=1, a1=1, rot0=-10, rot1=0, vx0=0, vy0=0, vx1=0, vy1=0, ox=0, oy=0, orbit=0, local=true, stretch=false },
        };

    }
}