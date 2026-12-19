using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace LilyMod
{
    // Glyphs come from EL's actual composite font faces, rather than an OS substitute.
    internal sealed class RestMenuText : MaskableGraphic
    {
        internal struct Glyph { public float x,y,w,h,left,top,advance; }
        internal static Texture2D Atlas;
        internal static readonly Dictionary<int,Glyph> Glyphs=new Dictionary<int,Glyph>();
        string value=""; float size=36f;
        public override Texture mainTexture=>Atlas!=null?Atlas:Texture2D.whiteTexture;
        internal void Set(string text,float fontSize) { if(value==text&&Mathf.Approximately(size,fontSize))return;value=text??"";size=fontSize;SetVerticesDirty(); }
        protected override void OnPopulateMesh(VertexHelper helper)
        {
            helper.Clear(); if(Atlas==null)return;
            float pen=0f,baseline=-size,scale=size/64f;
            foreach(char ch in value)
            {
                if(ch=='\n'){pen=0;baseline-=size*1.45f;continue;}
                Glyph g;if(!Glyphs.TryGetValue(ch,out g)){pen+=size;continue;}
                float x=pen+g.left*scale,y=baseline-g.top*scale;int start=helper.currentVertCount;
                float u=g.x/Atlas.width,v=1f-g.y/Atlas.height,du=g.w/Atlas.width,dv=g.h/Atlas.height;
                helper.AddVert(new Vector3(x,y,0),color,new Vector2(u,v));
                helper.AddVert(new Vector3(x+g.w*scale,y,0),color,new Vector2(u+du,v));
                helper.AddVert(new Vector3(x+g.w*scale,y-g.h*scale,0),color,new Vector2(u+du,v-dv));
                helper.AddVert(new Vector3(x,y-g.h*scale,0),color,new Vector2(u,v-dv));
                helper.AddTriangle(start,start+1,start+2);helper.AddTriangle(start,start+2,start+3);
                pen+=g.advance*scale;
            }
        }
    }

    internal sealed class RestMenuArt : IDisposable
    {
        internal GameObject Root; internal CanvasGroup Group; internal Camera Camera;
        internal RectTransform Cursor,Highlight; internal RawImage CursorImage;
        readonly List<Texture2D> owned=new List<Texture2D>();
        readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        internal RestMenuText Title,Message;
        sealed class ButtonHint {internal UnityEngine.UI.Image Icon;internal RestMenuText Symbol,Label;internal float Width;internal string Value;}
        ButtonHint hideHint,submitHint,cancelHint;float nextHintRefresh;
        internal static byte[] Resource(string name)
        { using(var stream=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.RestAssets."+name))
          {if(stream==null)throw new FileNotFoundException("Rest asset missing: "+name);using(var memory=new MemoryStream()){stream.CopyTo(memory);return memory.ToArray();}} }
        Texture2D Load(string name,bool embedded=false)
        {
            Texture2D found;if(textures.TryGetValue(name,out found))return found;
            byte[] data=embedded?Resource(name):File.ReadAllBytes(Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin/ui",name));
            var texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            if(!LilyActor.LoadPngStatic(texture,data))throw new InvalidDataException(name);
            texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;textures[name]=texture;owned.Add(texture);return texture;
        }
        internal void Create(Transform owner)
        {
            RestMenuText.Atlas=Load("font.png",true);RestMenuText.Glyphs.Clear();
            using(var reader=new StringReader(System.Text.Encoding.UTF8.GetString(Resource("font.tsv"))))
            {string line;while((line=reader.ReadLine())!=null){var p=line.Split('\t');RestMenuText.Glyphs[int.Parse(p[0])]=new RestMenuText.Glyph{x=F(p[1]),y=F(p[2]),w=F(p[3]),h=F(p[4]),left=F(p[5]),top=F(p[6]),advance=F(p[7])};}}
            var cameraObject=new GameObject("LilyRestMenuCamera");cameraObject.transform.SetParent(owner,false);Camera=cameraObject.AddComponent<Camera>();
            Camera.orthographic=true;Camera.orthographicSize=540;Camera.clearFlags=CameraClearFlags.Depth;Camera.cullingMask=1<<5;Camera.depth=1000;Camera.nearClipPlane=.1f;Camera.farClipPlane=50;
            cameraObject.transform.position=new Vector3(0,0,-10000);Camera.enabled=false;
            Root=new GameObject("LilyRestMenuCanvas",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(CanvasGroup));
            Root.layer=5;Root.transform.SetParent(owner,false);var canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=Camera;canvas.planeDistance=10;canvas.sortingOrder=30000;
            var scaler=Root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.screenMatchMode=CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;scaler.matchWidthOrHeight=.5f;
            Group=Root.GetComponent<CanvasGroup>();Group.blocksRaycasts=false;Group.interactable=false;Group.alpha=0;
            Image("WorldDim",Texture2D.whiteTexture,new Rect(0,0,1920,1080),new Color(0,0,0,.16f));
            Image("OriginalLeftGradient",Load("t_menu_restpointtitle_bg.png"),new Rect(0,0,800,1080),Color.white);
            Image("OriginalTitleBrush",Load("t_menu_title_underline.png"),new Rect(0,99,810,62),Color.white);
            Title=Text("RestPointName","休息点",new Rect(20,103,750,55),40,Color.black);
            Text("RestPointSubtitle","休息点",new Rect(20,170,400,50),29,new Color(.67f,.67f,.67f,1));
            Highlight=Image("OriginalHighlight",Load("t_menu_title_select.png"),new Rect(150,268,450,64),Color.white).rectTransform;
            CursorImage=Image("OriginalFocusCursor",Load("cursor.png",true),new Rect(126,247,140,106),Color.white);Cursor=CursorImage.rectTransform;
            string[] entries={"快速移动","技能","遗物","强化","回忆","挑战","记录","出发"};
            for(int i=0;i<entries.Length;i++)Text("Entry_"+i,entries[i],new Rect(180,282+i*88,430,58),36,Color.white);
            // Unread markers require actual unread content, rather than a decorative red dot.
            hideHint=Footer("Hide","隐藏UI");submitHint=Footer("Submit","确定");cancelHint=Footer("Cancel","返回");RefreshHints();
            Message=Text("Feedback","",new Rect(180,1002,1160,58),25,new Color(.82f,.82f,.82f,1));
            Root.SetActive(false);
        }
        static float F(string value)=>float.Parse(value,CultureInfo.InvariantCulture);
        internal static void Place(RectTransform transform,Rect rect)
        {transform.anchorMin=transform.anchorMax=new Vector2(0,1);transform.pivot=new Vector2(0,1);transform.anchoredPosition=new Vector2(rect.x,-rect.y);transform.sizeDelta=new Vector2(rect.width,rect.height);}
        RawImage Image(string name,Texture texture,Rect rect,Color color)
        {var go=new GameObject(name,typeof(RectTransform),typeof(RawImage));go.layer=5;go.transform.SetParent(Root.transform,false);var image=go.GetComponent<RawImage>();image.texture=texture;image.color=color;image.raycastTarget=false;Place(image.rectTransform,rect);return image;}
        internal RestMenuText Text(string name,string value,Rect rect,float size,Color color)
        {var go=new GameObject(name,typeof(RectTransform),typeof(RestMenuText));go.layer=5;go.transform.SetParent(Root.transform,false);var text=go.GetComponent<RestMenuText>();text.raycastTarget=false;text.color=color;Place(text.rectTransform,rect);text.Set(value,size);return text;}
        ButtonHint Footer(string name,string label)
        {
            var go=new GameObject("NativeKey_"+name,typeof(RectTransform),typeof(UnityEngine.UI.Image));go.layer=5;go.transform.SetParent(Root.transform,false);
            var icon=go.GetComponent<UnityEngine.UI.Image>();icon.raycastTarget=false;icon.preserveAspect=true;
            return new ButtonHint{Icon=icon,Symbol=Text("KeyText_"+name,"",new Rect(),27,Color.white),Label=Text("Footer_"+name,label,new Rect(),29,new Color(.76f,.76f,.76f,1))};
        }
        static float TextWidth(string text,float size)
        {float width=0;foreach(char c in text){RestMenuText.Glyph glyph;width+=RestMenuText.Glyphs.TryGetValue(c,out glyph)?glyph.advance*size/64f:size;}return width;}
        void UpdateHint(ButtonHint hint,ButtonSkin skin,string fallback)
        {
            hint.Icon.sprite=skin!=null?skin.sprite:null;hint.Icon.enabled=hint.Icon.sprite!=null;
            string symbol=skin!=null?skin.symbol:fallback;symbol=symbol??"";
            hint.Value=symbol;hint.Symbol.Set(symbol,25);
            hint.Width=hint.Icon.sprite!=null?Mathf.Clamp(34*hint.Icon.sprite.rect.width/Mathf.Max(1,hint.Icon.sprite.rect.height),34,130):Mathf.Max(34,TextWidth(symbol,25)+12);
        }
        void PlaceHint(ButtonHint hint,float x,float labelWidth)
        {
            Place(hint.Icon.rectTransform,new Rect(x,1004,hint.Width,34));
            // Native keyboard sprites use a dark face with a white key symbol.
            var symbol=hint.Symbol;float width=TextWidth(hint.Value,25);
            Place(symbol.rectTransform,new Rect(x+(hint.Width-width)*.5f,1004,hint.Width,40));
            Place(hint.Label.rectTransform,new Rect(x+hint.Width+8,1003,labelWidth,43));
        }
        void RefreshHints()
        {
            if(Time.unscaledTime<nextHintRefresh)return;nextHintRefresh=Time.unscaledTime+.2f;
            var skins=UIManager.instance!=null?UIManager.instance.uiButtonSkins:null;
            var submit=RestMenuInput.PromptAction(true);var cancel=RestMenuInput.PromptAction(false);
            string hide=RestMenuInput.HideKey.ToString();
            UpdateHint(hideHint,skins!=null?new ButtonSkin(hide.Length>1?skins.rectangleKey:skins.squareKey,hide,(GlobalEnums.ButtonSkinType)1):null,hide);
            UpdateHint(submitHint,skins!=null&&submit!=null?skins.GetButtonSkinFor(submit):null,"?");
            UpdateHint(cancelHint,skins!=null&&cancel!=null?skins.GetButtonSkinFor(cancel):null,"?");
            float width=hideHint.Width+96+submitHint.Width+66+cancelHint.Width+66+3*8+2*28;
            float x=1910-width;PlaceHint(hideHint,x,96);x+=hideHint.Width+8+96+28;PlaceHint(submitHint,x,66);x+=submitHint.Width+8+66+28;PlaceHint(cancelHint,x,66);
        }
        internal void Show(bool show){Root.SetActive(show);Camera.enabled=show;}
        internal void Tick(float opacity,int selected,float focusAge,float pressAge)
        {
            RefreshHints();
            Group.alpha=opacity;float u=Mathf.Repeat(focusAge,.8f);float alpha=u<=.4f?Mathf.Lerp(1,.5f,u/.4f):Mathf.Lerp(.5f,1,(u-.4f)/.4f);
            alpha=u<=.4f?Mathf.Lerp(1,.5f,Mathf.SmoothStep(0,1,u/.4f)):Mathf.Lerp(.5f,1,Mathf.SmoothStep(0,1,(u-.4f)/.4f));
            CursorImage.color=new Color(1,1,1,alpha);
            float pulse=pressAge<0?1:pressAge<=.05f?Mathf.Lerp(1,1.2f,pressAge/.05f):pressAge<=.8f?Mathf.Lerp(1.2f,1,(pressAge-.05f)/.75f):1;
            if(pressAge>=0&&pressAge<=.8f)pulse=pressAge<=.05f?Mathf.Lerp(1,1.2f,Mathf.SmoothStep(0,1,pressAge/.05f)):Mathf.Lerp(1.2f,1,Mathf.SmoothStep(0,1,(pressAge-.05f)/.75f));
            Place(Highlight,new Rect(150,268+selected*88,450,64));
            Place(Cursor,new Rect(126-(pulse-1)*70,247+selected*88-(pulse-1)*53,140*pulse,106*pulse));
        }
        internal int Hover(Vector2 screenPosition)
        {Vector2 local;if(!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)Root.transform,screenPosition,Camera,out local))return -1;var root=(RectTransform)Root.transform;Vector2 point=new Vector2(local.x+root.rect.width*.5f,root.rect.height*.5f-local.y);if(point.x<145||point.x>600)return -1;int row=Mathf.FloorToInt((point.y-268)/88);return row>=0&&row<8?row:-1;}
        public void Dispose()
        {if(Root!=null)UnityEngine.Object.Destroy(Root);if(Camera!=null)UnityEngine.Object.Destroy(Camera.gameObject);foreach(var texture in owned)UnityEngine.Object.Destroy(texture);owned.Clear();RestMenuText.Atlas=null;RestMenuText.Glyphs.Clear();}
    }
}

