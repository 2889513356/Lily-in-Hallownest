using UnityEngine;
using Spine;
namespace LilyMod
{
    internal static class AttackEmberAnchor
    {
        internal static bool TryGet(MeshRenderer body, bool knight, out Vector3 center, out float height)
        {
            center=Vector3.zero; height=0f;
            if(body==null || !body.enabled || !body.gameObject.activeInHierarchy) return false;
            if(knight) { var k=body.GetComponent<KnightActor>(); return k!=null && k.TryAttackEmberAnchor(body,out center,out height); }
            var l=body.GetComponent<LilyActor>(); return l!=null && l.TryAttackEmberAnchor(body,out center,out height);
        }

        // Bone instances belong to a single live skeleton. Cache only on its owning actor.
        internal sealed class Bones
        {
            Skeleton owner;
            Bone root,hip,bust,head,left,right;
            static bool Live(Bone b) => b!=null && b.Active;
            static bool Finite(float a) => !float.IsNaN(a) && !float.IsInfinity(a);
            internal bool Read(Skeleton pose, bool knight, Transform renderer, float scale,float facing,float foot,Vector3 offset,
                               out Vector3 center,out float height)
            {
                center=Vector3.zero;height=0f;
                if(pose==null || renderer==null || !Finite(scale) || scale<=0f) return false;
                if(!ReferenceEquals(pose,owner)) {
                    owner=pose;root=pose.RootBone;hip=pose.FindBone("Hip");bust=pose.FindBone("Bust");
                    head=pose.FindBone(knight?"Head_Unknown":"Head");left=pose.FindBone("Foot_L");right=pose.FindBone("Foot_R");
                }
                if(!Live(root)||!Live(hip)||!Live(bust)||!Live(head)||!Live(left)||!Live(right)) return false;
                // The same root subtraction, visual facing, sole correction and local-only ledge
                // offset as RebuildMesh(). The actor/parent transform is applied exactly once.
                Vector3 Point(Bone bone, float along) {
                    return renderer.TransformPoint(new Vector3((bone.WorldX+along*bone.A-root.WorldX)*scale*facing,
                        (bone.WorldY+along*bone.C-root.WorldY-foot)*scale,0f)+offset);
                }
                var pelvis=Point(hip,0f); var upperChest=Point(bust,bust.Data.Length);
                var candidate=(pelvis+upperChest)*.5f;
                var h0=Point(head,0f);var h1=Point(head,head.Data.Length);
                var l0=Point(left,0f);var l1=Point(left,left.Data.Length);
                var r0=Point(right,0f);var r1=Point(right,right.Data.Length);
                float top=Mathf.Max(Mathf.Max(h0.y,h1.y),upperChest.y);
                float bottom=Mathf.Min(Mathf.Min(l0.y,l1.y),Mathf.Min(r0.y,r1.y));
                float span=top-bottom;
                if(!Finite(candidate.x)||!Finite(candidate.y)||!Finite(candidate.z)||!Finite(span)||span<=.001f)return false;
                center=candidate;height=span;return true;
            }
        }
    }
    public partial class LilyActor
    {
        readonly AttackEmberAnchor.Bones _attackEmberBones=new AttackEmberAnchor.Bones();
        internal bool TryAttackEmberAnchor(MeshRenderer body,out Vector3 center,out float height)
        {
            center=Vector3.zero;height=0f;
            return body==_renderer && _attackEmberBones.Read(_skeleton,false,body.transform,UnitsPerSkeleton*_scale,
                _faceSign,_footDelta,LedgeVisualOffset(),out center,out height);
        }
    }
}