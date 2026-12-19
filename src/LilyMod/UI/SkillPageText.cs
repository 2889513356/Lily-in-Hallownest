using System;using System.Collections.Generic;using System.Globalization;using System.IO;using UnityEngine;using UnityEngine.UI;
namespace LilyMod
{
    internal sealed class SkillPageFont:IDisposable
    {
        internal struct Glyph{internal float x,y,w,h,left,top,advance;}
        internal Texture2D Atlas;internal readonly Dictionary<int,Glyph> Glyphs=new Dictionary<int,Glyph>();
        internal SkillPageFont()
        {
            Atlas=SkillPage.LoadEmbedded("font.png");
            using(var reader=new StringReader(System.Text.Encoding.UTF8.GetString(SkillPage.Resource("font.tsv"))))
            {string line;while((line=reader.ReadLine())!=null){var p=line.Split('\t');Glyphs[int.Parse(p[0])]=new Glyph{x=F(p[1]),y=F(p[2]),w=F(p[3]),h=F(p[4]),left=F(p[5]),top=F(p[6]),advance=F(p[7])};}}
        }
        static float F(string s)=>float.Parse(s,CultureInfo.InvariantCulture);
        internal float Width(string value,float size){float n=0;foreach(char c in value){Glyph g;n+=Glyphs.TryGetValue(c,out g)?g.advance*size/64f:size;}return n;}
        public void Dispose(){if(Atlas!=null)UnityEngine.Object.Destroy(Atlas);}
    }
    internal sealed class SkillPageText:MaskableGraphic
    {
        internal SkillPageFont Font;internal string Value="";internal float Size=30,LineStep=38;internal int Alignment;internal bool Wrap;
        public override Texture mainTexture=>Font?.Atlas!=null?Font.Atlas:Texture2D.whiteTexture;
        internal void Set(string value,float size=-1)
        {value=value??"";if(size<0)size=Size;if(Value==value&&Mathf.Approximately(size,Size))return;Value=value;Size=size;SetVerticesDirty();}
        internal List<string> Lines()
        {
            var lines=new List<string>();string line="";float width=0;
            foreach(char c in Value.Replace("\r",""))
            {if(c=='\n'){lines.Add(line);line="";width=0;continue;}float w=Font.Width(c.ToString(),Size);if(Wrap&&width+w>rectTransform.rect.width&&line.Length>0){lines.Add(line);line="";width=0;}line+=c;width+=w;}
            lines.Add(line);return lines;
        }
        internal float TextHeight=>Lines().Count*LineStep;
        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();if(Font==null)return;float scale=Size/64f,baseline=-Size;
            foreach(var line in Lines())
            {
                float width=Font.Width(line,Size),pen=Alignment==1?(rectTransform.rect.width-width)/2:Alignment==2?rectTransform.rect.width-width:0;
                foreach(char ch in line)
                {
                    SkillPageFont.Glyph g;if(!Font.Glyphs.TryGetValue(ch,out g)){pen+=Size;continue;}
                    float x=pen+g.left*scale,y=baseline-g.top*scale,u=g.x/Font.Atlas.width,v=1-g.y/Font.Atlas.height,du=g.w/Font.Atlas.width,dv=g.h/Font.Atlas.height;int n=vh.currentVertCount;
                    vh.AddVert(new Vector3(x,y),color,new Vector2(u,v));vh.AddVert(new Vector3(x+g.w*scale,y),color,new Vector2(u+du,v));vh.AddVert(new Vector3(x+g.w*scale,y-g.h*scale),color,new Vector2(u+du,v-dv));vh.AddVert(new Vector3(x,y-g.h*scale),color,new Vector2(u,v-dv));vh.AddTriangle(n,n+1,n+2);vh.AddTriangle(n,n+2,n+3);pen+=g.advance*scale;
                }
                baseline-=LineStep;
            }
        }
    }
}
