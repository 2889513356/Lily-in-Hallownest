using System;using System.IO;using System.Linq;using System.Globalization;using System.Collections.Generic;using Spine;using LilyMod;
class KnightFrictionTests {
 class Loader:TextureLoader{public void Load(AtlasPage p,string s){} public void Unload(object o){}}
 static int checks;static void Check(bool b,string s){checks++;if(!b)throw new Exception(s);}
 static string F(float v)=>v.ToString("R",CultureInfo.InvariantCulture);
 static void Main(string[] args){
  foreach(var cues in new[]{KnightFrictionData.MoveCues,KnightFrictionData.StandCues})foreach(int fps in new[]{15,30,60,120})foreach(float rate in new[]{.5f,1f,2f,4f}){
   int[] next={0,0};int count=0;for(float time=0;time<1.5f;time+=rate/fps){for(int c=0;c<2;c++)while(next[c]<52&&KnightFrictionMath.Birth(cues[c],next[c])<=time){float b=KnightFrictionMath.Birth(cues[c],next[c]++);Check(b>cues[c]&&b<cues[c]+.2f,"birth window");count++;}}Check(count==104,"frame independent count");
  }
  for(int i=0;i<=100;i++){float t=i/100f;Check(KnightFrictionMath.Sample(KnightFrictionData.Color,4,2,t)==0,"no blue source channel");Check(KnightFrictionMath.Sample(KnightFrictionData.Color,4,0,t)>KnightFrictionMath.Sample(KnightFrictionData.Color,4,1,t),"warm source");float x=KnightFrictionMath.Travel(3,-2,1,t);float vx=KnightFrictionMath.Velocity(3,-2,1,t);Check(!float.IsNaN(x)&&!float.IsNaN(vx),"finite motion");Check(Math.Abs(KnightFrictionMath.Travel(-3,2,1,t)+x)<1e-5,"mirrored trajectory");}
  Check(Math.Abs(KnightFrictionMath.Sample(KnightFrictionData.Size,2,1,0)-12)<.01,"source streak elongation");
  string root=args[0],dir=Path.Combine(root,"el_umbral");
  var atlas=new Atlas(new StreamReader(Path.Combine(dir,"s5000_unknown.atlas")),dir,new Loader());
  var data=new SkeletonBinary(new AtlasAttachmentLoader(atlas)).ReadSkeletonData(File.OpenRead(Path.Combine(dir,"s5000_unknown.skel")));
  var s=new Skeleton(data);var skin=new Skin("all");foreach(var k in data.Skins)skin.AddSkin(k);s.SetSkin(skin);s.SetToSetupPose();
  var idle=data.Animations.First(a=>a.Name.EndsWith("/idle")||a.Name=="idle");idle.Apply(s,0,0,false,null,1,MixBlend.Setup,MixDirection.In);s.UpdateWorldTransform();
  float foot=float.MaxValue;float[] verts=new float[4096];
  foreach(var slot in s.Slots){var m=slot.Attachment as MeshAttachment;var r=slot.Attachment as RegionAttachment;int n=0;if(m!=null){n=m.WorldVerticesLength;m.ComputeWorldVertices(slot,verts);}else if(r!=null){n=8;r.ComputeWorldVertices(slot.Bone,verts,0);}for(int j=1;j<n;j+=2)foot=Math.Min(foot,verts[j]-s.Bones.Items[0].WorldY);}
  var rows=new List<string>{"clip,time,x,y,ax,ay,bx,by"};
  foreach(string clip in new[]{"attack_E","attack_stand_E"}){
   var a=data.Animations.First(x=>x.Name.EndsWith("/"+clip)||x.Name==clip);
   for(int i=0;i<=60;i++){float t=i/120f;s.SetToSetupPose();a.Apply(s,0,t,false,null,1,MixBlend.Setup,MixDirection.In);s.UpdateWorldTransform();var b=s.FindBone("Weapon_01");Check(b!=null,"weapon binding exists");var rt=s.Bones.Items[0];float x=-(b.WorldX-b.A*30-b.B*30-rt.WorldX)*.004416f,y=(b.WorldY-b.C*30-b.D*30-rt.WorldY-foot)*.004416f;
    rows.Add(clip+","+F(t)+","+F(x)+","+F(y)+","+F(-b.A)+","+F(b.C)+","+F(-b.B)+","+F(b.D));
    if(i%12==0)Console.WriteLine(clip+" t="+F(t)+" origin="+F(x)+","+F(y)+" axes="+F(-b.A)+","+F(b.C)+" / "+F(-b.B)+","+F(b.D));
   }
  }
  Directory.CreateDirectory(Path.Combine(root,"artifacts/tests"));File.WriteAllLines(Path.Combine(root,"artifacts/tests/knight-friction-weapon-poses.csv"),rows);Console.WriteLine("FRICTION PASS: "+checks+" checks; source schedule/curves and original Weapon_01 poses, not live visual acceptance.");
 }
}
