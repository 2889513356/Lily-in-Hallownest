using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // Presentation only: native AddHealth remains the owner of clamping and HP.
    internal sealed class LilyHealFeedback : IDisposable
    {
        internal sealed class Recovery
        {
            internal int Amount,Scene;
            internal float Age,From,To;
            internal Transform Target;
            internal LilyActor Lily;
            internal bool Damage;
            internal Vector3 Offset;
            internal Vector2 Jitter;
        }
        readonly List<Recovery> recoveries=new List<Recovery>();
        SkillPageFont font;
        Texture2D sparkle;
        readonly System.Random healingRandom=new System.Random();
        internal int Count=>recoveries.Count;
        internal const int HealthPerMask=50;
        internal const float Lifetime=1f;
        static readonly float[] Times={0,.25f,.75f,1},Values={0,1,1,0},Tangents={0,1.33333332f,-1.33333332f,0};
        static readonly int[] Modes={2,2,2,2};
        static readonly Color HealColor=new Color(118/255f,1,163/255f,1);
        // WBP_FloatingText_PlayerDamage uses #FF657F and the same base Show clip.
        static readonly Color DamageColor=new Color(1,101/255f,127/255f,1);
        // EL live reference (1280x720): standing projection 90.356689px,
        // Slate DPI 2/3, FOT-Pearl font 24pt = 32px before DPI scaling.
        internal const float SourceStandingPixels=90.356689f;
        internal const float SourceDpi=2f/3f;
        internal const float SourceOriginHeight=65f;
        internal const float SourceSkeletonScale=.2f*1.196f;
        internal static float Opacity(float age)=>Mathf.Clamp01(SpiritCooldownHud.Curve(age,Times,Values,Modes,Tangents,Tangents));

        void Warm()
        {
            if(font==null)font=new SkillPageFont();
            if(sparkle!=null)return;
            string path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin/fx/heal_t_kirakira02_g.png");
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!LilyActor.LoadPngStatic(texture,File.ReadAllBytes(path))){UnityEngine.Object.Destroy(texture);throw new InvalidDataException(path);}
            texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;sparkle=texture;
        }
        internal void Show(int before,int after,int maximum,LilyActor lily)
        {
            if(after<=before||maximum<=0||lily==null)return;
            Add(after-before,Mathf.Clamp01(before/(float)maximum),Mathf.Clamp01(after/(float)maximum),lily,false);
        }
        internal void ShowDamage(int masks,LilyActor lily)
        {
            if(masks<=0||lily==null)return;
            Add(masks,0,0,lily,true);
        }
        void Add(int masks,float from,float to,LilyActor lily,bool damage)
        {
            Warm();var renderer=lily.GetComponent<Renderer>();
            Vector3 center=renderer!=null?renderer.bounds.center:lily.transform.position+Vector3.up;
            Vector3 offset=center-lily.transform.position;
            Vector2 jitter=Vector2.zero;
            if(damage){
                double z=healingRandom.NextDouble()*2-1,angle=healingRandom.NextDouble()*Math.PI*2;
                float radius=(float)Math.Sqrt(1-z*z)*25;
                jitter=new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*radius;
            }
            if(!damage){
                // Native FloatingTextOrigin is the capsule origin: 65cm above
                // the renderer origin. It follows the actor, not the animated
                // head/body bounds, and has no healing-specific upward drift.
                offset=lily.SpiritSkeletonOrigin-lily.transform.position+Vector3.up*(SourceOriginHeight/SourceSkeletonScale*lily.SpiritSkeletonUnit);
                // Source projects RandomUnitVector * 10 into its XY UI offset.
                double z=healingRandom.NextDouble()*2-1,angle=healingRandom.NextDouble()*Math.PI*2;
                float radius=(float)Math.Sqrt(1-z*z)*10;
                jitter=new Vector2((float)Math.Cos(angle),(float)Math.Sin(angle))*radius;
            }
            var recovery=new Recovery{Amount=(int)Math.Min(int.MaxValue,(long)masks*HealthPerMask),
                Scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle,Target=lily.transform,Lily=lily,Offset=offset,Damage=damage,
                From=from,To=to,Jitter=jitter};
            if(recoveries.Count>=8)recoveries.RemoveAt(0);
            recoveries.Add(recovery);
        }
        internal void Tick(float delta)
        {
            int scene=UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            for(int i=recoveries.Count-1;i>=0;i--){var r=recoveries[i];r.Age+=Mathf.Max(0,delta);if(r.Age>=Lifetime||r.Target==null||r.Scene!=scene)recoveries.RemoveAt(i);}
        }
        // Screen-space decoration stays over the restored span, without changing
        // the source frame animation. Sparkle density/drift adapt to the HK HUD.
        internal void DrawGauge(Rect bar)
        {
            if(sparkle==null)return;Color old=GUI.color;
            try{foreach(var r in recoveries){
                if(r.Damage||r.Age>=.75f)continue;
                float fade=Mathf.Sin(Mathf.Clamp01(r.Age/.75f)*Mathf.PI);
                for(int i=0;i<12;i++){
                    float phase=(i*.618033989f)%1;
                    float x=Mathf.Lerp(r.From,r.To,phase);
                    float distance=r.Age*(9+i%4*3);
                    float y=bar.center.y-distance+(i%3-1)*2;
                    float size=5+(i%3)*2;
                    GUI.color=new Color(.82f,1,.64f,fade*.7f);
                    GUI.DrawTexture(new Rect(bar.x+bar.width*x-size/2,y-size/2,size,size),sparkle,ScaleMode.StretchToFill,true);
                }
            }}finally{GUI.color=old;}
        }
        internal void DrawNumbers()
        {
            if(font==null||recoveries.Count==0)return;
            var camera=Camera.main;if(camera==null)return;
            var matrix=GUI.matrix;Color old=GUI.color;
            try{GUI.matrix=Matrix4x4.identity;
                foreach(var r in recoveries){
                    if(r.Target==null||r.Lily==null)continue;
                    var p=camera.WorldToScreenPoint(r.Target.position+r.Offset);if(p.z<=0)continue;
                    float height=ProjectedHeight(camera,r.Lily),scale=height*SourceDpi/SourceStandingPixels;
                    Vector2 center=NumberCenter(camera,r);
                    string text=r.Amount.ToString();float size=r.Damage?NumberSize(camera,r.Lily):HealingNumberSize(camera,r.Lily),alpha=Opacity(r.Age),stroke=Mathf.Max(.5f,scale);
                    GUI.color=new Color(80/255f,80/255f,80/255f,alpha);
                    for(int x=-1;x<=1;x++)for(int y=-1;y<=1;y++)if(x!=0||y!=0)DrawText(text,center+new Vector2(x*stroke,y*stroke),size);
                    Color tint=r.Damage?DamageColor:HealColor;
                    GUI.color=new Color(tint.r,tint.g,tint.b,alpha);DrawText(text,center,size);
                }
            }finally{GUI.matrix=matrix;GUI.color=old;}
        }
        internal static Vector2 NumberCenter(Camera camera,Recovery r)
        {
            var p=camera.WorldToScreenPoint(r.Damage?r.Lily.DamageTextAnchor:r.Target.position+r.Offset);
            float height=ProjectedHeight(camera,r.Lily),scale=height*SourceDpi/SourceStandingPixels;
            return new Vector2(p.x+r.Jitter.x*scale,Screen.height-p.y+r.Jitter.y*scale);
        }
        internal static float HealingNumberSize(Camera camera,LilyActor lily)=>ProjectedHeight(camera,lily)*(32*SourceDpi/SourceStandingPixels);
        internal static float ProjectedHeight(Camera camera,LilyActor lily)
        {
            // Same standing skeleton height used by LilyActor.UnitsPerSkeleton.
            // Avoid animated bounds so crouching/recoil cannot pump the font size.
            var root=lily.transform.position;
            return Mathf.Abs(camera.WorldToScreenPoint(root+Vector3.up*(519.4f*lily.SpiritSkeletonUnit)).y-camera.WorldToScreenPoint(root).y);
        }
        // PlayerDamage inherits the same FOT-Pearl 24pt text block as Heal.
        internal float NumberSize(Camera camera,LilyActor lily)=>HealingNumberSize(camera,lily);
        void DrawText(string text,Vector2 center,float size)
        {
            float scale=size/64f,width=font.Width(text,size),top=float.PositiveInfinity,bottom=float.NegativeInfinity;
            foreach(char ch in text){SkillPageFont.Glyph g;if(font.Glyphs.TryGetValue(ch,out g)){top=Mathf.Min(top,g.top);bottom=Mathf.Max(bottom,g.top+g.h);}}
            if(float.IsInfinity(top))return;
            float pen=center.x-width/2,baseline=center.y-(top+bottom)*scale/2;
            foreach(char ch in text){SkillPageFont.Glyph g;if(!font.Glyphs.TryGetValue(ch,out g))continue;
                var uv=new Rect(g.x/font.Atlas.width,1-(g.y+g.h)/font.Atlas.height,g.w/font.Atlas.width,g.h/font.Atlas.height);
                GUI.DrawTextureWithTexCoords(new Rect(pen+g.left*scale,baseline+g.top*scale,g.w*scale,g.h*scale),font.Atlas,uv,true);pen+=g.advance*scale;
            }
        }
        internal void Clear(){recoveries.Clear();}
        public void Dispose(){Clear();font?.Dispose();font=null;if(sparkle!=null)UnityEngine.Object.Destroy(sparkle);sparkle=null;}
    }
    public partial class LilyActor
    {
        // Keep damage text over the abdomen even when recoil bends the torso.
        internal Vector3 DamageTextAnchor {
            get {
                if(_skeleton==null)return SpiritSkeletonOrigin+Vector3.up*(250f*SpiritSkeletonUnit);
                var hip=_skeleton.FindBone("Hip");var bust=_skeleton.FindBone("Bust");var root=_skeleton.RootBone;
                if(hip==null||bust==null)return SpiritSkeletonOrigin+Vector3.up*(250f*SpiritSkeletonUnit);
                float x=Mathf.Lerp(hip.WorldX,bust.WorldX,.35f),y=Mathf.Lerp(hip.WorldY,bust.WorldY,.35f);
                float rx=deathPose?deathRoot.x:root.WorldX,ry=(deathPose?deathRoot.y:root.WorldY)+_footDelta;
                return transform.TransformPoint(new Vector3((x-rx)*SpiritSkeletonUnit*_faceSign,(y-ry)*SpiritSkeletonUnit,0)+LedgeVisualOffset());
            }
        }
    }
}
