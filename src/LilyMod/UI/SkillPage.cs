using System;using System.IO;using System.Linq;using System.Collections.Generic;using UnityEngine;using UnityEngine.UI;using Newtonsoft.Json;
namespace LilyMod
{
    internal sealed class SkillCatalogEntry
    {
        public string Id,Icon,Name,Explanation,Lore;public bool Main;public int Level;public int? SourceUses;public float? SourceCooldown;
    }
    internal sealed class SkillPage:IDisposable
    {
        internal GameObject Root;internal Camera Camera;internal CanvasGroup Group;
        internal readonly SkillCatalogEntry[] Catalog;
        readonly SkillPageFont font;readonly Dictionary<string,Texture2D> textures=new Dictionary<string,Texture2D>();
        readonly List<Texture2D> owned=new List<Texture2D>();
        sealed class Item{internal RawImage Icon,Base,Glow,Set1,Set2;internal SkillPageText Level;internal Rect Rect;}
        readonly Item[] equipped=new Item[6];readonly Item[] items;
        readonly RawImage cursor,detailIcon,detailBase,infinity;readonly SkillPageText nameText,typeText,usesText,cooldownText,explanation,lore,message,footerSelect,footerCancel,footerExtra;
        readonly UnityEngine.UI.Image submitIcon,cancelIcon;readonly SkillPageText submitSymbol,cancelSymbol;
        readonly UnityEngine.UI.Image previousTabIcon,nextTabIcon;readonly SkillPageText previousTabSymbol,nextTabSymbol;
        readonly RawImage selector,arrowLeft,arrowRight;readonly SkillPageText[] tabTexts;
        string detailsId;int lastFocus=-1;float focusAt,nextHints;string visibleMessage="";float messageUntil;
        readonly Dictionary<Renderer,bool> hudRenderers=new Dictionary<Renderer,bool>();readonly Dictionary<Canvas,bool> hudCanvases=new Dictionary<Canvas,bool>();
        internal static byte[] Resource(string name){using(var s=typeof(LilyPlugin).Assembly.GetManifestResourceStream("LilyMod.SkillAssets."+name)){if(s==null)throw new FileNotFoundException(name);using(var m=new MemoryStream()){s.CopyTo(m);return m.ToArray();}}}
        internal static Texture2D LoadEmbedded(string name){var t=new Texture2D(2,2,TextureFormat.RGBA32,false);if(!LilyActor.LoadPngStatic(t,Resource(name)))throw new InvalidDataException(name);t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;return t;}
        Texture2D Texture(string name)
        {
            if(textures.TryGetValue(name,out var found))return found;
            var t=new Texture2D(2,2,TextureFormat.RGBA32,false);string path=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin/ui",name+".png");
            if(!LilyActor.LoadPngStatic(t,File.ReadAllBytes(path)))throw new InvalidDataException(path);t.wrapMode=TextureWrapMode.Clamp;t.filterMode=FilterMode.Bilinear;owned.Add(t);textures[name]=t;return t;
        }
        internal SkillPage(Transform parent)
        {
            Catalog=JsonConvert.DeserializeObject<SkillCatalogEntry[]>(System.Text.Encoding.UTF8.GetString(Resource("catalog.json")));font=new SkillPageFont();items=new Item[Catalog.Length];
            var cam=new GameObject("ELSkillPageCamera");cam.transform.SetParent(parent,false);cam.transform.position=new Vector3(0,0,-12000);Camera=cam.AddComponent<Camera>();Camera.orthographic=true;Camera.orthographicSize=540;Camera.clearFlags=CameraClearFlags.Depth;Camera.cullingMask=1<<5;Camera.depth=1100;Camera.nearClipPlane=.1f;Camera.farClipPlane=50;
            Root=new GameObject("ELSkillPage",typeof(RectTransform),typeof(Canvas),typeof(CanvasScaler),typeof(CanvasGroup));Root.layer=5;Root.transform.SetParent(parent,false);
            var canvas=Root.GetComponent<Canvas>();canvas.renderMode=RenderMode.ScreenSpaceCamera;canvas.worldCamera=Camera;canvas.planeDistance=10;canvas.sortingOrder=31000;
            var scaler=Root.GetComponent<CanvasScaler>();scaler.uiScaleMode=CanvasScaler.ScaleMode.ScaleWithScreenSize;scaler.referenceResolution=new Vector2(1920,1080);scaler.matchWidthOrHeight=.5f;
            Group=Root.GetComponent<CanvasGroup>();Group.blocksRaycasts=false;Group.interactable=false;
            Image("WorldDim",Texture2D.whiteTexture,new Rect(0,0,1920,1080),new Color(0,0,0,.65f));
            var bg=LoadEmbedded("background.png");owned.Add(bg);Image("SourceBackground",bg,new Rect(0,0,1920,1080),Color.white);
            Image("SourceHeader",Texture("t_menu_header_bg"),new Rect(70,0,1780,130),Color.white);
            selector=Image("SelectedTab",Texture("t_menu_header_select"),new Rect(480,12,260,105),new Color(1,1,1,.3f));
            string[] tabs={"记录","技能","遗物","收集品","提示","地图"};tabTexts=new SkillPageText[6];
            for(int i=0;i<6;i++)tabTexts[i]=Text("Tab"+i,tabs[i],new Rect(290+i*230,36,180,65),i==1?36:27,i==1?Color.white:new Color(.72f,.72f,.72f),1);
            previousTabIcon=NativeIcon("PreviousTabKey",new Rect(210,40,36,36));previousTabSymbol=Text("PreviousTab","",new Rect(210,38,36,45),30,Color.black,1);
            nextTabIcon=NativeIcon("NextTabKey",new Rect(1680,40,36,36));nextTabSymbol=Text("NextTab","",new Rect(1680,38,36,45),30,Color.black,1);
            Image("EquipmentTitleBrush",Texture("t_menu_title_underline"),new Rect(100,170,810,62),Color.white);
            Text("EquipmentTitle","装备中的技能",new Rect(122,176,750,60),40,Color.black);
            for(int set=0;set<2;set++)
            {
                float x=120+420*set;Text("SetLabel"+set,"Set",new Rect(x,280,85,50),36,Color.white);
                Image("SetBadge"+set,Texture("t_menu_icon_skillset"+(set+1)),new Rect(x+10,330,34,34),Color.white);
                for(int slot=0;slot<3;slot++)equipped[set*3+slot]=MakeItem("Equipment"+set+slot,new Rect(x+100+slot*100,282,92,92));
            }
            Image("EquipmentSeparator",Texture("t_menu_topic_underline"),new Rect(110,396,820,8),Color.white);
            for(int i=0;i<Catalog.Length;i++){items[i]=MakeItem("Spirit_"+Catalog[i].Id,new Rect(112+i%7*120,438+i/7*120,100,100));items[i].Icon.texture=Texture(Catalog[i].Icon);}
            cursor=Image("SourceFocusCursor",Texture("t_menu_icon_cursor"),new Rect(112,438,100,100),Color.white);
            arrowLeft=Image("PrevGrid",Texture("t_menu_arrow"),new Rect(51,535,18,30),new Color(1,1,1,.2f));arrowLeft.rectTransform.localScale=new Vector3(-1,1,1);
            arrowRight=Image("NextGrid",Texture("t_menu_arrow"),new Rect(1850,535,18,30),new Color(1,1,1,.2f));
            Image("SourceDetailShade",Texture("t_menu_info_bg"),new Rect(1080,198,720,725),Color.white);
            nameText=Text("SpiritName","",new Rect(1125,240,610,58),36,Color.white);
            Image("DetailDivider",Texture("t_menu_info_line"),new Rect(1125,290,610,8),Color.white);
            typeText=Text("SpiritType","",new Rect(1490,304,245,50),29,new Color(.8f,.8f,.8f),2);
            Text("UsesLabel","使用次数",new Rect(1135,366,170,50),32,Color.white,1);
            Image("UsesRing",Texture("t_setskill_gauge"),new Rect(1167,412,86,86),new Color(.65f,.65f,.65f,.5f));
            usesText=Text("UsesValue","",new Rect(1167,420,86,65),40,Color.white,1);
            infinity=Image("InfiniteUses",Texture("t_setskill_count_infinity"),new Rect(1181,436,58,32),Color.white);
            Text("CooldownLabel","冷却时间",new Rect(1582,366,180,48),29,Color.white,1);
            cooldownText=Text("CooldownValue","",new Rect(1582,407,180,60),34,Color.white,1);
            detailBase=Image("DetailBase",Texture("t_menu_info_icon_bg"),new Rect(1320,325,224,224),Color.white);
            detailIcon=Image("DetailIcon",Texture(Catalog[0].Icon),new Rect(1320,325,224,224),Color.white);
            explanation=Text("SourceExplanation","",new Rect(1125,548,620,240),29.333f,new Color(1,.5686f,.5373f));explanation.Wrap=true;explanation.LineStep=38;
            lore=Text("SourceLore","",new Rect(1125,675,620,300),29.333f,Color.white);lore.Wrap=true;lore.LineStep=38;
            message=Text("Feedback","",new Rect(1120,970,650,45),24,new Color(.82f,.82f,.82f));
            submitIcon=NativeIcon("Submit");cancelIcon=NativeIcon("Cancel");submitSymbol=Text("SubmitSymbol","",new Rect(),25,Color.white,1);cancelSymbol=Text("CancelSymbol","",new Rect(),25,Color.white,1);
            footerSelect=Text("FooterSelect","选择",new Rect(1665,1008,90,45),29,new Color(.8f,.8f,.8f));footerCancel=Text("FooterCancel","关闭",new Rect(1830,1008,90,45),29,new Color(.8f,.8f,.8f));footerExtra=Text("FooterExtra","",new Rect(110,1010,1350,44),24,new Color(.75f,.75f,.75f));
            Show(false);
        }
        static void Place(RectTransform t,Rect r)=>RestMenuArt.Place(t,r);
        RawImage Image(string name,Texture texture,Rect r,Color c){var go=new GameObject(name,typeof(RectTransform),typeof(RawImage));go.layer=5;go.transform.SetParent(Root.transform,false);var im=go.GetComponent<RawImage>();im.raycastTarget=false;im.texture=texture;im.color=c;Place(im.rectTransform,r);return im;}
        SkillPageText Text(string name,string value,Rect r,float size,Color c,int alignment=0){var go=new GameObject(name,typeof(RectTransform),typeof(SkillPageText));go.layer=5;go.transform.SetParent(Root.transform,false);var t=go.GetComponent<SkillPageText>();t.Font=font;t.color=c;t.raycastTarget=false;t.Alignment=alignment;t.LineStep=size*1.3f;Place(t.rectTransform,r);t.Set(value,size);return t;}
        UnityEngine.UI.Image NativeIcon(string name,Rect? rect=null){var go=new GameObject("Native"+name,typeof(RectTransform),typeof(UnityEngine.UI.Image));go.layer=5;go.transform.SetParent(Root.transform,false);var im=go.GetComponent<UnityEngine.UI.Image>();im.raycastTarget=false;im.preserveAspect=true;if(rect.HasValue)Place(im.rectTransform,rect.Value);return im;}
        Item MakeItem(string name,Rect r)
        {
            var item=new Item{Rect=r};item.Base=Image(name+"Base",Texture("t_menu_icon_bg"),r,Color.white);item.Glow=Image(name+"Glow",Texture("t_menu_icon_bg_select"),r,Color.clear);
            item.Icon=Image(name+"Icon",Texture(Catalog[0].Icon),new Rect(r.x+5,r.y+2,r.width-10,r.height-10),Color.white);
            item.Level=Text(name+"Level","",new Rect(r.x-2,r.y+r.height-28,r.width+4,34),25,Color.white,1);
            var outline=item.Level.gameObject.AddComponent<Outline>();outline.effectColor=new Color(.15f,.15f,.15f,1);outline.effectDistance=new Vector2(1.3f,-1.3f);
            item.Set1=Image(name+"Set1",Texture("t_menu_icon_skillset1"),new Rect(r.x,r.y,20,20),Color.clear);item.Set2=Image(name+"Set2",Texture("t_menu_icon_skillset2"),new Rect(r.x+17,r.y,20,20),Color.clear);return item;
        }
        internal void Show(bool value){Root.SetActive(value);Camera.enabled=value;if(value){detailsId=null;nextHints=0;lastFocus=-1;}else RestoreHud();}
        void HideHud()
        {
            var hud=GameCameras.instance!=null?GameCameras.instance.hudCanvas:null;if(hud==null)return;
            foreach(var renderer in hud.GetComponentsInChildren<Renderer>(true)){if(!hudRenderers.ContainsKey(renderer))hudRenderers[renderer]=renderer.enabled;renderer.enabled=false;}
            foreach(var canvas in hud.GetComponentsInChildren<Canvas>(true)){if(!hudCanvases.ContainsKey(canvas))hudCanvases[canvas]=canvas.enabled;canvas.enabled=false;}
        }
        void RestoreHud(){foreach(var p in hudRenderers)if(p.Key!=null)p.Key.enabled=p.Value;hudRenderers.Clear();foreach(var p in hudCanvases)if(p.Key!=null)p.Key.enabled=p.Value;hudCanvases.Clear();}
        internal void Feedback(string value){visibleMessage=value;messageUntil=Time.unscaledTime+2.5f;}
        internal int IndexOf(string id){return Array.FindIndex(Catalog,x=>x.Id==id);}
        internal int Hit(Vector2 position)
        {
            Vector2 local;if(!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)Root.transform,position,Camera,out local))return -1;
            var root=(RectTransform)Root.transform;var point=new Vector2(local.x+root.rect.width/2,root.rect.height/2-local.y);
            for(int i=0;i<equipped.Length;i++)if(equipped[i].Rect.Contains(point))return i;
            for(int i=0;i<items.Length;i++)if(items[i].Rect.Contains(point))return i+6;
            return -1;
        }
        internal int HitTab(Vector2 position)
        {
            Vector2 local;if(!RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)Root.transform,position,Camera,out local))return -1;
            var root=(RectTransform)Root.transform;var point=new Vector2(local.x+root.rect.width/2,root.rect.height/2-local.y);
            for(int i=0;i<6;i++)if(new Rect(275+i*230,12,210,105).Contains(point))return i;
            return -1;
        }
        internal void TickTabs(int selected,bool focused)
        {
            for(int i=0;i<6;i++){tabTexts[i].Set(tabTexts[i].Value,i==selected?36:27);tabTexts[i].color=i==selected?Color.white:new Color(.72f,.72f,.72f);}
            Place(selector.rectTransform,new Rect(250+selected*230,12,260,105));
            var a=InputHandler.Instance!=null?InputHandler.Instance.inputActions:null;
            SetTabHint(previousTabIcon,previousTabSymbol,a?.paneLeft);SetTabHint(nextTabIcon,nextTabSymbol,a?.paneRight);
            if(focused){footerSelect.Set("打开");footerCancel.Set("返回");footerExtra.Set("选择页面");}
        }
        void SetTabHint(UnityEngine.UI.Image icon,SkillPageText symbol,InControl.PlayerAction action)
        {
            var skins=UIManager.instance!=null?UIManager.instance.uiButtonSkins:null;var skin=skins!=null&&action!=null?skins.GetButtonSkinFor(action):null;
            icon.sprite=skin?.sprite;icon.enabled=icon.sprite!=null;symbol.Set(skin?.symbol??"");
        }
        void PaintItem(Item item,SkillCatalogEntry data,bool selected,bool set1,bool set2)
        {
            bool occupied=data!=null;item.Icon.enabled=occupied;item.Base.texture=Texture(occupied?"t_menu_icon_bg":"t_menu_icon_bg_empty");
            if(occupied)item.Icon.texture=Texture(data.Icon);
            item.Glow.color=new Color(1,1,1,selected?Mathf.SmoothStep(0,1,Mathf.Clamp01((Time.unscaledTime-focusAt)/.25f)):0);
            item.Level.Set(occupied&&data.Level>0?(data.Level==6?"MAX":"Lv."+data.Level):"");item.Level.color=data!=null&&data.Level==6?new Color(.86f,.88f,.35f):Color.white;
            item.Set1.color=set1?Color.white:Color.clear;item.Set2.color=set2?Color.white:Color.clear;
        }
        internal void Tick(SpiritMenu menu,int focus,bool placing,int selection,float opacity)
        {
            HideHud();
            Group.alpha=opacity;if(focus!=lastFocus){lastFocus=focus;focusAt=Time.unscaledTime;}
            for(int i=0;i<6;i++){int index=IndexOf(menu.Loadout.Get(i/3,i%3));PaintItem(equipped[i],index>=0?Catalog[index]:null,focus==i,false,false);}
            for(int i=0;i<Catalog.Length;i++)PaintItem(items[i],Catalog[i],focus==i+6,Enumerable.Range(0,3).Any(s=>menu.Loadout.Get(0,s)==Catalog[i].Id),Enumerable.Range(0,3).Any(s=>menu.Loadout.Get(1,s)==Catalog[i].Id));
            var rect=focus<6?equipped[Mathf.Clamp(focus,0,5)].Rect:items[Mathf.Clamp(focus-6,0,items.Length-1)].Rect;Place(cursor.rectTransform,rect);
            float phase=Mathf.PingPong(Time.unscaledTime-focusAt,.4f)/.4f;cursor.color=new Color(1,1,1,Mathf.Lerp(1,.5f,Mathf.SmoothStep(0,1,phase)));
            int selected=placing?selection:focus>=6?focus-6:IndexOf(menu.Loadout.Get(focus/3,focus%3));
            var entry=selected>=0&&selected<Catalog.Length?Catalog[selected]:null;
            if(detailsId!=entry?.Id){detailsId=entry?.Id;nameText.Set(entry?.Name??"未装备");typeText.Set(entry==null?"":entry.Main?"主技能":"副技能");detailIcon.enabled=entry!=null;detailBase.enabled=entry!=null;
                if(entry!=null)detailIcon.texture=Texture(entry.Icon);explanation.Set(entry?.Explanation??"");float loreY=548+explanation.TextHeight+12;Place(lore.rectTransform,new Rect(1125,loreY,620,Mathf.Max(0,970-loreY)));lore.Set(entry?.Lore??"");}
            var actual=entry!=null?menu.Loadout.Find(entry.Id):null;int? count=actual!=null?actual.MaxUses:entry?.SourceUses;float? cooldown=actual!=null?actual.Cooldown:entry?.SourceCooldown;
            infinity.enabled=count.HasValue&&count.Value<0;usesText.Set(infinity.enabled?"":count.HasValue?count.Value.ToString():"—");cooldownText.Set(cooldown.HasValue?cooldown.Value.ToString("0.##",System.Globalization.CultureInfo.InvariantCulture):"—");
            footerSelect.Set(placing?"装备":"选择");footerCancel.Set(placing?"取消":"关闭");footerExtra.Set(placing?"请选择装备位置":focus<6?"Delete  卸下      "+SpiritBindings.Label(2)+"  切换技能组":"");
            message.Set(Time.unscaledTime<messageUntil?visibleMessage:actual==null&&entry!=null?"仅供查看，无法装备":"");
            if(Time.unscaledTime>=nextHints){nextHints=Time.unscaledTime+.2f;SetNativeHint(submitIcon,submitSymbol,true,1616);SetNativeHint(cancelIcon,cancelSymbol,false,1780);}
        }
        void SetNativeHint(UnityEngine.UI.Image icon,SkillPageText symbol,bool submit,float x)
        {
            var skins=UIManager.instance!=null?UIManager.instance.uiButtonSkins:null;var action=RestMenuInput.PromptAction(submit);var skin=skins!=null&&action!=null?skins.GetButtonSkinFor(action):null;
            icon.sprite=skin?.sprite;icon.enabled=icon.sprite!=null;Place(icon.rectTransform,new Rect(x,1010,36,36));symbol.Set(skin?.symbol??"");Place(symbol.rectTransform,new Rect(x,1009,36,42));
        }
        public void Dispose(){RestoreHud();if(Root!=null)UnityEngine.Object.Destroy(Root);if(Camera!=null)UnityEngine.Object.Destroy(Camera.gameObject);foreach(var texture in owned)UnityEngine.Object.Destroy(texture);font.Dispose();}
    }
}
