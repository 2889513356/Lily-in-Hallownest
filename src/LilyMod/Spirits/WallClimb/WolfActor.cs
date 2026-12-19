// EL 原版爬墙的执行者：s5070_Killer（狼骑士 Ulv）。
// 原版数据：CAS_WallGrab 的 SpiritClass = BP_s5070_Killer，SPIRIT 播 wall_grab_start/wall_grab_loop，
// 挂在召唤者身上（bAttachSpiritToSummoner=true，Offset X=50 Z=-4），忽略重力。
// 这里只做"抓墙姿态"的呈现，不参与伤害、不接管莉莉的物理。
using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace LilyMod
{
    public sealed class WolfActor : MonoBehaviour
    {
        const string ClipStart = "s5070_Killer/wall_grab_start";
        const string ClipLoop = "s5070_Killer/wall_grab_loop";

        Spine.Skeleton _skeleton;
        Spine.AnimationState _state;
        Mesh _mesh;
        MeshRenderer _visual;
        Material _material;
        Texture2D _texture;
        readonly List<Vector3> _verts = new List<Vector3>();
        readonly List<Vector2> _uvs = new List<Vector2>();
        readonly List<Color> _cols = new List<Color>();
        readonly List<int> _tris = new List<int>();
        float[] _world = new float[8192];

        float _scale = 1f, _face = 1f, _age;
        bool _ready, _playing;
        Vector3 _anchor;
        // 墙面基准：狼的爪尖要对准 _wallX；_wallSide>0 表示墙在右边
        float _wallX, _wallSide = -1f;
        bool _flipChecked;
        bool _scaleLogged;
        float _pawLocalX;

        float _raisedHeight;
        public float RaisedHeight(float skeletonScale) { return _raisedHeight * skeletonScale; }

        // Sample both clips once, before the first summon, so the ledge probe covers
        // the entire raised arm rather than an arbitrary margin above Lily's collider.
        void MeasureRaisedHeight(Spine.SkeletonData data)
        {
            var skeleton = new Spine.Skeleton(data);
            skeleton.SetSkin(_skeleton.Skin);
            var state = new Spine.AnimationState(new Spine.AnimationStateData(data));
            float[] vertices = new float[8192];
            foreach (string clip in new[] { ClipStart, ClipLoop })
            {
                skeleton.SetToSetupPose();
                state.ClearTracks();
                state.SetAnimation(0, clip, false);
                float duration = data.FindAnimation(clip).Duration;
                int steps = Mathf.Max(1, Mathf.CeilToInt(duration * 60f));
                for (int i = 0; i <= steps; i++)
                {
                    if (i > 0) state.Update(duration / steps);
                    state.Apply(skeleton);
                    skeleton.UpdateWorldTransform();
                    foreach (var slot in skeleton.DrawOrder)
                    {
                        if (slot.A <= 0.004f) continue;
                        int count;
                        var region = slot.Attachment as Spine.RegionAttachment;
                        var mesh = slot.Attachment as Spine.MeshAttachment;
                        if (region != null)
                        {
                            region.ComputeWorldVertices(slot.Bone, vertices, 0);
                            count = 8;
                        }
                        else if (mesh != null)
                        {
                            count = mesh.WorldVerticesLength;
                            if (vertices.Length < count) vertices = new float[count];
                            mesh.ComputeWorldVertices(slot, vertices);
                        }
                        else continue;
                        for (int k = 1; k < count; k += 2)
                            _raisedHeight = Mathf.Max(_raisedHeight, vertices[k]);
                    }
                }
            }
        }

        public bool Ready { get { return _ready; } }
        public bool Playing { get { return _playing; } }

        void Awake()
        {
            try
            {
                string dir = Path.Combine(Path.GetDirectoryName(typeof(LilyPlugin).Assembly.Location), "skin", "wolf");
                Spine.SkeletonData data;
                using (var r = new StreamReader(Path.Combine(dir, "s5070_Killer.atlas")))
                {
                    var atlas = new Spine.Atlas(r, dir, new LilyActor.NullTextureLoader());
                    using (var stream = File.OpenRead(Path.Combine(dir, "s5070_Killer.skel")))
                        data = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)).ReadSkeletonData(stream);
                }
                if (data.FindAnimation(ClipStart) == null || data.FindAnimation(ClipLoop) == null)
                    throw new Exception("Missing s5070 wall_grab clips");
                _skeleton = new Spine.Skeleton(data);
                var skin = new Spine.Skin("wolf");
                foreach (var s in data.Skins) skin.AddSkin(s);
                _skeleton.SetSkin(skin);
                _skeleton.SetSlotsToSetupPose();
                MeasureRaisedHeight(data);
                _state = new Spine.AnimationState(new Spine.AnimationStateData(data));

                _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
                if (!LilyActor.LoadPngStatic(_texture, File.ReadAllBytes(Path.Combine(dir, "s5070_Killer.png"))))
                    throw new Exception("Wolf PNG failed");
                _texture.wrapMode = TextureWrapMode.Clamp;
                var shader = Shader.Find("Sprites/Default");
                if (shader == null) throw new Exception("Missing sprite shader");
                _material = new Material(shader) { mainTexture = _texture };

                var go = new GameObject("WolfSpine");
                go.transform.SetParent(transform, false);
                _mesh = new Mesh();
                go.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _visual = go.AddComponent<MeshRenderer>();
                _visual.sharedMaterial = _material;
                SpiritWarmAura.Attach(_visual);
                _visual.enabled = false;
                _ready = true;
            }
            catch (Exception e) { ModLog.Error("Wolf init: " + e); }
        }

        // 由 LilyActor 在抓墙期间每帧调用。anchor 是世界坐标（莉莉抓握点）。
        // wallX = 墙面命中点的世界 x，wallSide = +1 墙在右 / -1 墙在左；
        // 狼的举爪必须落在靠墙一侧，且爪尖正好压在 wallX 上（见 Draw）。
        public bool Show(Vector3 anchor, float facing, float skeletonScale, MeshRenderer lilyBody, float wallX)
        {
            if (!_ready) return false;
            if (!_playing)
            {
                SpiritRetirementFx.Reappear(_visual);
                _skeleton.SetToSetupPose();
                _state.ClearTracks();
                var entry = _state.SetAnimation(0, ClipStart, false);
                if (entry != null) entry.MixDuration = 0f;
                _age = 0f;
                _playing = true;
                _visual.enabled = true;
                _flipChecked = false;
            }
            _anchor = anchor;
            float side = facing >= 0f ? 1f : -1f;
            if (side != _wallSide) { _wallSide = side; _flipChecked = false; }
            _wallX = wallX;
            // 镜像方向不在这里定死：Draw 里会按"举起的爪子必须在靠墙一侧"自行校正。
            // 这里的 skeletonScale 是"世界单位 / 骨架单位"（≈0.0027），不是处刑人那种 0.2 级别的倍率；
            // 沿用 0.01 的下限会把它抬成 0.01，狼会放大到 3.7 倍。
            _scale = skeletonScale > 0.000001f ? skeletonScale : 0.000001f;
            if (lilyBody != null)
            {
                // 与莉莉同一个 sortingOrder，只靠 z 落后一点点：
                // 降 order 会被同层背景建筑盖住，抬高 order 又会压到前景。
                _visual.sortingLayerID = lilyBody.sortingLayerID;
                _visual.sortingOrder = lilyBody.sortingOrder;
                _visual.gameObject.layer = lilyBody.gameObject.layer;
                // 材质保持独立的中性 Sprites/Default：不克隆莉莉的环境材质，
                // 否则狼的贴图会带上场景/光晕色偏（用户反馈"颜色被影响"）。
            }
            // 关键修正：主角自身的 localScale.x = ±1（朝向翻转）会顺着父级作用到网格上，
            // 于是同一套 _face/爪尖参数在不同朝向下会左右颠倒——这就是"抓右墙狼方向反了、
            // 越画越靠后"的真正原因（日志里 keep=1 face=-1 却画成镜像）。这里把父级的
            // 符号抵消掉，保证"顶点局部 x == 世界偏移 x"，爪尖对齐墙面才成立。
            var parent = _visual.transform.parent;
            float ps = parent != null ? parent.lossyScale.x : 1f;
            ps = ps < 0f ? -1f : 1f;
            var ls = _visual.transform.localScale;
            if (ls.x != ps) _visual.transform.localScale = new Vector3(ps, 1f, 1f);
            if (!_scaleLogged)
            {
                _scaleLogged = true;
                ModLog.Info("狼: 父级朝向符号=" + ps.ToString("0") + "（-1 表示已被抵消一次翻转）");
            }
            return true;
        }

        public void Hide(bool natural = false)
        {
            if (natural) {
                if (_playing && _visual != null && _visual.enabled)
                    SpiritRetirementFx.SoftReturn(_visual, _visual.transform.position, "s5070");
            } else if (_visual != null) SpiritRetirementFx.Clear(_visual);
            if (!_playing) return;
            _playing = false;
            if (_visual != null) _visual.enabled = false;
        }

        void Update()
        {
            if (!_playing || _state == null) return;
            _age += Time.deltaTime;
            // 起手 0.333s 结束后接循环
            if (_age >= 0.333f && _state.GetCurrent(0) != null &&
                _state.GetCurrent(0).Animation != null && _state.GetCurrent(0).Animation.Name == ClipStart)
            {
                var loop = _state.SetAnimation(0, ClipLoop, true);
                if (loop != null) loop.MixDuration = 0.05f;
            }
            _state.Update(Time.deltaTime);
            _state.Apply(_skeleton);
            _skeleton.UpdateWorldTransform();
            Draw();
        }

        void Draw()
        {
            if (_visual == null) return;
            BuildMesh(_face);
            if (!_flipChecked)
            {
                float mid = 0f;
                if (LilyPlugin.WallWolfKeepFacing)
                {
                    // 用户要求（2026-10-31）：右墙不要镜像。狼始终用资源原方向——举刀的那只手
                    // 永远在同一侧，和抓左墙时看到的一模一样；只有站位跟着墙换边。
                    // 此时靠墙的是身体/披风那侧，骨刃朝墙外，不再压在墙上。
                    if (_face != -1f) BuildMesh(-1f);
                }
                else
                {
                    // 自我校正：用【包围盒中心】判断身体朝哪边（不用顶点均值——爪子和披风的顶点数
                    // 不均衡，均值容易贴着 0 抖动）。要求身体重心在远离墙的一侧、爪子朝墙。
                    mid = (MinVertexX() + MaxVertexX()) * 0.5f;
                    if (Mathf.Sign(mid) != -Mathf.Sign(_wallSide)) BuildMesh(-_face);
                }
                _flipChecked = true;
                ModLog.Info("狼: side=" + _wallSide.ToString("0") + " face=" + _face.ToString("0") +
                            " keep=" + (LilyPlugin.WallWolfKeepFacing ? 1 : 0) +
                            " bboxMid=" + mid.ToString("0.###") + " min=" + MinVertexX().ToString("0.###") +
                            " max=" + MaxVertexX().ToString("0.###") + " wallX=" + _wallX.ToString("0.##"));
            }
            // 每帧按当前姿势取最靠墙的一点，爪子始终贴在墙上（身体随动画摆动，手不飘）。
            _pawLocalX = _wallSide > 0f ? MaxVertexX() : MinVertexX();
            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_cols);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
            // 把最靠墙的那一点（爪尖）压在墙面上，再朝墙内压 0.03，读作"扣住"。
            _visual.transform.position = new Vector3(_wallX + _wallSide * 0.03f - _pawLocalX, _anchor.y, _anchor.z);
        }

        float MinVertexX()
        {
            float m = 0f;
            for (int i = 0; i < _verts.Count; i++) if (_verts[i].x < m) m = _verts[i].x;
            return m;
        }

        float MaxVertexX()
        {
            float m = 0f;
            for (int i = 0; i < _verts.Count; i++) if (_verts[i].x > m) m = _verts[i].x;
            return m;
        }

        void BuildMesh(float face)
        {
            _face = face;
            _verts.Clear(); _uvs.Clear(); _cols.Clear(); _tris.Clear();
            foreach (var slot in _skeleton.DrawOrder)
            {
                var att = slot.Attachment;
                if (att == null || slot.A <= 0.004f) continue;
                float[] uv; int[] tri; int count;
                var region = att as Spine.RegionAttachment;
                var meshAtt = att as Spine.MeshAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, _world, 0);
                    uv = region.UVs; tri = new[] { 0, 1, 2, 0, 2, 3 }; count = 4;
                }
                else if (meshAtt != null)
                {
                    count = meshAtt.WorldVerticesLength / 2;
                    if (_world.Length < count * 2) _world = new float[count * 2];
                    meshAtt.ComputeWorldVertices(slot, _world);
                    uv = meshAtt.UVs; tri = meshAtt.Triangles;
                }
                else continue;

                int start = _verts.Count;
                for (int k = 0; k < count; k++)
                {
                    _verts.Add(new Vector3(-_face * _world[k * 2] * _scale, _world[k * 2 + 1] * _scale, 0f));
                    _uvs.Add(new Vector2(uv[k * 2], 1f - uv[k * 2 + 1]));
                    _cols.Add(new Color(slot.R, slot.G, slot.B, slot.A));
                }
                for (int t = 0; t < tri.Length; t += 3)
                {
                    // 镜像时绕序反向，否则背面剔除会让整只狼消失
                    _tris.Add(start + tri[t]);
                    _tris.Add(start + tri[_face >= 0f ? t + 1 : t + 2]);
                    _tris.Add(start + tri[_face >= 0f ? t + 2 : t + 1]);
                }
            }
        }

        void OnDisable() { Hide(); }
        void OnDestroy()
        {
            if (_visual != null) { SpiritRetirementFx.Clear(_visual); Destroy(_visual.gameObject); }
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (_texture != null) Destroy(_texture);
        }
    }
}
