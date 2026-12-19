using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;

namespace LilyMod
{
    // A visual-only rest actor owns no combat controller, hitbox, input or save data.
    internal sealed class RestSpiritActor : IDisposable
    {
        internal readonly string Id,Clip;
        internal readonly int Slot;
        internal GameObject Object; internal MeshRenderer Renderer;
        Spine.Skeleton skeleton; Spine.AnimationState state; Mesh mesh; Material material;Texture2D texture;readonly Renderer lilyRenderer;
        readonly List<Vector3> vertices=new List<Vector3>();readonly List<Vector2> uvs=new List<Vector2>();
        readonly List<Color> colors=new List<Color>();readonly List<int> triangles=new List<int>();
        float[] world=new float[8192];float floor;float size;float facing;
        readonly Spine.SkeletonClipping clipper=new Spine.SkeletonClipping();
        RestSpiritContactShadow contactShadow;
        internal const float ExitDuration=.25f;
        Material exitMaterial;bool exiting;float exitAge;Vector3 lastGround;float lastOpacity,lastFace=1;bool lastVisible;
        internal bool ExitComplete=>exiting&&exitAge>=ExitDuration;
        // BP_CompanionFX_Base FadeOut: 1 -> 0 in .25s, cubic endpoint tangents 0 / -11.045464.
        internal static float ExitWeight(float seconds){float u=Mathf.Clamp01(seconds/ExitDuration),u2=u*u,u3=u2*u;return Mathf.Clamp01(2*u3-3*u2+1+(u3-u2)*(ExitDuration*-11.045464f));}
        internal void BeginExit(){
            if(exiting)return;exiting=true;exitAge=0;
            if(Renderer==null||!Renderer.enabled){exitAge=ExitDuration;return;}
            var aura=Renderer.GetComponent<SpiritWarmAura>();if(aura!=null)aura.enabled=false;
            exitMaterial=new Material(GerrodMaterial.LoadShader("Assets/ELSpiritReturn.shader")){name="Rest spirit source exit "+Id,mainTexture=texture,renderQueue=material.renderQueue};
            exitMaterial.SetTexture("_Flow",GerrodMaterial.LoadReturnTexture("ELSpiritFlow"));exitMaterial.SetTexture("_Cloud",GerrodMaterial.LoadReturnTexture("ELSpiritCloud"));
            exitMaterial.SetFloat("_MirrorX",facing>0?1:0);Renderer.sharedMaterial=exitMaterial;ApplyExit();
        }
        void ApplyExit(){if(exitMaterial==null)return;float weight=ExitWeight(exitAge);var b=mesh.bounds;exitMaterial.SetVector("_ObjectBounds",new Vector4(b.min.x,b.min.y,1/Mathf.Max(b.size.x,.00001f),1/Mathf.Max(b.size.y,.00001f)));exitMaterial.SetFloat("_DissolveValue",1-weight);exitMaterial.SetFloat("_SourceTime",Time.time);exitMaterial.SetVector("_Color",new Vector4(.25f*weight,.25f*weight,.25f*weight,1));}
        internal void TickExit(float delta)=>Tick(lastGround,lastFace,lastOpacity,lastVisible,delta);
        internal static float SourceScale(string id){switch(id){case "s2172":case "s2122":return .9f;case "s2022":case "s5000":case "s2182":return 1.02f;case "s5020":case "s5010":return 1.04f;case "s2002":case "s5040":return 1.05f;case "s2092":return 1.2f;default:return 1f;}}
        internal static bool UsesSourceGround(string id)=>id!="s5040"&&id!="s2102";
        static readonly int[] Quad={0,1,2,0,2,3};
        internal RestSpiritActor(string id,Renderer reference,int slot)
        {
            Id=id;Slot=slot;lilyRenderer=reference;string folder;
            switch(id){case "s2072":folder="spirits/s2072";break;case "s2082":folder="spirits/s2082";break;case "s2032":folder="spirits/s2032";break;case "s2172":folder="spirits/s2172";break;case "s2122":folder="spirits/s2122";break;case "s2012":folder="spirits/s2012";break;case "s2002":folder="spirits/s2002";break;case "s2022":folder="spirits/s2022";break;case "s5010":folder="siegrid";break;case "s5000":folder="umbral";break;case "s5040":folder="eleine";break;case "s5020":folder="silva";break;case "s5050":folder="giant";break;case "s2182":folder="shadow";break;case "s2092":folder="groa";break;case "s2102":folder="crow";break;default:throw new ArgumentException(id);}
            string dir=Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location),"skin",folder);
            var atlasPath=Directory.GetFiles(dir,"*.atlas").First();var skelPath=Directory.GetFiles(dir,"*.skel").First();
            var atlas=new Spine.Atlas(new StreamReader(atlasPath),dir,new LilyActor.NullTextureLoader());
            Spine.SkeletonData data;using(var stream=File.OpenRead(skelPath))data=new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
            skeleton=new Spine.Skeleton(data);var skin=new Spine.Skin("rest-all");if(id==MimicData.Id){foreach(var name in new[]{"_common","s2072_Base_D2","s2072_Mimic"})skin.AddSkin(data.FindSkin(name));}else foreach(var item in data.Skins)skin.AddSkin(item);skeleton.SetSkin(skin);skeleton.SetToSetupPose();
            if(id=="s2092")foreach(var item in skin.GetAttachments())if(item.Attachment is Spine.RegionAttachment region){for(int i=0;i<8;i+=2)if(i!=Spine.RegionAttachment.URX){region.Offset[i]/=1.2f;region.Offset[i+1]/=1.2f;}}
            Clip=data.Animations.First(a=>a.Name.EndsWith("/rest",StringComparison.OrdinalIgnoreCase)).Name;
            state=new Spine.AnimationState(new Spine.AnimationStateData(data));state.SetAnimation(0,Clip,true);state.Apply(skeleton);skeleton.UpdateWorldTransform();
            texture=new Texture2D(2,2,TextureFormat.RGBA32,false);
            var texturePath=Path.Combine(dir,File.ReadAllLines(atlasPath).First(line=>!string.IsNullOrWhiteSpace(line)).Trim());if(!File.Exists(texturePath))texturePath=Directory.GetFiles(dir,"*.png").OrderByDescending(p=>new FileInfo(p).Length).First();
            if(!LilyActor.LoadPngStatic(texture,File.ReadAllBytes(texturePath)))throw new InvalidDataException(texturePath);texture.wrapMode=TextureWrapMode.Clamp;texture.filterMode=FilterMode.Bilinear;
            material=new Material(GerrodMaterial.LoadShader("Assets/ELSpiritAppearance.shader")){name="Original rest body "+id,mainTexture=texture};
            material.SetFloat("_SpiritFilterAlpha",0);material.SetTexture("_FilterNoise",GerrodMaterial.LoadAppearanceNoise());
            Object=new GameObject("LilyRestSpirit_"+id);Object.layer=reference!=null?reference.gameObject.layer:0;
            mesh=new Mesh{name="RestSpirit_"+id};mesh.MarkDynamic();Object.AddComponent<MeshFilter>().sharedMesh=mesh;
            Renderer=Object.AddComponent<MeshRenderer>();Renderer.sharedMaterial=material;Renderer.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            // Match the combat spirits: lowering the sorting order puts the body
            // behind the scene's additive lights and washes out the source artwork.
            SpiritSorting.Apply(Renderer,lilyRenderer);
            size=(LilyActor.Instance!=null?LilyActor.Instance.SpiritSkeletonUnit:.0050232f)*SourceScale(id)/1.196f;
            // Grounded rest animations use their authored origin. Transparent
            // atlas padding and weapons below the root must not lift the body.
            // The witch/bird exports use displaced local art: measure visible
            // coverage once for that host conversion, never the padded quad.
            facing=1;Draw(1);floor=UsesSourceGround(id)?0:MeasureVisibleFloor();Renderer.enabled=false;
            SpiritWarmAura.SetIdle(Renderer);contactShadow=new RestSpiritContactShadow(Object.transform);
            ModLog.Info("Rest spirit ready id="+id+" clip="+Clip);
        }
        internal void Tick(Vector3 ground,float face,float opacity,bool visible,float delta)
        {if(Object==null)return;lastGround=ground;lastFace=face;lastOpacity=opacity;lastVisible=visible;if(exiting){exitAge=Mathf.Min(ExitDuration,exitAge+Mathf.Max(0,delta));visible&=!ExitComplete;}Renderer.enabled=visible;facing=face;if(visible){state.Update(delta);state.Apply(skeleton);skeleton.UpdateWorldTransform();Draw(opacity);Object.transform.position=ground+new Vector3(0,-floor,SpiritSorting.BehindZ);SpiritSorting.Apply(Renderer,lilyRenderer);if(exiting)ApplyExit();}contactShadow?.Tick(ground,Mathf.Clamp(mesh.bounds.size.x*.55f,.8f,3.2f),opacity*(exiting?ExitWeight(exitAge):1),visible,Renderer);}
        float MeasureVisibleFloor(){
            var pixels=texture.GetPixels32();int w=texture.width,h=texture.height;float min=float.PositiveInfinity;
            for(int t=0;t<triangles.Count;t+=3){int ia=triangles[t],ib=triangles[t+1],ic=triangles[t+2];var a=vertices[ia];var b=vertices[ib];var c=vertices[ic];
                int steps=Mathf.Clamp(Mathf.CeilToInt(Mathf.Max((a-b).magnitude,(a-c).magnitude,(b-c).magnitude)/.04f),2,32);
                for(int i=0;i<=steps;i++)for(int j=0;j<=steps-i;j++){float u=i/(float)steps,v=j/(float)steps,k=1-u-v;var uv=uvs[ia]*k+uvs[ib]*u+uvs[ic]*v;int x=Mathf.Clamp(Mathf.RoundToInt(uv.x*(w-1)),0,w-1),y=Mathf.Clamp(Mathf.RoundToInt(uv.y*(h-1)),0,h-1);if(pixels[y*w+x].a>=48)min=Mathf.Min(min,a.y*k+b.y*u+c.y*v);}
            }return float.IsInfinity(min)?0:min;
        }
        void Draw(float opacity)
        {
            vertices.Clear();uvs.Clear();colors.Clear();triangles.Clear();
            foreach(var slot in skeleton.DrawOrder)
            {
                if(slot.Attachment==null||!slot.Bone.Active||slot.A<=0){clipper.ClipEnd(slot);continue;}if(slot.Attachment is Spine.ClippingAttachment clip){clipper.ClipStart(slot,clip);continue;}float[] uv;int[] indices;int count;Color attachmentColor;
                var region=slot.Attachment as Spine.RegionAttachment;var attachment=slot.Attachment as Spine.MeshAttachment;
                if(region!=null){region.ComputeWorldVertices(slot.Bone,world,0);uv=region.UVs;indices=Quad;count=4;attachmentColor=new Color(region.R,region.G,region.B,region.A);}
                else if(attachment!=null){count=attachment.WorldVerticesLength/2;if(world.Length<count*2)world=new float[count*2];attachment.ComputeWorldVertices(slot,world);uv=attachment.UVs;indices=attachment.Triangles;attachmentColor=new Color(attachment.R,attachment.G,attachment.B,attachment.A);}else{clipper.ClipEnd(slot);continue;}
                Color color=new Color(skeleton.R*slot.R*attachmentColor.r,skeleton.G*slot.G*attachmentColor.g,skeleton.B*slot.B*attachmentColor.b,skeleton.A*slot.A*attachmentColor.a*opacity);
                float[] xy=world;int indexCount=indices.Length;if(clipper.IsClipping){clipper.ClipTriangles(world,count*2,indices,indexCount,uv);xy=clipper.ClippedVertices.Items;count=clipper.ClippedVertices.Count/2;uv=clipper.ClippedUVs.Items;indices=clipper.ClippedTriangles.Items;indexCount=clipper.ClippedTriangles.Count;}
                int start=vertices.Count;for(int k=0;k<count;k++){vertices.Add(new Vector3(xy[k*2]*size*-facing,xy[k*2+1]*size,0));uvs.Add(new Vector2(uv[k*2],1-uv[k*2+1]));colors.Add(color);}for(int i=0;i<indexCount;i++)triangles.Add(start+indices[i]);clipper.ClipEnd(slot);
            }
            clipper.ClipEnd();mesh.Clear();mesh.SetVertices(vertices);mesh.SetUVs(0,uvs);mesh.SetColors(colors);mesh.SetTriangles(triangles,0);mesh.RecalculateBounds();
        }
        public void Dispose(){contactShadow?.Dispose();contactShadow=null;if(Object!=null)UnityEngine.Object.Destroy(Object);if(mesh!=null)UnityEngine.Object.Destroy(mesh);if(exitMaterial!=null)UnityEngine.Object.Destroy(exitMaterial);if(material!=null)UnityEngine.Object.Destroy(material);if(texture!=null)UnityEngine.Object.Destroy(texture);}
    }
}

