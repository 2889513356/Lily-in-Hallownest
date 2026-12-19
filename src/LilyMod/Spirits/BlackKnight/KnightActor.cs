// 黄昏骑士（s5000_Unknown）驱动器：莉莉的平A由他执行。
// 原作机制：莉莉召唤灵体 -> 骑士挥大剑。骨架自带 attack_A~E / attack_air_A~E / attack_SP_Lv1~4。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEngine;
using SSkeleton = Spine.Skeleton;
using SState = Spine.AnimationState;
using SStateData = Spine.AnimationStateData;
using SSkin = Spine.Skin;

namespace LilyMod
{
    public class KnightActor : MonoBehaviour
    {
        SSkeleton _skeleton;
        SState _state;
        Spine.SkeletonData _data;
        SSkeleton _probe;
        Mesh _mesh;
        Material _material;
        Texture2D _texture;
        MeshRenderer _renderer;
        MeshRenderer _sortingSource;
        // 骨架高约 667 单位，按 3.2 世界单位渲染（比莉莉高一头）
        float _scale = 0.004416f;   // 0.0048 × 0.92
        string _curAnim;
        string _idleAnim = "idle";
        readonly Dictionary<string, bool> _flipCache = new Dictionary<string, bool>();
        readonly List<Vector3> _verts = new List<Vector3>(2048);
        readonly List<Vector2> _uvs = new List<Vector2>(2048);
        readonly List<Color32> _cols = new List<Color32>(2048);
        readonly List<int> _tris = new List<int>(4096);
        float[] _wv = new float[2048];
        float _footDelta;
        string _prefix = "";
        float _faceSign = 1f;
        Spine.Bone _bladeMotionBone;
        float _bladeMotionSetupX, _fifthBladeOffsetX;
        bool _fifthBladeAnchorFrozen;
        KnightFrictionFx _friction;

        // Sample the original Weapon_01 at each scheduled birth, not at the
        // current frame. This preserves the trail during low FPS / faster clips.
        internal bool SampleFrictionPose(float trackTime,float parentX,float parentY,
            out Vector3 position,out Vector3 xAxis,out Vector3 yAxis)
        {
            position=Vector3.zero;xAxis=Vector3.right;yAxis=Vector3.up;
            if(_strikeTrack==null||_probe==null)return false;
            _probe.SetToSetupPose();
            _strikeTrack.Animation.Apply(_probe,0,trackTime,false,null,1f,Spine.MixBlend.Setup,Spine.MixDirection.In);
            _probe.UpdateWorldTransform();
            var bone=_probe.FindBone("Weapon_01");if(bone==null)return false;
            var root=_probe.Bones.Items[0];
            // Original notify offset (-30,-30), scale (2,2); five local parent
            // points are retained per emitter, while emitted children are world-space.
            float lx=-30f+parentX*KnightFrictionData.NotifyScale;
            float ly=-30f+parentY*KnightFrictionData.NotifyScale;
            position=SwordWorld(new Vector2(bone.WorldX+bone.A*lx+bone.B*ly,
                bone.WorldY+bone.C*lx+bone.D*ly),root);
            xAxis=new Vector3(bone.A*_faceSign,bone.C,0).normalized;
            yAxis=new Vector3(bone.B*_faceSign,bone.D,0).normalized;
            return true;
        }

        // Ch_ctrl2 carries the visible lunge inside Spine; transform stays put.
        // Horizontal translation only: retain the approved blade height and sweep.
        public Vector3 BladeEffectAnchor(int segment) => transform.position +
            new Vector3(segment == 4 ? _fifthBladeOffsetX : 0f, 0f, 0f);

        void UpdateBladeEffectAnchor()
        {
            if (_fifthBladeAnchorFrozen || _bladeMotionBone == null || _strikeTrack == null
                || !ReferenceEquals(_state.GetCurrent(0), _strikeTrack)) return;
            var root = _skeleton.Bones.Items[0];
            _fifthBladeOffsetX = KnightBladeAnchor.HorizontalOffset(4,
                _bladeMotionBone.WorldX - root.WorldX, _bladeMotionSetupX, _scale, _faceSign);
            // Residue stays at the last strike position, not a later idle/recovery pose.
            if (_damageEnd >= 0f && _strikeTrack.TrackTime >= _damageEnd)
                _fifthBladeAnchorFrozen = true;
        }

        // 五段连击（原作 attack_A~E 的连续技）
        public static readonly string[] Combo = {
            "attack_A", "attack_B", "attack_C", "attack_D", "attack_E"
        };
        public static readonly string[] ComboAir = {
            "attack_air_A", "attack_air_B", "attack_air_C", "attack_air_D", "attack_air_E"
        };

        public bool Ready { get; private set; }

        // ---- 挥砍点追踪（EL 刀光要跟着剑走）----
        // 不需要知道剑的槽名：挥砍时**位移最大的骨骼**就是持剑手/剑骨，
        // 每帧比较骨骼世界坐标差找到它，输出世界坐标给 FxActor 生成刀光轨迹。
        readonly Dictionary<int, Vector2> _prevBone = new Dictionary<int, Vector2>();
        public Vector3 SwingPoint { get; private set; }     // 挥砍点世界坐标
        public Vector3 SwingDir { get; private set; }       // 挥砍方向（归一化）
        public bool SwingActive { get; private set; }       // 最近一帧有显著位移
        public float SwingSpeed { get; private set; }       // 位移速度（世界单位/秒）
        float _swingHoldT;

