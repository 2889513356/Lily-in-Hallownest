using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;

namespace LilyMod {
    // One EL soft-return event. An actor that stays on screen uses its live mesh; an actor
    // whose gameplay renderer is reused immediately leaves only a copy of its last pose.
    internal static class SpiritRetirementFx {
        internal const float Duration = .5f;
        static readonly Dictionary<int,SpiritReturnPose> poses = new Dictionary<int,SpiritReturnPose>();
        static bool warned;

        internal static void BeginLive(KnightSpiritBodyFx bodyFx, MeshRenderer body, Vector3 worldOrigin, string sourceId) {
            SpiritWarmAura.FreezeAppearance(body);
            bodyFx?.Retire();
            if (body != null && LilyPlugin.AttackFx) KnightSpiritTransitionFx.Emit(worldOrigin,body,false);
        }
        internal static void SoftReturn(MeshRenderer body, Vector3 worldOrigin, string sourceId) {
            if(body==null || !body.enabled || !body.gameObject.activeInHierarchy) return;
            int id=body.GetInstanceID(); if(poses.TryGetValue(id,out var existing) && existing!=null) return;
            var f=body.GetComponent<MeshFilter>(); if(f==null || f.sharedMesh==null || f.sharedMesh.vertexCount==0) return;
            GameObject root=null;
            try {
                root=new GameObject("EL_SpiritReturnPose_"+sourceId); root.layer=body.gameObject.layer;
                var target=body.gameObject.scene; var active=UnityEngine.SceneManagement.SceneManager.GetActiveScene();
                if(target.name=="DontDestroyOnLoad") target=active;
                if(target.IsValid() && target.isLoaded && target!=root.scene) UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root,target);
                root.transform.SetPositionAndRotation(body.transform.position,body.transform.rotation);
                var pose=root.AddComponent<SpiritReturnPose>(); poses[id]=pose;
                pose.Begin(id,body,f.sharedMesh,worldOrigin,sourceId);
            } catch(Exception e) {
                if(root!=null){root.SetActive(false); UnityEngine.Object.Destroy(root);}
                if(!warned){warned=true;ModLog.Warn("Spirit return: "+e.Message);}
            }
        }
        internal static void Reappear(MeshRenderer body) { Clear(body); if(body!=null && !body.enabled)SpiritWarmAura.StartAppearance(body); }
        internal static void Clear(MeshRenderer body) {
            if(body==null) return; int id=body.GetInstanceID();
            if(poses.TryGetValue(id,out var p)){poses.Remove(id); if(p!=null) p.Finish();}
        }
        internal static void Forget(int key, SpiritReturnPose p) { if(poses.TryGetValue(key,out var v) && ReferenceEquals(v,p)) poses.Remove(key); }
        internal static void Release() { var remaining=new List<SpiritReturnPose>(poses.Values);poses.Clear();foreach(var p in remaining)if(p!=null)p.Finish();warned=false; }
    }

    internal sealed class SpiritReturnPose : MonoBehaviour {
        int key; float age; MeshRenderer source; bool done;
        readonly List<Mesh> owned=new List<Mesh>();
        readonly List<KnightSpiritBodyFx> fades=new List<KnightSpiritBodyFx>();
        readonly List<MeshRenderer> draws=new List<MeshRenderer>();
        readonly List<Color32[]> baseColors=new List<Color32[]>();
        readonly List<Color32[]> fadeColors=new List<Color32[]>();
        internal void Begin(int id,MeshRenderer body,Mesh mesh,Vector3 worldOrigin,string sourceId) {
            key=id;source=body;
            // Preserve mirroring, rotation and every ancestor's scale without keeping the original parent.
            var frozen=transform.worldToLocalMatrix*body.localToWorldMatrix;
            var points=mesh.vertices;for(int i=0;i<points.Length;i++)points[i]=frozen.MultiplyPoint3x4(points[i]);
            var mats=body.sharedMaterials;
            for(int s=0;s<mesh.subMeshCount && s<mats.Length;s++) {
                if(mats[s]==null || mats[s].mainTexture==null || mesh.GetIndexCount(s)==0)continue;
                var part=draws.Count==0?gameObject:new GameObject("EL_SpiritReturnPart");
                if(part!=gameObject){part.layer=gameObject.layer;part.transform.SetParent(transform,false);}
                var m=new Mesh {name="Spirit return pose",indexFormat=mesh.indexFormat};owned.Add(m);
                var col=mesh.colors32;if(col.Length!=points.Length){col=new Color32[points.Length];for(int j=0;j<col.Length;j++)col[j]=new Color32(255,255,255,255);}
                m.vertices=points;m.uv=mesh.uv;m.colors32=col;m.SetIndices(mesh.GetIndices(s),mesh.GetTopology(s),0);m.RecalculateBounds();
                part.AddComponent<MeshFilter>().sharedMesh=m;var draw=part.AddComponent<MeshRenderer>();draw.sharedMaterial=mats[s];
                draw.shadowCastingMode=ShadowCastingMode.Off;draw.receiveShadows=false;draw.sortingLayerID=body.sortingLayerID;draw.sortingOrder=body.sortingOrder;
                SpiritWarmAura.SetIdle(draw); // Only this frozen body submesh, never its effects or children.
                var fade=new KnightSpiritBodyFx(draw);draws.Add(draw);fades.Add(fade);baseColors.Add(col);fadeColors.Add(new Color32[col.Length]);
                if(draws.Count==1) SpiritRetirementFx.BeginLive(fade,draw,worldOrigin,sourceId); else fade.Retire();
            }
            if(draws.Count==0)Finish();
        }
        void Update() {
            if(done)return;
            if(source==null){Finish();return;}
            age+=Time.deltaTime;if(age>=SpiritRetirementFx.Duration){Finish();return;}
            for(int s=0;s<fades.Count;s++){
                fades[s].Tick(Time.deltaTime); if(fades[s].HandlesDissolve)continue;
                float a=1f-age/SpiritRetirementFx.Duration;var dst=fadeColors[s];var src=baseColors[s];
                for(int i=0;i<dst.Length;i++){dst[i]=src[i];dst[i].a=(byte)(src[i].a*a);}owned[s].colors32=dst;
            }
        }
        internal void Finish(){if(done)return;done=true;SpiritRetirementFx.Forget(key,this);gameObject.SetActive(false);Destroy(gameObject);}
        void OnDestroy(){SpiritRetirementFx.Forget(key,this);foreach(var f in fades)f.Dispose();foreach(var m in owned)if(m!=null)Destroy(m);}
    }
}
