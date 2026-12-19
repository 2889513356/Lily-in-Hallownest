using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    // UI图像均来自本机EL的PaperSprite图集切片；布局由Unity重建。
    public sealed class SpiritArt : IDisposable
    {
        readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        GUIStyle text,button;
        Font font,numberFont;
        static readonly Color Ink=new Color(.94f,.92f,.87f,1f);
        public void Init()
        {
            string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin","ui");
            if(Directory.Exists(dir)) foreach(string path in Directory.GetFiles(dir,"*.png"))
            {
                var t=new Texture2D(2,2,TextureFormat.RGBA32,false);
                if(LilyActor.LoadPngStatic(t,File.ReadAllBytes(path)))
                { t.wrapMode=TextureWrapMode.Clamp; t.filterMode=FilterMode.Bilinear; textures[Path.GetFileNameWithoutExtension(path)]=t; }
                else UnityEngine.Object.Destroy(t);
            }
            // Readable Chinese and separate serif numerals; not EL's verified original fonts.
            font=Font.CreateDynamicFontFromOSFont(new[]{"Microsoft YaHei","SimSun","Arial"},24);
            numberFont=Font.CreateDynamicFontFromOSFont(new[]{"Georgia","Times New Roman","Arial"},24);
            ModLog.Info("UI fonts: text="+(font!=null?font.name:"skin fallback")+", numbers="+(numberFont!=null?numberFont.name:"skin fallback"));
            ModLog.Info("EL UI sprites loaded="+textures.Count);
        }
        void Styles()
        {
            if(text!=null) return;
            text=new GUIStyle(GUI.skin.label){font=font!=null?font:GUI.skin.font,fontSize=22,wordWrap=true,
                alignment=TextAnchor.UpperLeft,padding=new RectOffset(0,0,0,0),clipping=TextClipping.Overflow};
            text.normal.textColor=Ink;
            text.hover.textColor=Ink; text.active.textColor=Ink; text.focused.textColor=Ink;
            button=new GUIStyle(GUIStyle.none);
        }
        public void Image(string key,Rect rect,bool fit=false)
        { Texture2D t; if(textures.TryGetValue(key,out t)) GUI.DrawTexture(rect,t,fit?ScaleMode.ScaleToFit:ScaleMode.StretchToFill,true); }
        static Rect Centered(Rect r,float size,float dy=0f) => new Rect(r.center.x-size*.5f,r.center.y-size*.5f+dy,size,size);
        void TintImage(string key,Rect r,Color tint,bool fit=true)
        {
            Color old=GUI.color;
            try { GUI.color=new Color(old.r*tint.r,old.g*tint.g,old.b*tint.b,old.a*tint.a); Image(key,r,fit); }
            finally { GUI.color=old; }
        }
        void Atlas(string key,Rect r,int frame,int cols,int rows,int size,int gutter,Color tint)
        {
            Texture2D tex; if(!textures.TryGetValue(key,out tex))return;
            int cell=size+2*gutter, x=frame%cols,y=frame/cols;
            Rect uv=new Rect((x*cell+gutter)/(float)tex.width,1f-(y*cell+gutter+size)/(float)tex.height,size/(float)tex.width,size/(float)tex.height);
            Color old=GUI.color;
            try { GUI.color=new Color(old.r*tint.r,old.g*tint.g,old.b*tint.b,old.a*tint.a); GUI.DrawTextureWithTexCoords(r,tex,uv,true); }
            finally { GUI.color=old; }
        }
        static float C(string key,float time,float fallback=1f) => SpiritCooldownCurves.Get(key,time,fallback);
        // UE widget colors are linear; Unity IMGUI expects display-space tint.
        static float Display(float x) => Mathf.LinearToGammaSpace(Mathf.Clamp01(x));
        static Color CurveColor(string prefix,float t,float alpha=1f) => new Color(Display(C(prefix+".RedCurve",t)),Display(C(prefix+".GreenCurve",t)),Display(C(prefix+".BlueCurve",t)),Mathf.Clamp01(C(prefix+".AlphaCurve",t,alpha)));
        public void CooldownSlot(string id,Rect rect,SpiritCooldownFrame f,bool unavailable,float castAge)
        {
            if(Event.current.type!=EventType.Repaint)return;
            float t=f.ReadyAge, ratio=rect.width/88f;
            bool ready=f.Completing && !unavailable;
            // WBP_SummonItem ShadowBG: 200px faded circle, white tint at .8.
            // Static reference intensity until the external idle curve is decoded.
            float glow=(f.Exhausted || unavailable)?.09f:f.Cooling?.14f:.36f;
            TintImage("t_hud_cooldown_flash",Centered(rect,200f*ratio),new Color(1f,1f,1f,glow));
            TintImage("t_setskill_bg",rect,Color.white);
            // A separate baked soft halo preserves white bloom in IMGUI (no camera bloom).
            TintImage("t_hud_slot_glow",Centered(rect,128f*ratio),new Color(1f,1f,1f,f.Exhausted?.15f:.65f));
            // The completion effect is behind the icon; count and key labels are drawn later.
            if(ready)
            {
                float fxScale=C("Ready.Cooldown.Scale",t);
                float dy=C("Ready.Cooldown.Translation[1]",t,0f)*ratio;
                Atlas("t_hud_cooldown_fx_atlas",Centered(rect,140f*ratio*fxScale,dy),Mathf.Min(63,Mathf.FloorToInt(t*63f)),8,8,140,2,CurveColor("Ready.Cooldown",t));
            }
            if(ready && t<.3f)
            {
                Color shadow=CurveColor("Ready.ShadowBG",t);
                shadow.a*=.8f*C("Ready.ShadowBG.FloatCurve",t);
                TintImage("t_hud_cooldown_flash",Centered(rect,200f*ratio*C("Ready.ShadowBG.Scale",t)),shadow);
                TintImage("t_setskill_bg",Centered(rect,rect.width*C("Ready.Frame.Scale",t)),CurveColor("Ready.Frame",t));
            }
            float dark=1f;
            Color icon=Color.white;
            if(f.Cooling || f.Exhausted)
            {
                string prefix=f.Exhausted?"Empty.SpiritAvatar":"Start.SpiritAvatar";
                icon=CurveColor(prefix,Mathf.Min(.1f,castAge));
            }
            else if(unavailable) { dark=Display(.223228f); icon=new Color(dark,dark,dark,1f); }
            else if(ready)icon=CurveColor("Ready.SpiritAvatar",t);
            float extent=73f*ratio;
            if(ready)extent*=C("Ready.SpiritAvatar.Scale",t);
            else if(!f.Cooling && !f.Exhausted && !unavailable && castAge<.24f)extent+=3f*Mathf.Sin(Mathf.Clamp01(castAge/.24f)*Mathf.PI);
            TintImage("t_"+id+"_icon",Centered(rect,extent),icon);
            TintImage("t_setskill_gauge",rect,new Color(Display(.577581f),Display(.564712f),Display(.552012f),.3f));
            if(!f.Exhausted && (f.Cooling || !unavailable))
            {
                float ringScale=ready?C("Ready.CustomGauge.Scale",t):1f;
                Color ringColor=ready?CurveColor("Ready.CustomGauge",t):new Color(Display(.784314f),Display(.776471f),Display(.768628f),1f);
                Atlas("t_hud_cooldown_ring_atlas",Centered(rect,rect.width*ringScale),Mathf.Clamp(Mathf.RoundToInt(f.Progress*180f),0,180),16,12,88,2,ringColor);
            }
            if(ready && t<.5f) TintImage("t_hud_cooldown_flash",Centered(rect,140f*ratio*C("Ready.IconFlash.Scale",t)),CurveColor("Ready.IconFlash",t));
            if(ready && t<.3f)
            {
                TintImage("t_setskill_bg",Centered(rect,rect.width*C("Ready.Blink.Scale",t)),CurveColor("Ready.Blink",t));
            }
        }
        public void UltimateEmpty(Rect rect)
        {
            // EL's existing empty MP frame only: no invented gain/spend mechanics.
            TintImage("t_mpplayer_gauge_frame_glow",new Rect(rect.x-2.5f,rect.y-1.5f,103f,141f),new Color(1f,1f,1f,.42f));
            Image("t_mpplayer_gauge_frame",rect,true);
        }
        public void EmptyHudSlot(Rect rect)
        {
            TintImage("t_setskill_bg",rect,new Color(1f,1f,1f,.5f));
            TintImage("t_setskill_gauge",rect,new Color(1f,1f,1f,.25f));
        }
        public void KeyCap(string value,Rect rect)
        {
            if(string.IsNullOrEmpty(value))return;
            if(value.Length>2)rect.width=Mathf.Max(rect.width,12f+value.Length*9f);
            TintImage("t_hud_keycap",rect,new Color(1f,1f,1f,.92f),false);
            Styles(); Color old=GUI.color,content=GUI.contentColor;
            try
            {
                text.font=font!=null?font:GUI.skin.font;text.fontSize=value.Length>2?14:20;
                text.alignment=TextAnchor.MiddleCenter;text.wordWrap=false;
                text.normal.textColor=new Color(.055f,.055f,.055f,1f);GUI.contentColor=Color.white;
                GUI.Label(new Rect(rect.x,rect.y-1,rect.width,rect.height),value,text);
            }
            finally {GUI.color=old;GUI.contentColor=content;text.normal.textColor=Ink;}
        }
        public void HudCount(string value,Rect rect,int size)
        {
            Styles(); Color old=GUI.color,content=GUI.contentColor;
            try
            {
                text.font=numberFont!=null?numberFont:GUI.skin.font;text.fontSize=size;
                text.alignment=TextAnchor.MiddleCenter;text.wordWrap=false;
                GUI.color=new Color(1f,1f,1f,old.a);GUI.contentColor=Color.white;
                text.normal.textColor=new Color(.04f,.04f,.04f,1f);
                for(int x=-2;x<=2;x++) for(int y=-2;y<=2;y++)
                    if(x*x+y*y<=5 && (x!=0 || y!=0))GUI.Label(new Rect(rect.x+x,rect.y+y,rect.width,rect.height),value,text);
                text.normal.textColor=new Color(.96f,.96f,.96f,1f);GUI.Label(rect,value,text);
            }
            finally {GUI.color=old;GUI.contentColor=content;text.normal.textColor=Ink;}
        }
        public void Text(string value,Rect rect,int size=22)
        {
            DrawText(value,rect,size,false,TextAnchor.UpperLeft);
        }
        public void Number(string value,Rect rect,int size=20)
        {
            DrawText(value,rect,size,true,TextAnchor.MiddleRight);
        }
        public void Caption(string value,Rect rect,int size=16)
        {
            DrawText(value,rect,size,false,TextAnchor.MiddleCenter);
        }
        void DrawText(string value,Rect rect,int size,bool numeric,TextAnchor alignment)
        {
            if(string.IsNullOrEmpty(value)) return;
            Styles();
            // Keep labels in the same GUI coordinate/clip space as the images.
            // Switching only GUI.matrix to identity is unsafe under Unity IMGUI clipping.
            text.font=numeric && numberFont!=null?numberFont:(font!=null?font:GUI.skin.font);
            text.fontSize=size; text.alignment=alignment; text.wordWrap=!numeric && alignment==TextAnchor.UpperLeft;
            Color color=GUI.color,content=GUI.contentColor;
            try
            {
                GUI.color=new Color(1f,1f,1f,color.a);
                GUI.contentColor=Color.white;
                text.normal.textColor=new Color(.015f,.018f,.025f,.88f);
                GUI.Label(new Rect(rect.x+1,rect.y+1,rect.width,rect.height),value,text);
                text.normal.textColor=Ink;
                GUI.Label(rect,value,text);
            }
            finally { GUI.color=color; GUI.contentColor=content; text.normal.textColor=Ink; }
        }
        public bool Button(string value,Rect rect)
        {
            Styles(); bool hover=rect.Contains(Event.current.mousePosition);
            if(hover) Image("t_menu_topic_select",new Rect(rect.x,rect.y+8,rect.width,rect.height-16));
            Image("t_menu_topic_underline",new Rect(rect.x,rect.yMax-3,rect.width,2));
            bool clicked=GUI.Button(rect,GUIContent.none,button);
            Caption(value,rect,20);
            return clicked;
        }
        public void Background()
        {
            Color c=GUI.color; GUI.color=new Color(.035f,.045f,.055f,.96f*c.a);
            GUI.DrawTexture(new Rect(0,0,1280,720),Texture2D.whiteTexture); GUI.color=c;
            Image("t_menu_header_bg",new Rect(0,18,1280,88));
            Image("t_menu_title_underline",new Rect(58,101,1164,5));
            Image("t_menu_icon_equipment",new Rect(60,42,40,40),true);
            Text("技能",new Rect(114,39,220,50),32);
        }
        public void Slot(SpiritLoadout model,int set,int slot,Rect r,bool selected)
        {
            bool occupied=model.Get(set,slot)!=null;
            Image(occupied?"t_menu_icon_bg":"t_menu_icon_bg_empty",r);
            if(occupied) Image("t_"+model.Get(set,slot)+"_icon",new Rect(r.x+5,r.y+5,r.width-10,r.height-10),true);
            if(selected) Image("t_menu_icon_bg_select",r);
            if(selected) Image("t_menu_icon_cursor",new Rect(r.x-5,r.y-5,r.width+10,r.height+10));
        }
        public void Dispose()
        { foreach(var t in textures.Values) UnityEngine.Object.Destroy(t); textures.Clear(); if(font!=null) UnityEngine.Object.Destroy(font); if(numberFont!=null) UnityEngine.Object.Destroy(numberFont); }
    }
}