        // ---- 剑骨连续追踪（刀光要真正"绑在剑上"）----
        // 上面那组只在"骨骼有明显位移"时更新，剑一停数据就冻住，刀光跟随会断在半路。
        // 这里把挥砍时锁定的那根骨骼每帧都读出来（位置 + 朝向），刀光才能真正跟剑走。
        int _swordBone = -1;
        float _swordHoldT;
        public Vector3 SwordPos { get; private set; }       // 剑骨世界坐标（每帧更新）
        public float SwordAngle { get; private set; }       // 剑骨画面朝向（度，已按 facing 镜像）
        public bool SwordValid { get; private set; }        // 剑骨是否已锁定

        /// <summary>
        /// 骑士挂在场景根上（不是莉莉的子物体），这样莉莉跳起/移动时他会留在原地，
        /// 与原作一致 —— 他是一个独立的灵体，不是长在莉莉身上的。
        /// </summary>
        public static KnightActor Create(Transform parent, string dir, Vector3 localPos)
        {
            var go = new GameObject("LilyKnight");
            // 骑士现在挂在场景根上，切房间时会被场景卸载掉 —— 必须跨场景保留，
            // 否则 Unity 的 == null 判定会让他"消失"（出招时变成黑骑士=无）。
            DontDestroyOnLoad(go);
            var k = go.AddComponent<KnightActor>();
            var src = parent != null ? parent.GetComponent<MeshRenderer>() : null;
            if (k.Init(dir, src))
            {
                go.transform.position = new Vector3(0f, 0f, 0.05f);
                return k;
            }
            Destroy(go);
            return null;
        }

        /// <summary>出招瞬间把骑士摆到莉莉身后（世界坐标）。</summary>
        public void PlaceAt(Vector3 worldPos)
        {
            var t = transform;
            // 同排序层内略位于莉莉后方，重叠时由莉莉遮挡，不改变场景排序。
            float z = _sortingSource != null ? _sortingSource.transform.position.z + 0.01f : 0.01f;
            t.position = new Vector3(worldPos.x, worldPos.y, z);
        }

        bool Init(string dir, MeshRenderer srcRenderer = null)
        {
            try
            {
                string skelPath = Directory.GetFiles(dir, "*.skel").OrderBy(x => x).First();
                string atlasPath = Directory.GetFiles(dir, "*.atlas").OrderBy(x => x).First();
                string texPath = Directory.GetFiles(dir, "*.png").OrderBy(x => x).First();

                var loader = new LilyActor.NullTextureLoader();
                var atlas = new Spine.Atlas(new StreamReader(atlasPath), dir, loader);
                var bin = new Spine.SkeletonBinary(new Spine.AtlasAttachmentLoader(atlas)) { Scale = 1f };
                using (var fs = File.OpenRead(skelPath))
                    _data = bin.ReadSkeletonData(fs);

                _skeleton = new SSkeleton(_data);
                // 这套骨架的基础皮肤叫 default（不是 _common），必须合并，否则身体部件全丢
                var skin = new SSkin("all");
                foreach (var s in _data.Skins) skin.AddSkin(s);
                _skeleton.SetSkin(skin);
                _skeleton.SetSlotsToSetupPose();

                _probe = new SSkeleton(_data);
                var ps = new SSkin("probe");
                foreach (var s in _data.Skins) ps.AddSkin(s);
                _probe.SetSkin(ps);
                _probe.SetSlotsToSetupPose();
                _probe.UpdateWorldTransform();
                _skeleton.UpdateWorldTransform();
                _bladeMotionBone = _skeleton.FindBone("Ch_ctrl2");
                _bladeMotionSetupX = _bladeMotionBone != null
                    ? _bladeMotionBone.WorldX - _skeleton.Bones.Items[0].WorldX : 0f;

                // 动画前缀（如 s5000_Unknown/）
                foreach (var an in _data.Animations)
                {
                    int i = an.Name.IndexOf('/');
                    if (i > 0) { _prefix = an.Name.Substring(0, i + 1); break; }
                }
                if (_data.FindAnimation(_prefix + "idle") != null) _idleAnim = "idle";
                else if (_data.FindAnimation(_prefix + "idle_peace") != null) _idleAnim = "idle_peace";
                else if (_data.FindAnimation(_prefix + "rest") != null) _idleAnim = "rest";

                // 脚底基准必须在"确定 idle 之后"测量：绑定姿势常常是躺卧/跪姿，
                // 用它当基准会把骑士整体抬到半空（脚不在莉莉的水平线上）。
                MeasureFoot();

                _state = new SState(new SStateData(_data) { DefaultMix = 0.06f });

                var tex = _texture = new Texture2D(2, 2, TextureFormat.RGBA32, false, false);
                if (!LilyActor.LoadPngStatic(tex, File.ReadAllBytes(texPath)))
                {
                    ModLog.Warn("黄昏骑士贴图加载失败");
                    return false;
                }
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.filterMode = FilterMode.Bilinear;

                // 骑士已脱离莉莉，父级为 null；材质/层级来源改为外部传入
                var src = srcRenderer;
                Material mat;
                if (src != null && src.sharedMaterial != null)
                    mat = new Material(src.sharedMaterial) { mainTexture = tex };
                else
                    mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
                _material = mat;

                // 独立灵体不得继承主角受击闪白或提亮参数。
                if (mat.HasProperty("_FlashAmount")) mat.SetFloat("_FlashAmount", 0f);
                if (mat.HasProperty("_FlashColor")) mat.SetColor("_FlashColor", Color.clear);
                if (mat.HasProperty("_Color")) mat.SetColor("_Color", Color.white);
                _sortingSource = src;

                var mf = gameObject.AddComponent<MeshFilter>();
                _mesh = new Mesh { name = "KnightMesh" };
                _mesh.MarkDynamic();
                mf.sharedMesh = _mesh;
                _renderer = gameObject.AddComponent<MeshRenderer>();
                _renderer.sharedMaterial = mat;
                _renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                if (src != null)
                {
                    _renderer.sortingLayerName = src.sortingLayerName;
                    _renderer.sortingLayerID = src.sortingLayerID;
                    _renderer.sortingOrder = src.sortingOrder;
                }

                _bodyFx = new KnightSpiritBodyFx(_renderer);
                SpiritWarmAura.Attach(_renderer);
                _renderer.enabled = false;   // 平时隐藏，攻击时现身
                Ready = true;
                ModLog.Info($"黄昏骑士已就绪: {_data.Bones.Count}骨 {_data.Slots.Count}槽 {_data.Animations.Count}动画 待机={_idleAnim}");
                return true;
            }
            catch (Exception e)
            {
                ModLog.Error("黄昏骑士初始化失败: " + e);
                return false;
            }
        }

        void MeasureFoot()
        {
            // 先把 idle 首帧摆出来，再量包围盒底边
            var idle = _data.FindAnimation(_prefix + _idleAnim);
            if (idle != null)
            {
                _probe.SetToSetupPose();
                idle.Apply(_probe, 0, 0, false, null, 1f, Spine.MixBlend.Setup, Spine.MixDirection.In);
                _probe.UpdateWorldTransform();
            }

            float minY = float.MaxValue;
            float[] tmp = new float[2048];
            foreach (var slot in _probe.Slots.Items)
            {
                if (slot.Attachment == null) continue;
                var region = slot.Attachment as Spine.RegionAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, tmp, 0);
                    for (int k = 0; k < 4; k++) if (tmp[k * 2 + 1] < minY) minY = tmp[k * 2 + 1];
                }
                else
                {
                    var mesh = slot.Attachment as Spine.MeshAttachment;
                    if (mesh == null) continue;
                    int n = mesh.WorldVerticesLength / 2;
                    if (tmp.Length < n * 2) tmp = new float[n * 2];
                    mesh.ComputeWorldVertices(slot, tmp);
                    for (int k = 0; k < n; k++) if (tmp[k * 2 + 1] < minY) minY = tmp[k * 2 + 1];
                }
            }
            _footDelta = minY > 1e30f ? 0f : minY - _probe.Bones.Items[0].WorldY;
        }

        /// <summary>该动画是否原生朝左。</summary>
        bool NativeFacingLeft(string shortName)
        {
            if (_flipCache.TryGetValue(shortName, out var flip)) return flip;
            flip = false;
            try
            {
                string full = _data.FindAnimation(_prefix + shortName) != null ? _prefix + shortName : shortName;
                var a = _data.FindAnimation(full);
                if (a != null)
                {
                    // 多点采样取偏离最大者，单点容易在"头骨正上方"时判反
                    float best = 0f;
                    var head = Array.Find(_probe.Bones.Items, b => b.Data.Name.ToLower().Contains("head"));
                    int cnt = 0;
                    for (int si = 0; si < 8; si++)
                    {
                        float t = a.Duration * si / 8f;
                        _probe.SetToSetupPose();
                        a.Apply(_probe, 0, t, false, null, 1f, Spine.MixBlend.Setup, Spine.MixDirection.In);
                        _probe.UpdateWorldTransform();
                        var root = _probe.Bones.Items[0];
                        best += head != null ? head.WorldX - root.WorldX : 0f;
                        cnt++;
                    }
                    if (cnt > 0) best /= cnt;
                    if (head == null || Mathf.Abs(best) < 1.0f)
                        best = LilyActor.BoundsCenterX(_probe) - _probe.Bones.Items[0].WorldX;
                    flip = best < 0f;
                }
            }
            catch { }
            _flipCache[shortName] = flip;
            return flip;
        }

        /// <summary>某段动画的真实时长（秒）。找不到返回 0。</summary>
        public float AnimationDuration(string shortName)
        {
            if (!Ready) return 0f;
            string full = _data.FindAnimation(_prefix + shortName) != null ? _prefix + shortName : shortName;
            var a = _data.FindAnimation(full);
            return a != null ? a.Duration : 0f;
        }

        /// <summary>播放攻击动画并显示骑士。anim 传短名（attack_A）。</summary>
        public void Strike(string shortName, float targetDuration, float facing, bool inPlace = false)
        {
            CancelStrike();
            StrikeGeneration++;
            if (!Ready) return;
            string full = _data.FindAnimation(_prefix + shortName) != null ? _prefix + shortName : shortName;
            // Original InPlace command actions select stand clips, while cue IDs remain canonical.
            string visualName = inPlace ? shortName.Replace("attack_", "attack_stand_") : shortName;
            if (_data.FindAnimation(_prefix + visualName) != null) full = _prefix + visualName;
            _audioAnimation = shortName;
            _retiring = false; _retireAge = 0f; _bodyAlpha = 1f;
            // Each strike owns its facing through recovery and retirement.
            // Lily may turn independently; only the next strike samples her direction.
            _faceSign = facing < 0f ? 1f : -1f;
            _nativeLeft = NativeFacingLeft(shortName);
            // Hidden actors must not blend from a stale pose left by a previous summon.
            bool appearing = !_renderer.enabled;
            if (appearing) { _state.ClearTracks(); _skeleton.SetToSetupPose(); }
            _strikeTrack = _state.SetAnimation(0, full, false);
            _strikeTrack.MixDuration = 0f; // Both source forward and in-place commands author BlendIn=0.
            _animationUpdatedAt = Time.time;
            _fifthBladeOffsetX = 0f;
            _fifthBladeAnchorFrozen = shortName != "attack_E" && shortName != "attack_air_E";
            _groundImpactPending = shortName == "attack_E";
            NailDamageMultiplier = shortName == "attack_E" ? 2 : 1;
            _strikeAt = FxBladeData.StrikeTime(shortName);
            _damageEnd = FxBladeData.DamageEnd(shortName);
            _strikeFired = false;
            var a = _data.FindAnimation(full);
            if (a != null && a.Duration > 0.05f)
                _state.TimeScale = Mathf.Clamp(a.Duration / targetDuration, 0.5f, 4f);
            _curAnim = full;
            _renderer.enabled = true;
            if(appearing)SpiritWarmAura.StartAppearance(_renderer,true); // Its native body shader owns the filter; common halo alone follows the phase.
            _bodyFx?.Strike(appearing);
            if (appearing && LilyPlugin.AttackFx) KnightSpiritTransitionFx.Emit(transform.position,_renderer,true);
            if(shortName == "attack_E" && LilyPlugin.AttackFx)
                _friction=KnightFrictionFx.Create(this,_renderer,inPlace,StrikeGeneration);
            if (!_loggedStrike) { ModLog.Info("黄昏骑士出击: " + full); _loggedStrike = true; }
        }
        public int StrikeGeneration { get; private set; }
        public float StrikePlaybackRate => _state == null ? 1f :
            Mathf.Max(0f, _state.TimeScale * (_strikeTrack != null ? _strikeTrack.TimeScale : 1f));
        internal float RemainingDamageSeconds => _strikeTrack == null ? 0f :
            Mathf.Max(0f, _damageEnd - _strikeTrack.TrackTime) / Mathf.Max(.001f, StrikePlaybackRate);
        public event Action StrikeFrame;
        public event Action StrikeExpired;
        public int NailDamageMultiplier { get; private set; } = 1;
        float _strikeAt = -1f;
        bool _strikeFired, _groundImpactPending;
        Spine.TrackEntry _strikeTrack;
        float _damageEnd = -1f;
        public bool DamageWindowActive => _strikeFired && _strikeTrack != null &&
            ReferenceEquals(_state.GetCurrent(0), _strikeTrack) &&
            FxBladeData.InDamageWindow(_strikeTrack.TrackTime, _strikeAt, _damageEnd);
        public void CancelStrike()
        {
            if(_friction!=null){_friction.StopEmission();_friction=null;}
            _strikeAt = -1f;
            _groundImpactPending = false;
            _strikeFired = true;
            _strikeTrack = null;
            AttackPatch.CloseKnightWindows(this);
        }
        void OnDisable() { _bodyFx?.Reset(); CancelStrike(); }
        void OnDestroy()
        {
            _bodyFx?.Dispose();
            if (_mesh != null) Destroy(_mesh);
            if (_material != null) Destroy(_material);
            if (_texture != null) Destroy(_texture);
        }
        bool _loggedStrike;
        bool _nativeLeft;

        /// <summary>本刀起手时的朝向：+1 右 / -1 左，退场前保持不变。</summary>
        public float Facing => -_faceSign;

        string _audioAnimation;
        float _animationUpdatedAt;
        KnightSpiritBodyFx _bodyFx;
        bool _retiring;
        float _retireAge, _bodyAlpha = 1f;
        // BP_SpiritCharacterBase FadeOut: linear 1 -> 0 over .5s.
        // Body envelope only: PS_Return_M fragmentation remains a separate effect.
        // Fully disappearing is a combo break, but never a recovery/lock on Lily.
        public event Action Disappeared;
        public void Retire()
        {
            if (!Ready || !_renderer.enabled || _retiring) return;
            var track = _state.GetCurrent(0);
            if (track != null && track.TrackTime < track.Animation.Duration) return;
            CancelStrike();
            _retiring = true; _retireAge = 0f;
            SpiritRetirementFx.BeginLive(_bodyFx,_renderer,transform.position,"s5000");
        }
        public void Hide()
        {
            _bodyFx?.Reset();
            _retiring = false; _bodyAlpha = 1f;
            CancelStrike();
            if (!Ready) return;
            _renderer.enabled = false;
            _curAnim = null;
        }

        void LateUpdate()
        {
            if (!Ready || !_renderer.enabled) return;
            if (_sortingSource != null)
            {
                // 层级与 z 都交给 SpiritSorting 一处决定，避免两处偏移叠加：
                // z 一旦越过 +0.01 就会被莉莉的环境光晕盖住，贴图颜色被洗掉。
                SpiritSorting.Apply(_renderer,_sortingSource);
            }
            _bodyFx?.Tick(Time.deltaTime);
            if (_retiring) {
                _retireAge += Time.deltaTime;
                _bodyAlpha = _bodyFx != null && _bodyFx.HandlesDissolve ? 1f : Mathf.Clamp01(1f - _retireAge / .5f);
                // Natural FadeOut completion is the combo break. Forced hides
                // (pogo / interrupt / teardown) manage their own chain state.
                if (_retireAge >= SpiritRetirementFx.Duration) { Hide(); Disappeared?.Invoke(); return; }
            }
            float audioPrevious=_state.GetCurrent(0)?.TrackTime ?? 0f;
            // Strike is admitted in Update. That frame's delta predates the strike:
            // consuming it here makes the sword one frame ahead of Lily's absolute pose.
            float animationDelta=Mathf.Max(0f,Time.time-_animationUpdatedAt);
            _animationUpdatedAt=Time.time;
            _state.Update(animationDelta);
            var audioTrack=_state.GetCurrent(0);
            if(audioTrack!=null && ReferenceEquals(audioTrack,_strikeTrack))SpiritAudio.Tick("knight",_audioAnimation,audioPrevious,audioTrack.TrackTime);
            _state.Apply(_skeleton);
            _skeleton.UpdateWorldTransform();
            UpdateBladeEffectAnchor();
            RebuildMesh();
            TrackSwing();
            // Refresh the native carrier after this frame's posed sword update.
            AttackPatch.RefreshKnightHitboxes();
            var track = _state.GetCurrent(0);
            if(_friction!=null && track!=null && ReferenceEquals(track,_strikeTrack))
                _friction.Advance(audioPrevious,track.TrackTime,StrikePlaybackRate);
            // Fire on the frame the greatsword actually lies on the floor.
            // probe-sword (same root-relative convention as RebuildMesh) puts the
            // blade's lowest point at +0.64u above ground at t=0.467, +0.17u at
            // t=0.490 and -0.02u at t=0.513, i.e. contact at t~0.51 of both
            // attack_E and attack_stand_E. The previous "SwordTip.y near ground"
            // test could never pass: with the blade flat, the UV tip point keeps
            // floating ~0.16u up, so the burst always slipped to the 0.62 fallback.
            if(_groundImpactPending && track!=null && ReferenceEquals(track,_strikeTrack)
                && FxBladeData.GroundImpactReady(track.TrackTime,FxBladeData.GroundImpactAt)) {
                _groundImpactPending=false;
                if(LilyPlugin.AttackFx) {
                    // Same cue as the ground burst: EL authors a Light camera shake
                    // notify on the 0.9333s fifth-strike sequences, so the camera
                    // reacts on the frame the greatsword lies on the floor.
                    KnightImpactShake.Play("attack_E track="+track.TrackTime.ToString("F3"));
                    // Gameplay capture 2026-11-01 confirms the actor root remains
                    // behind the posed knight. Place the impact below the rendered
                    // blade, not relative to that root (which put it beside Lily).
                    float bladeMinX=SwordSpanX>0.05f?SwordSpanLo:Mathf.Min(SwordBase.x,SwordTip.x);
                    float bladeMaxX=SwordSpanX>0.05f?SwordSpanHi:Mathf.Max(SwordBase.x,SwordTip.x);
                    float bladeSpan=Mathf.Max(.9f,Mathf.Abs(bladeMaxX-bladeMinX));
                    float facing=SwordTip.x>=SwordBase.x?1f:-1f;
                    float bedWidth=Mathf.Clamp(bladeSpan*.85f,2f,6f);
                    float bedCenterX=FxBladeData.GroundBedCenter(bladeMinX,bladeMaxX);
                    var from=new Vector3(bedCenterX,transform.position.y+1f,0);
                    var ground=Physics2D.Raycast(from,Vector2.down,3f,1<<8);
                    // If the blade extends past a ledge, the actor ray supplies only
                    // the floor height. Never snap the effect's X back behind the sword.
                    if(ground.collider==null)
                        ground=Physics2D.Raycast(new Vector3(transform.position.x,transform.position.y+1f,0),Vector2.down,3f,1<<8);
                    ModLog.Info("Knight ground cue track="+track.TrackTime+" from="+from+" base="+SwordBase+" tip="+SwordTip+" span="+bladeSpan+" bed="+bedWidth+" center="+bedCenterX+" root="+transform.position+" facing="+facing+" ground="+(ground.collider!=null?ground.collider.name:"none")+" point="+ground.point+" normal="+ground.normal);
                    if(ground.collider!=null && ground.normal.y>.5f) {
                        var anchor=new GameObject("KnightGroundImpact");anchor.layer=gameObject.layer;
                        anchor.transform.position=new Vector3(bedCenterX,ground.point.y+.015f,transform.position.z);
                        // The independently rendered streaks already use this exact
                        // world-space bed width; do not rescale them twice in the FX.
                        EleineFx.CreateKnightGround(anchor.transform,_renderer,bedWidth,facing);Destroy(anchor,4f);
                    }
                }
            }
            if (track != null && FxBladeData.ShouldStrike(track.TrackTime, _strikeAt, _damageEnd,
                _strikeFired, ReferenceEquals(track, _strikeTrack), Time.deltaTime))
            {
                _strikeFired = true;
                StrikeFrame?.Invoke();
            }
            if (!_strikeFired && track != null && ReferenceEquals(track, _strikeTrack) &&
                _damageEnd >= 0f && track.TrackTime >= _damageEnd)
            {
                _strikeFired = true;
                StrikeExpired?.Invoke();
            }
            if (!DamageWindowActive) AttackPatch.CloseKnightWindows(this);
        }

        /// <summary>
        /// 找"当前帧位移最大的骨骼"= 挥砍时的剑骨/持剑手，记录其世界坐标与方向。
        /// 找不到显著位移时保持上次结果并开始衰减，避免待机时裙摆乱跳。
        /// </summary>
        public string SwordSource { get; private set; }
        public float SwordLength { get; private set; }
        readonly float[] _swordVertices = new float[8];
        float[] _swordMeshVertices = new float[32];
        string _loggedSwordType;
        bool _swordErrorLogged;

        public Vector3 SwordBase { get; private set; }
        public Vector3 SwordTip { get; private set; }
        // Full rendered blade extent on screen (all mesh vertices, not just the
        // SwordBase->SwordTip UV centreline). The centreline only spans 2.76u of a
        // 4.28u greatsword, which is why sizing the ground burst off it left the
        // streak bed at roughly half the original width.
        public float SwordSpanLo { get; private set; }
        public float SwordSpanHi { get; private set; }
        public float SwordSpanX { get { return Mathf.Abs(SwordSpanHi - SwordSpanLo); } }

        readonly AttackEmberAnchor.Bones _attackEmberBones=new AttackEmberAnchor.Bones();
        internal bool TryAttackEmberAnchor(MeshRenderer body,out Vector3 center,out float height)
        {
            center=Vector3.zero;height=0f;
            return body==_renderer && _attackEmberBones.Read(_skeleton,true,body.transform,_scale,
                _faceSign,_footDelta,Vector3.zero,out center,out height);
        }
        Vector3 SwordWorld(Vector2 v, Spine.Bone root)
        {
            return transform.TransformPoint(new Vector3((v.x-root.WorldX)*_scale*_faceSign,
                (v.y-root.WorldY-_footDelta)*_scale, 0f));
        }

        Vector2 SwordUvPoint(Spine.MeshAttachment mesh, float u, float v)
        {
            var uv = mesh.UVs;
            float minU=float.PositiveInfinity, minV=minU, maxU=float.NegativeInfinity, maxV=maxU;
            for(int i=0;i<uv.Length;i+=2)
            { minU=Mathf.Min(minU,uv[i]); maxU=Mathf.Max(maxU,uv[i]); minV=Mathf.Min(minV,uv[i+1]); maxV=Mathf.Max(maxV,uv[i+1]); }
            var target=new Vector2(Mathf.Lerp(minU,maxU,u),Mathf.Lerp(minV,maxV,v));
            var triangles=mesh.Triangles;
            float best=float.PositiveInfinity; Vector2 result=Vector2.zero;
            for(int i=0;i<triangles.Length;i+=3)
            {
                int ia=triangles[i]*2, ib=triangles[i+1]*2, ic=triangles[i+2]*2;
                var a=new Vector2(uv[ia],uv[ia+1]); var b=new Vector2(uv[ib],uv[ib+1]); var c=new Vector2(uv[ic],uv[ic+1]);
                var ab=b-a; var ac=c-a; var q=target-a;
                float det=ab.x*ac.y-ab.y*ac.x;
                if(Mathf.Abs(det)<1e-10f) continue;
                float wb=(q.x*ac.y-q.y*ac.x)/det, wc=(ab.x*q.y-ab.y*q.x)/det, wa=1f-wb-wc;
                float penalty=Mathf.Max(0f,-wa)+Mathf.Max(0f,-wb)+Mathf.Max(0f,-wc);
                if(penalty>=best) continue;
                best=penalty;
                result=new Vector2(_swordMeshVertices[ia]*wa+_swordMeshVertices[ib]*wb+_swordMeshVertices[ic]*wc,
                    _swordMeshVertices[ia+1]*wa+_swordMeshVertices[ib+1]*wb+_swordMeshVertices[ic+1]*wc);
                if(penalty==0f) break;
            }
            return result;
        }

        void TrackSwing()
        {
            try
            {
                var root = _skeleton.Bones.Items[0];
                float bestSq = 0f, bestVx = 0f, bestVy = 0f, bestX = 0f, bestY = 0f;
                int bestIdx = -1;
                var bones = _skeleton.Bones.Items;
                for (int i = 0; i < _skeleton.Bones.Count; i++)
                {
                    var b = bones[i];
                    var cur = new Vector2(b.WorldX, b.WorldY);
                    if (_prevBone.TryGetValue(i, out var prev))
                    {
                        float dx = cur.x - prev.x, dy = cur.y - prev.y;
                        float sq = dx * dx + dy * dy;
                        if (sq > bestSq) { bestSq = sq; bestVx = dx; bestVy = dy; bestX = cur.x; bestY = cur.y; bestIdx = i; }
                    }
                    _prevBone[i] = cur;
                }
                // 阈值：Spine 单位下每帧位移 > 1.2 才算挥砍（待机呼吸约 0.1-0.5）
                if (bestSq > 1.44f)
                {
                    float dt = Mathf.Max(1e-4f, Time.deltaTime);
                    SwingPoint = transform.position + new Vector3(
                        (bestX - root.WorldX) * _scale * _faceSign,
                        (bestY - root.WorldY) * _scale, 0f);
                    float len = Mathf.Sqrt(bestSq);
                    SwingDir = new Vector3(bestVx / len * _faceSign, bestVy / len, 0f);
                    SwingSpeed = len * _scale / dt;
                    SwingActive = true;
                    _swingHoldT = 0.08f;
                    // 锁定剑骨：本帧位移最大的那根就是持剑手/剑骨，之后每帧连续读它
                    // 剑槽在下方按真实附件识别，不再拿最快移动的衣摆/手臂冒充剑。
                }
                else if (_swingHoldT > 0f)
                {
                    _swingHoldT -= Time.deltaTime;
                }
                else
                {
                    SwingActive = false;
                    SwingSpeed = 0f;
                }

                // ---- 剑骨连续位置/朝向（不受"本帧是否有位移"限制）----
                _swordBone = -1;
                Spine.RegionAttachment swordRegion = null;
                Spine.Slot swordSlot = null;
                for (int si = 0; si < _skeleton.Slots.Count; si++)
                {
                    var slot = _skeleton.Slots.Items[si];
                    if (slot.Attachment == null || slot.A <= 0.004f) continue;
                    string name = slot.Attachment.Name;
                    if (name == null || name.IndexOf("Sword_00_", StringComparison.OrdinalIgnoreCase) < 0) continue;
                    _swordBone = slot.Bone.Data.Index;
                    SwordSource = si + ":" + _swordBone + ":" + name;
                    swordRegion = slot.Attachment as Spine.RegionAttachment;
                    swordSlot = slot;
                    _swordHoldT = 0.1f;
                    break;
                }
                if (_swordHoldT > 0f) _swordHoldT -= Time.deltaTime;
                if (_swordBone >= 0 && _swordBone < _skeleton.Bones.Count && _swordHoldT > 0f)
                {
                    var sb = bones[_swordBone];
                    SwordPos = transform.position + new Vector3(
                        (sb.WorldX - root.WorldX) * _scale * _faceSign,
                        (sb.WorldY - root.WorldY - _footDelta) * _scale, 0f);
                    // Spine 骨骼角是骨架空间；骨架整体在水平方向被 _faceSign 镜像过，
                    // 所以方向 (cosθ,sinθ) → 画面 (cosθ*faceSign, sinθ)，角取 atan2 还原。
                    float th = sb.WorldRotationX * Mathf.Deg2Rad;
                    SwordAngle = Mathf.Atan2(Mathf.Sin(th), Mathf.Cos(th) * _faceSign) * Mathf.Rad2Deg;
                    SwordLength = 0f;
                    if (swordRegion != null)
                    {
                        // 使用与角色网格完全一致的附件顶点，包含附件自身旋转/偏移/缩放。
                        swordRegion.ComputeWorldVertices(sb, _swordVertices, 0);
                        var a = new Vector2(_swordVertices[0], _swordVertices[1]);
                        var b = new Vector2(_swordVertices[2], _swordVertices[3]);
                        var c = new Vector2(_swordVertices[4], _swordVertices[5]);
                        var d = new Vector2(_swordVertices[6], _swordVertices[7]);
                        Vector2 end0, end1;
                        if ((b - a).sqrMagnitude > (c - b).sqrMagnitude)
                        { end0 = (a + d) * 0.5f; end1 = (b + c) * 0.5f; }
                        else
                        { end0 = (a + b) * 0.5f; end1 = (c + d) * 0.5f; }
                        var hand = new Vector2(sb.WorldX, sb.WorldY);
                        if ((end1 - hand).sqrMagnitude < (end0 - hand).sqrMagnitude)
                        { var temp = end0; end0 = end1; end1 = temp; }
                        var axis = new Vector2((end1.x - end0.x) * _faceSign, end1.y - end0.y);
                        SwordLength = axis.magnitude * _scale;
                        var center = Vector2.Lerp(end0, end1, 0.62f);
                        SwordPos = transform.position + new Vector3(
                            (center.x - root.WorldX) * _scale * _faceSign,
                            (center.y - root.WorldY - _footDelta) * _scale, 0f);
                        SwordAngle = Mathf.Atan2(axis.y, axis.x) * Mathf.Rad2Deg;
                    }
                    var swordMesh = swordSlot != null ? swordSlot.Attachment as Spine.MeshAttachment : null;
                    if (swordMesh != null && swordMesh.WorldVerticesLength >= 4)
                    {
                        int count = swordMesh.WorldVerticesLength;
                        if (_swordMeshVertices.Length < count) _swordMeshVertices = new float[count];
                        swordMesh.ComputeWorldVertices(swordSlot, _swordMeshVertices);
                        // 固定材质坐标上的剑尖/护手，不用PCA和骨骼距离猜测端点。
                        // 原始剑图上端为剑尖，约72%高度为刃根；UV在变形中保持不变。
                        Vector2 end0 = SwordUvPoint(swordMesh, 0.5f, 0.72f);
                        Vector2 end1 = SwordUvPoint(swordMesh, 0.5f, 0.04f);
                        SwordBase = SwordWorld(end0, root);
                        SwordTip = SwordWorld(end1, root);
                        SwordPos = Vector3.Lerp(SwordBase, SwordTip, 0.5f);
                        Vector3 direction = SwordTip - SwordBase;
                        SwordLength = direction.magnitude;
                        SwordAngle = Mathf.Atan2(direction.y, direction.x) * Mathf.Rad2Deg;
                        // Same-vertex extent as the drawn mesh, so the ground footprint
                        // can be sized to the real greatsword instead of the UV line.
                        float spanLo = float.MaxValue, spanHi = float.MinValue;
                        for (int k = 0; k + 1 < count; k += 2)
                        {
                            float wx = (_swordMeshVertices[k] - root.WorldX) * _scale * _faceSign + transform.position.x;
                            if (wx < spanLo) spanLo = wx;
                            if (wx > spanHi) spanHi = wx;
                        }
                        SwordSpanLo = spanLo;
                        SwordSpanHi = spanHi;
                    }
                    // 可见剑骨存在但附件几何不支持时退回骨骼，不令整刀透明。
                    if (SwordLength <= 0.01f) SwordLength = 600f * _scale;
                    SwordValid = true;
                    string kind = swordSlot.Attachment.GetType().Name;
                    if (_loggedSwordType != kind)
                    {
                        _loggedSwordType = kind;
                        ModLog.Info("Sword geometry type=" + kind + " source=" + SwordSource + " length=" + SwordLength);
                    }
                }
                else
                {
                    SwordValid = false;
                }
            }
            catch (Exception e)
            {
                if (!_swordErrorLogged) { ModLog.Warn("Sword geometry failed: " + e); _swordErrorLogged = true; }
                SwordValid = _swordBone >= 0;
                if (SwordLength <= 0.01f) SwordLength = 600f * _scale;
            }
        }

        void RebuildMesh()
        {
            _verts.Clear(); _uvs.Clear(); _cols.Clear(); _tris.Clear();
            var root = _skeleton.Bones.Items[0];
            float rx = root.WorldX, ry = root.WorldY + _footDelta;
            float s = _scale;

            var order = _skeleton.DrawOrder.Items;
            for (int i = 0; i < _skeleton.DrawOrder.Count; i++)
            {
                var slot = order[i];
                var att = slot.Attachment;
                if (att == null) continue;
                float alpha = slot.A * _bodyAlpha;
                if (alpha <= 0.004f) continue;
                // 中性压低身体亮度10%，不改透明度和原动画淡入淡出。
                const float bodyBrightness = 0.90f;
                var col = new Color32((byte)(Mathf.Clamp01(slot.R * bodyBrightness) * 255f),
                                      (byte)(Mathf.Clamp01(slot.G * bodyBrightness) * 255f),
                                      (byte)(Mathf.Clamp01(slot.B * bodyBrightness) * 255f),
                                      (byte)(Mathf.Clamp01(alpha) * 255f));

                var region = att as Spine.RegionAttachment;
                if (region != null)
                {
                    region.ComputeWorldVertices(slot.Bone, _wv, 0);
                    var uvs = region.UVs;
                    int b = _verts.Count;
                    for (int k = 0; k < 4; k++)
                    {
                        _verts.Add(new Vector3((_wv[k * 2] - rx) * s * _faceSign, (_wv[k * 2 + 1] - ry) * s, 0f));
                        _uvs.Add(new Vector2(uvs[k * 2], 1f - uvs[k * 2 + 1]));
                        _cols.Add(col);
                    }
                    if (_faceSign >= 0f)
                    {
                        _tris.Add(b); _tris.Add(b + 1); _tris.Add(b + 2);
                        _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 3);
                    }
                    else
                    {
                        _tris.Add(b); _tris.Add(b + 2); _tris.Add(b + 1);
                        _tris.Add(b); _tris.Add(b + 3); _tris.Add(b + 2);
                    }
                }
                else
                {
                    var mesh = att as Spine.MeshAttachment;
                    if (mesh == null) continue;
                    int vn = mesh.WorldVerticesLength / 2;
                    if (_wv.Length < vn * 2) _wv = new float[vn * 2];
                    mesh.ComputeWorldVertices(slot, _wv);
                    var uvs = mesh.UVs;
                    int b = _verts.Count;
                    for (int k = 0; k < vn; k++)
                    {
                        _verts.Add(new Vector3((_wv[k * 2] - rx) * s * _faceSign, (_wv[k * 2 + 1] - ry) * s, 0f));
                        _uvs.Add(new Vector2(uvs[k * 2], 1f - uvs[k * 2 + 1]));
                        _cols.Add(col);
                    }
                    var t = mesh.Triangles;
                    if (_faceSign >= 0f)
                        for (int k = 0; k < t.Length; k++) _tris.Add(b + t[k]);
                    else
                        for (int k = 0; k + 2 < t.Length; k += 3)
                        {
                            _tris.Add(b + t[k]); _tris.Add(b + t[k + 2]); _tris.Add(b + t[k + 1]);
                        }
                }
            }

            _mesh.Clear();
            _mesh.SetVertices(_verts);
            _mesh.SetUVs(0, _uvs);
            _mesh.SetColors(_cols);
            _mesh.SetTriangles(_tris, 0);
            _mesh.RecalculateBounds();
        }
    }
}
