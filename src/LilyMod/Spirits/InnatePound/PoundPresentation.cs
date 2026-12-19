using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Rendering;

namespace LilyMod
{
    internal readonly struct PoundFxBurst
    {
        internal readonly float Time;
        internal readonly int Count;
        internal PoundFxBurst(float time, int count) { Time = time; Count = count; }
    }

    internal readonly struct PoundFxCue
    {
        internal readonly float Time;
        internal readonly string Sound;
        internal readonly PoundFxLayer[] Layers;
        internal readonly Vector3 Offset;
        internal readonly Vector2 Scale;
        internal readonly bool Flip, Above;
        internal PoundFxCue(float time, string sound) : this() { Time = time; Sound = sound; }
        internal PoundFxCue(float time, PoundFxLayer[] layers, Vector3 offset, Vector2 scale, bool flip, bool above) : this()
        { Time = time; Layers = layers; Offset = offset; Scale = scale; Flip = flip; Above = above; }
    }

    internal sealed class PoundFxLayer
    {
        internal string Texture;
        internal float Duration, Delay, Rate;
        internal int Loops, Columns, Rows, SphereAxes;
        internal bool Local, Additive, Emissive, VelocityAligned, IsMesh, SphereSurface, SphereMoves, GrayIntensity, ClipToFloor;
        internal PoundSourceMesh SourceMesh;
        internal Vector2 Pivot, SpeedScale, SpeedClamp;
        internal Vector3 Origin, Acceleration;
        internal PoundFxBurst[] Bursts = Array.Empty<PoundFxBurst>();
        internal FxCurve Life, Size, Velocity, Location, Color, Alpha, GpuColor, GpuAlpha, SizeOverLife,
            Rotation, RotationRate, Drag, SubImage, SphereRadius, SphereCenter, SphereVelocity, OrbitOffset, OrbitRotation, OrbitRate;
    }

    // Source data describes UE sprites and some 3D meshes; retain the first LOD's
    // clocks and curves while projecting the XY screen plane in the HK renderer.
    [DefaultExecutionOrder(100)]
    internal sealed class PoundPresentation : MonoBehaviour
    {
        static readonly string SkinPath = Path.Combine(Path.GetDirectoryName(typeof(PoundPresentation).Assembly.Location), "skin");
        readonly Dictionary<string, Material> _materials = new Dictionary<string, Material>();
        readonly HashSet<Texture2D> _looseTextures = new HashSet<Texture2D>();
        bool _lightAcquired, _lightAttempted;
        readonly Dictionary<string, AudioClip> _audio = new Dictionary<string, AudioClip>();
        readonly List<AudioSource> _voices = new List<AudioSource>();
        readonly List<LayerRun> _runs = new List<LayerRun>();
        readonly List<LayerRun> _follow = new List<LayerRun>();
        MeshRenderer _sorting;
        float _face, _units;
        int _level, _nextCue;
        bool _active, _descending, _paused;

        internal static PoundPresentation Create(GameObject owner) => owner.AddComponent<PoundPresentation>();

        internal void Begin(float face, MeshRenderer source, float effectUnitsPerSourceUnit)
        {
            End();
            _sorting = source;
            _face = face < 0 ? -1 : 1;
            _units = effectUnitsPerSourceUnit;
            _level = 1;
            _nextCue = 0;
            _active = true;
            // Prepare once during the wind-up instead of handing the first ground frame I/O.
            Warm(PoundFxData.Fall); Warm(PoundFxData.Charge2); Warm(PoundFxData.Charge3);
            foreach (var level in PoundFxData.Landing)
                foreach (var cue in level)
                    if (cue.Sound == null) Warm(cue.Layers);
                    else LoadAudio(cue.Sound);
        }

        internal void Fall(Vector3 feet, int level)
        {
            if (!_active) return;
            double now = Time.timeAsDouble;
            if (!_descending)
            {
                _descending = true;
                Add(PoundFxData.Fall, now, feet, Vector2.one, _face, false, true);
            }
            foreach (var run in _follow) run.Anchor = feet;
            while (_level < Mathf.Clamp(level, 1, 3))
            {
                var layers = ++_level == 2 ? PoundFxData.Charge2 : PoundFxData.Charge3;
                Add(layers, now, feet, Vector2.one, _face, true, true);
            }
        }

        internal void Land(Vector3 feet, float age, int level) => Land(feet, age, level, feet.y);

        internal void Land(Vector3 feet, float age, int level, float floorY)
        {
            if (!_active) return;
            foreach (var run in _runs) run.ClipAtFloor(floorY);
            DetachFollow();
            var cues = PoundFxData.Landing[Mathf.Clamp(level, 1, 3) - 1];
            double now = Time.timeAsDouble;
            while (_nextCue < cues.Length && cues[_nextCue].Time <= age)
            {
                var cue = cues[_nextCue++];
                float elapsed = age - cue.Time;
                if (cue.Sound != null) Play(cue.Sound, elapsed);
                else
                {
                    var anchor = feet + new Vector3(cue.Offset.x * _face, cue.Offset.z, 0) * _units;
                    Add(cue.Layers, now - elapsed, anchor, cue.Scale, cue.Flip ? -_face : _face, cue.Above, false, floorY);
                }
            }
        }

        // Stops the sustained fall emitter; detached particles and sounds have their own lifetime.
        internal void End() { _active = false; DetachFollow(); }

        // Cancel the visual on damage, scene change, or disable.
        internal void Clear()
        {
            End();
            foreach (var run in _runs) run.Dispose();
            _runs.Clear();
            foreach (var voice in _voices) if (voice != null) voice.Stop();
        }

        void DetachFollow()
        {
            if (!_descending) return;
            foreach (var run in _follow) run.Stop();
            _follow.Clear();
            _descending = false;
        }

        void Add(PoundFxLayer[] layers, double start, Vector3 anchor, Vector2 scale, float face, bool above, bool follow) =>
            Add(layers, start, anchor, scale, face, above, follow, float.NaN);

        void Add(PoundFxLayer[] layers, double start, Vector3 anchor, Vector2 scale, float face, bool above, bool follow, float floorY)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                var layer = layers[i];
                var material = LoadMaterial(layer);
                if (material == null) continue;
                var run = new LayerRun(transform, _sorting, layer, material, start, anchor, scale * _units, face, above, i, floorY);
                _runs.Add(run);
                if (follow) _follow.Add(run);
            }
        }

        void LateUpdate()
        {
            double now = Time.timeAsDouble;
            for (int i = _runs.Count - 1; i >= 0; --i)
            {
                var run = _runs[i];
                if (run.Step(now)) continue;
                run.Dispose();
                _follow.Remove(run);
                _runs.RemoveAt(i);
            }
            bool paused = Time.timeScale <= 0f;
            if (paused == _paused) return;
            _paused = paused;
            foreach (var voice in _voices)
                if (paused) voice.Pause(); else voice.UnPause();
        }

        void Warm(PoundFxLayer[] layers) { foreach (var layer in layers) LoadMaterial(layer); }

        Material LoadMaterial(PoundFxLayer layer)
        {
            bool light = PoundImpactLight.Uses(layer);
            string key = layer.Texture + (layer.Additive ? "_add" : "") + (light ? "_light" : "");
            if (_materials.TryGetValue(key, out var material)) return material;
            if (light)
            {
                if (!_lightAttempted) { _lightAttempted = true; _lightAcquired = PoundImpactLight.Acquire(); }
                if (_lightAcquired && PoundImpactLight.TryCreate(layer, out material))
                {
                    _materials.Add(key, material);
                    return material;
                }
            }
            Texture2D texture = null;
            try
            {
                var shader = layer.Additive ? Shader.Find("Legacy Shaders/Particles/Additive") ?? Shader.Find("Mobile/Particles/Additive") : null;
                if (shader == null) shader = Shader.Find("Sprites/Default");
                if (shader == null) throw new InvalidOperationException("particle shader unavailable");
                texture = new Texture2D(2, 2, TextureFormat.RGBA32, false) { name = key, wrapMode = TextureWrapMode.Clamp };
                if (!LilyActor.LoadPngStatic(texture, File.ReadAllBytes(Path.Combine(SkinPath, "fx", "gerrod_pound_" + layer.Texture + ".png"))))
                    throw new InvalidDataException("invalid particle texture");
                material = new Material(shader) { mainTexture = texture };
                if (layer.Additive && material.HasProperty("_TintColor")) material.SetColor("_TintColor", new Color(.5f,.5f,.5f,.5f));
                _looseTextures.Add(texture);
                if (light) ModLog.Warn("Gerrod pound light fallback: " + layer.Texture + " -> " + shader.name);
            }
            catch (Exception e)
            {
                if (texture != null) Destroy(texture);
                ModLog.Warn("Gerrod pound FX " + key + ": " + e.Message);
            }
            _materials.Add(key, material);
            return material;
        }

        AudioClip LoadAudio(string path)
        {
            if (_audio.TryGetValue(path, out var clip)) return clip;
            try
            {
                using (var reader = new BinaryReader(File.OpenRead(Path.Combine(SkinPath, "audio", path))))
                {
                    if (reader.ReadUInt32() != 0x46464952) throw new InvalidDataException("missing RIFF");
                    reader.ReadUInt32();
                    if (reader.ReadUInt32() != 0x45564157) throw new InvalidDataException("missing WAVE");
                    int channels = 0, rate = 0, bits = 0, format = 0;
                    byte[] bytes = null;
                    while (reader.BaseStream.Position + 8 <= reader.BaseStream.Length)
                    {
                        uint id = reader.ReadUInt32(); int count = reader.ReadInt32();
                        long rest = reader.BaseStream.Length - reader.BaseStream.Position;
                        if (count < 0 || count > rest) throw new InvalidDataException("truncated WAV chunk");
                        long end = reader.BaseStream.Position + count + (count & 1);
                        if (id == 0x20746d66 && count >= 16)
                        {
                            format = reader.ReadUInt16(); channels = reader.ReadUInt16(); rate = reader.ReadInt32();
                            reader.ReadUInt32(); reader.ReadUInt16(); bits = reader.ReadUInt16();
                        }
                        if (id == 0x61746164) bytes = reader.ReadBytes(count);
                        reader.BaseStream.Position = end;
                    }
                    if (format != 1 || bits != 16 || channels < 1 || rate < 1 || bytes == null || bytes.Length == 0 || bytes.Length % (channels * 2) != 0)
                        throw new InvalidDataException("unsupported WAV format");
                    var values = new float[bytes.Length / 2];
                    for (int i = 0; i < values.Length; ++i) values[i] = unchecked((short)(bytes[i*2] | bytes[i*2+1] << 8)) / 32768f;
                    clip = AudioClip.Create(path, values.Length / channels, channels, rate, false);
                    var setter = typeof(AudioClip).GetMethod("SetData", new[] { typeof(float[]), typeof(int) });
                    if (setter == null || !(bool)setter.Invoke(clip, new object[] { values, 0 })) throw new InvalidOperationException("SetData failed");
                }
            }
            catch (Exception e)
            {
                if (clip != null) Destroy(clip);
                clip = null;
                ModLog.Warn("Gerrod pound audio " + path + ": " + e.Message);
            }
            _audio.Add(path, clip);
            return clip;
        }

        void Play(string path, float elapsed)
        {
            var clip = LoadAudio(path);
            if (clip == null || elapsed >= clip.length) return;
            AudioSource voice = null;
            foreach (var candidate in _voices)
                if (!candidate.isPlaying && !_paused) { voice = candidate; break; }
            if (voice == null)
            {
                voice = gameObject.AddComponent<AudioSource>();
                voice.playOnAwake = false; voice.spatialBlend = 0f; voice.volume = .65f;
                _voices.Add(voice);
            }
            voice.clip = clip;
            voice.timeSamples = Mathf.Clamp(Mathf.FloorToInt(elapsed * clip.frequency), 0, clip.samples - 1);
            voice.Play();
            if (_paused) voice.Pause();
        }

        void OnDisable() => Clear();
        void OnDestroy()
        {
            Clear();
            foreach (var material in _materials.Values)
                if (material != null) Destroy(material);
            foreach (var texture in _looseTextures) if (texture != null) Destroy(texture);
            if (_lightAcquired) { _lightAcquired = false; PoundImpactLight.Release(); }
            foreach (var sound in _audio.Values) if (sound != null) Destroy(sound);
            foreach (var voice in _voices) if (voice != null) Destroy(voice);
        }

        sealed class LayerRun
        {
            struct Particle
            {
                internal Vector3 Anchor, Position, Velocity, OrbitOffset, OrbitRotation, OrbitRate;
                internal float Birth, Life, Drag, Angle, Spin, Random;
                internal Vector2 Size;
                internal Vector3 NativeSize, SourceRotation, SourceRotationRate;
            }

            const int MaxParticles = 512;
            readonly List<Particle> _particles = new List<Particle>();
            readonly List<Vector3> _verts = new List<Vector3>();
            readonly List<Vector2> _uv = new List<Vector2>();
            readonly List<Color> _colors = new List<Color>();
            readonly List<int> _indices = new List<int>();
            readonly PoundFxLayer _spec;
            readonly bool _usesImpactLight;
            readonly PoundSourceMesh _sourceMesh;
            readonly PoundMeshData _sourceMeshData;
            readonly Mesh _mesh;
            readonly ClipVertex[] _clipA = new ClipVertex[3];
            readonly ClipVertex[] _clipB = new ClipVertex[4];
            float _floorY;
            readonly MeshRenderer _renderer;
            readonly double _start;
            readonly float _face, _duration, _end, _zOffset;
            readonly Vector2 _scale;
            readonly int _textureWidth, _textureHeight;
            readonly System.Random _random;
            int _rateIndex = 1, _burstIndex, _cycle;
            float _priorAge;
            Vector3 _priorAnchor;
            bool _stopped;
            internal Vector3 Anchor;

            internal LayerRun(Transform owner, MeshRenderer sort, PoundFxLayer spec, Material material, double start,
                Vector3 anchor, Vector2 scale, float face, bool above, int index, float floorY)
            {
                _usesImpactLight = material.HasProperty("_Body");
                _start = start; _spec = spec; Anchor = _priorAnchor = anchor; _scale = scale; _face = face;
                _sourceMesh = spec.SourceMesh != PoundSourceMesh.None ? spec.SourceMesh :
                    spec.Texture == "t_e5070_01" ? PoundSourceMesh.Helix :
                    spec.Texture == "t_impact02" ? PoundSourceMesh.ImpactPlane : PoundSourceMesh.None;
                _sourceMeshData = PoundMeshData.Get(_sourceMesh);
                _floorY = floorY;
                _duration = Mathf.Max(.001f, spec.Duration);
                _end = spec.Loops <= 0 ? float.PositiveInfinity : spec.Delay + _duration * spec.Loops;
                _zOffset = (above ? -.002f : .003f) - index * .00004f;
                _textureWidth = material.mainTexture.width; _textureHeight = material.mainTexture.height;
                _random = new System.Random(unchecked((int)(start * 1000000) ^ index * 4111 ^ spec.Texture.GetHashCode()));
                var node = new GameObject("GerrodFX " + spec.Texture) { layer = owner.gameObject.layer };
                node.transform.SetParent(owner, false);
                _mesh = new Mesh { name = node.name, indexFormat = IndexFormat.UInt32 };
                _mesh.MarkDynamic();
                node.AddComponent<MeshFilter>().sharedMesh = _mesh;
                _renderer = node.AddComponent<MeshRenderer>();
                _renderer.shadowCastingMode = ShadowCastingMode.Off; _renderer.receiveShadows = false;
                _renderer.lightProbeUsage = LightProbeUsage.Off; _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
                _renderer.sharedMaterial = material;
                if (sort != null) { _renderer.sortingLayerID = sort.sortingLayerID; _renderer.sortingOrder = sort.sortingOrder; }
                _renderer.enabled = false;
            }

            internal void Stop() { _stopped = true; }
            internal void ClipAtFloor(float floorY)
            {
                if (_sourceMeshData != null || _spec.ClipToFloor) _floorY = floorY;
            }
            internal void Dispose()
            {
                if (_renderer != null) { _renderer.enabled = false; Destroy(_renderer.gameObject); }
                if (_mesh != null) Destroy(_mesh);
            }

            internal bool Step(double now)
            {
                float age = (float)Math.Max(0, now - _start);
                if (!_stopped)
                {
                    float cutoff = Mathf.Min(age, _end);
                    if (_spec.Rate > 0)
                    {
                        float birth = _spec.Delay + _rateIndex / _spec.Rate;
                        for (int n = 0; birth <= cutoff + .000001f && n < MaxParticles; n++)
                        {
                            Birth(birth, age); birth = _spec.Delay + ++_rateIndex / _spec.Rate;
                        }
                    }
                    if (_spec.Bursts.Length > 0)
                    {
                        while (_spec.Loops <= 0 || _cycle < _spec.Loops)
                        {
                            var burst = _spec.Bursts[_burstIndex];
                            float birth = _spec.Delay + (_cycle + burst.Time) * _duration;
                            if (birth > cutoff + .000001f) break;
                            for (int i = 0; i < burst.Count; ++i) Birth(birth, age);
                            if (++_burstIndex == _spec.Bursts.Length) { _burstIndex = 0; ++_cycle; }
                        }
                    }
                    if (age >= _end) _stopped = true;
                }
                _priorAge = age; _priorAnchor = Anchor;
                _verts.Clear(); _uv.Clear(); _indices.Clear(); _colors.Clear();
                var matrix = _renderer.transform.worldToLocalMatrix;
                for (int i = 0; i < _particles.Count;)
                {
                    var p = _particles[i]; float elapsed = Mathf.Max(0, age - p.Birth);
                    if (elapsed >= p.Life) { _particles.RemoveAt(i); continue; }
                    Draw(p, elapsed, matrix);
                    ++i;
                }
                _renderer.enabled = _verts.Count != 0;
                if (_renderer.enabled)
                {
                    _mesh.Clear(false);
                    _mesh.SetVertices(_verts); _mesh.SetUVs(0, _uv); _mesh.SetColors(_colors);
                    _mesh.SetTriangles(_indices, 0, true);
                }
                return !_stopped || _particles.Count != 0;
            }

            float Rand() => (float)_random.NextDouble();
            Vector3 RandomVector(FxCurve c, float t, Vector3 fallback) => c == null ? fallback :
                new Vector3(c.At(t, Rand(), 0), c.At(t, Rand(), 1), c.At(t, Rand(), 2));
            static float Sample(FxCurve c, float t, float fallback, float r = .5f, int axis = 0) => c?.At(t, r, axis) ?? fallback;

            void Birth(float birth, float age)
            {
                if (_particles.Count >= MaxParticles) return;
                float et = Mathf.Repeat(Mathf.Max(0, birth - _spec.Delay), _duration), r = Rand();
                float life = Sample(_spec.Life, et, 1, Rand());
                if (life <= age - birth) return;
                Vector3 loc = _spec.Origin + RandomVector(_spec.Location, et, Vector3.zero);
                Vector3 vel = RandomVector(_spec.Velocity, et, Vector3.zero);
                if (_spec.SphereRadius != null)
                {
                    Vector3 direction;
                    do
                    {
                        direction = new Vector3(2 * Rand() - 1, 2 * Rand() - 1, 2 * Rand() - 1);
                        for (int j = 0; j < 3; j++)
                            if ((_spec.SphereAxes & (1 << (j * 2 + (direction[j] < 0 ? 1 : 0)))) == 0) direction[j] = 0;
                    } while (direction.sqrMagnitude > 1);
                    if (_spec.SphereSurface) direction.Normalize();
                    var sphere = direction * Sample(_spec.SphereRadius, et, 0, Rand());
                    loc += sphere + RandomVector(_spec.SphereCenter, et, Vector3.zero);
                    if (_spec.SphereMoves) vel += sphere * Sample(_spec.SphereVelocity, et, 1, Rand());
                }
                var size = RandomVector(_spec.Size, et, Vector3.one);
                bool sourceMesh = _sourceMeshData != null;
                float modelScale = _spec.IsMesh && !sourceMesh ? 100f : 1f;
                int rotAxis = _spec.IsMesh ? 1 : 0;
                var p = new Particle
                {
                    Birth = birth, Life = life, Random = r, Position = loc, Velocity = vel,
                    Drag = Mathf.Max(0, Sample(_spec.Drag, et, 0, Rand())),
                    Angle = Sample(_spec.Rotation, et, 0, Rand(), rotAxis), Spin = Sample(_spec.RotationRate, et, 0, Rand(), rotAxis),
                    Anchor = Vector3.Lerp(_priorAnchor, Anchor, age > _priorAge ? (birth - _priorAge) / (age - _priorAge) : 1f),
                    Size = new Vector2(size.x, _spec.IsMesh ? size.z : size.y) * modelScale,
                    NativeSize = sourceMesh ? size : Vector3.one,
                    SourceRotation = sourceMesh ? RandomVector(_spec.Rotation, et, Vector3.zero) : Vector3.zero,
                    SourceRotationRate = sourceMesh ? RandomVector(_spec.RotationRate, et, Vector3.zero) : Vector3.zero,
                    OrbitOffset = RandomVector(_spec.OrbitOffset, et, Vector3.zero),
                    OrbitRotation = RandomVector(_spec.OrbitRotation, et, Vector3.zero),
                    OrbitRate = RandomVector(_spec.OrbitRate, et, Vector3.zero),
                };
                _particles.Add(p);
            }

            struct ClipVertex
            {
                internal Vector3 Position;
                internal Vector2 Uv;
                internal ClipVertex(Vector3 position, Vector2 uv) { Position = position; Uv = uv; }
            }

            void DrawSourceMesh(Particle p, float age, Vector3 position, Matrix4x4 matrix, Vector3 rgb, float alpha)
            {
                var multiply = _spec.SizeOverLife?.V(age / p.Life, p.Random) ?? Vector3.one;
                var size = Vector3.Scale(p.NativeSize, multiply);
                var sourceRotation = Quaternion.Euler((p.SourceRotation + p.SourceRotationRate * age) * 360f);
                var particleCenter = (_spec.Local ? Anchor : p.Anchor) + NativeToWorld(position, _scale, _face, _zOffset);
                var vertices = _sourceMeshData.Positions;
                var uvs = _sourceMeshData.Uv;
                var triangles = _sourceMeshData.Triangles;
                var color = new Color(Mathf.Max(0, rgb.x), Mathf.Max(0, rgb.y), Mathf.Max(0, rgb.z), alpha);
                bool clipFloor = _spec.ClipToFloor && !float.IsNaN(_floorY);
                float floor = _floorY + .0005f;

                for (int i = 0; i < triangles.Length; i += 3)
                {
                    var a = vertices[triangles[i]];
                    var b = vertices[triangles[i + 1]];
                    var c = vertices[triangles[i + 2]];
                    _clipA[0] = new ClipVertex(SourceVertexWorld(a, sourceRotation, size, particleCenter),
                        new Vector2(uvs[triangles[i]].x, 1f - uvs[triangles[i]].y));
                    _clipA[1] = new ClipVertex(SourceVertexWorld(b, sourceRotation, size, particleCenter),
                        new Vector2(uvs[triangles[i + 1]].x, 1f - uvs[triangles[i + 1]].y));
                    _clipA[2] = new ClipVertex(SourceVertexWorld(c, sourceRotation, size, particleCenter),
                        new Vector2(uvs[triangles[i + 2]].x, 1f - uvs[triangles[i + 2]].y));
                    AddClippedTriangle(color, clipFloor, floor, matrix);
                }
            }

            // The source mesh is three-dimensional, but HK sorts the action on a
            // 2D plane. Keep the projected silhouette (UE X/Z) at the cue's depth;
            // native Y can be metres thick and otherwise cuts through scene art.
            Vector3 NativeToWorld(Vector3 uePosition, Vector2 scale, float face, float zOffset) =>
                new Vector3(uePosition.x * scale.x * face, uePosition.z * scale.y, zOffset);

            Vector3 SourceVertexWorld(Vector3 vertex, Quaternion rotation, Vector3 size, Vector3 center) =>
                center + NativeToWorld(rotation * Vector3.Scale(vertex, size), _scale, _face, 0);

            Vector3 SpriteVertexWorld(Vector3 center, float x, float y, float width, float height, float cosine, float sine) =>
                center + new Vector3(_face * (x * width * cosine - y * height * sine),
                    x * width * sine + y * height * cosine, 0f);

            void AddClippedTriangle(ClipVertex a, ClipVertex b, ClipVertex c, Color color, bool clipFloor, float floor, Matrix4x4 matrix)
            {
                _clipA[0] = a; _clipA[1] = b; _clipA[2] = c;
                AddClippedTriangle(color, clipFloor, floor, matrix);
            }

            void AddClippedTriangle(Color color, bool clipFloor, float floor, Matrix4x4 matrix)
            {
                var input = _clipA;
                var output = _clipB;
                int count = 3;
                if (clipFloor)
                {
                    int written = 0;
                    ClipVertex previous = input[count - 1];
                    bool previousInside = previous.Position.y >= floor;
                    for (int i = 0; i < count; ++i)
                    {
                        ClipVertex current = input[i];
                        bool currentInside = current.Position.y >= floor;
                        if (currentInside != previousInside)
                        {
                            float t = Mathf.Clamp01((floor - previous.Position.y) / (current.Position.y - previous.Position.y));
                            output[written++] = new ClipVertex(Vector3.LerpUnclamped(previous.Position, current.Position, t),
                                Vector2.LerpUnclamped(previous.Uv, current.Uv, t));
                        }
                        if (currentInside) output[written++] = current;
                        previous = current;
                        previousInside = currentInside;
                    }
                    if (written < 3) return;
                    count = written;
                    input = output;
                }

                int baseIndex = _verts.Count;
                for (int i = 0; i < count; ++i)
                {
                    _verts.Add(matrix.MultiplyPoint3x4(input[i].Position));
                    _uv.Add(input[i].Uv);
                    _colors.Add(color);
                }
                for (int i = 1; i + 1 < count; ++i)
                {
                    _indices.Add(baseIndex);
                    if (_face >= 0f) { _indices.Add(baseIndex + i + 1); _indices.Add(baseIndex + i); }
                    else { _indices.Add(baseIndex + i); _indices.Add(baseIndex + i + 1); }
                }
            }

            void Draw(Particle p, float age, Matrix4x4 matrix)
            {
                float t = age / p.Life;
                float alpha = Mathf.Clamp01(Sample(_spec.GpuAlpha ?? _spec.Alpha, t, 1, p.Random));
                if (alpha < .003f) return;
                var rgb = (_spec.GpuColor ?? _spec.Color)?.V(t, p.Random) ?? Vector3.one;
                // The local glow shader draws a soft halo from the same source mask as the core.
                // Give it bounded highlight headroom; keep the legacy display fit on other layers.
                if (_spec.GrayIntensity) rgb.y = rgb.z = rgb.x;
                float peak = Mathf.Max(rgb.x, Mathf.Max(rgb.y, rgb.z));
                if (_usesImpactLight)
                {
                    if (peak > 1f) rgb *= (1f + Mathf.Min(1.25f, .23f * Mathf.Log(peak))) / peak;
                }
                else
                {
                    if (_spec.Emissive && peak < 1f) alpha *= Mathf.Clamp01(peak);
                    rgb /= Mathf.Max(1f, peak);
                }
                float k = p.Drag, damp = k < .001f ? 1f : Mathf.Exp(-k * age);
                float travel = k < .001f ? age : (1f - damp) / k;
                float gravity = k < .001f ? .5f * age * age : (age - travel) / k;
                Vector3 pos = p.Position + travel * p.Velocity + gravity * _spec.Acceleration;
                Vector3 velocity = damp * p.Velocity + travel * _spec.Acceleration;
                if (_spec.OrbitOffset != null) pos += Quaternion.Euler((p.OrbitRotation + p.OrbitRate * age) * 360f) * p.OrbitOffset;
                if (_sourceMeshData != null)
                {
                    DrawSourceMesh(p, age, pos, matrix, rgb, alpha);
                    return;
                }
                var mul = _spec.SizeOverLife?.V(t, p.Random) ?? Vector3.one;
                float w = p.Size.x * mul.x * _scale.x;
                float h = p.Size.y * (_spec.IsMesh ? mul.z : mul.y) * _scale.y;
                if (_spec.SpeedClamp.x > 0 && _spec.SpeedClamp.y > 0)
                {
                    float speed = velocity.magnitude;
                    w *= Mathf.Min(_spec.SpeedClamp.x, speed * _spec.SpeedScale.x);
                    h *= Mathf.Min(_spec.SpeedClamp.y, speed * _spec.SpeedScale.y);
                }
                if (w < .0001f || h < .0001f) return;
                float angle = (p.Angle + p.Spin * age) * 2f * Mathf.PI;
                if (_spec.VelocityAligned && (velocity.x * velocity.x + velocity.z * velocity.z) > .0001f)
                    angle += Mathf.Atan2(velocity.z, velocity.x) - Mathf.PI * .5f;
                float cosine = Mathf.Cos(angle), sine = Mathf.Sin(angle);
                var center = (_spec.Local ? Anchor : p.Anchor) + new Vector3(pos.x * _scale.x * _face, pos.z * _scale.y, _zOffset);
                int cols = _spec.Columns, rows = _spec.Rows;
                int frame = Mathf.Clamp(Mathf.FloorToInt(Sample(_spec.SubImage,t,0,p.Random)), 0, cols * rows - 1);
                float u0 = frame % cols / (float)cols + (cols > 1 ? .5f/_textureWidth : 0f);
                float u1 = (frame % cols + 1) / (float)cols - (cols > 1 ? .5f/_textureWidth : 0f);
                float v0 = 1f - (frame / cols + 1) / (float)rows + (rows > 1 ? .5f/_textureHeight : 0f);
                float v1 = 1f - frame / cols / (float)rows - (rows > 1 ? .5f/_textureHeight : 0f);
                var uv0 = new Vector2(u0, v0); var uv1 = new Vector2(u1, v0);
                var uv2 = new Vector2(u1, v1); var uv3 = new Vector2(u0, v1);
                var tint = new Color(Mathf.Max(0, rgb.x), Mathf.Max(0, rgb.y), Mathf.Max(0, rgb.z), alpha);
                bool clipFloor = _spec.ClipToFloor && !float.IsNaN(_floorY);
                if (clipFloor)
                {
                    float floor = _floorY + .0005f;
                    AddClippedTriangle(new ClipVertex(SpriteVertexWorld(center, -.5f - _spec.Pivot.x, -.5f - _spec.Pivot.y, w, h, cosine, sine), uv0),
                        new ClipVertex(SpriteVertexWorld(center, .5f - _spec.Pivot.x, -.5f - _spec.Pivot.y, w, h, cosine, sine), uv1),
                        new ClipVertex(SpriteVertexWorld(center, .5f - _spec.Pivot.x, .5f - _spec.Pivot.y, w, h, cosine, sine), uv2), tint, true, floor, matrix);
                    AddClippedTriangle(new ClipVertex(SpriteVertexWorld(center, -.5f - _spec.Pivot.x, -.5f - _spec.Pivot.y, w, h, cosine, sine), uv0),
                        new ClipVertex(SpriteVertexWorld(center, .5f - _spec.Pivot.x, .5f - _spec.Pivot.y, w, h, cosine, sine), uv2),
                        new ClipVertex(SpriteVertexWorld(center, -.5f - _spec.Pivot.x, .5f - _spec.Pivot.y, w, h, cosine, sine), uv3), tint, true, floor, matrix);
                    return;
                }
                int baseIndex = _verts.Count;
                for (int i = 0; i < 4; ++i)
                {
                    float x = (i == 0 || i == 3 ? -.5f : .5f) - _spec.Pivot.x;
                    // UE sprite pivot offsets are measured toward the screen's lower edge.
                    float y = (i < 2 ? -.5f : .5f) - _spec.Pivot.y;
                    _verts.Add(matrix.MultiplyPoint3x4(SpriteVertexWorld(center, x, y, w, h, cosine, sine)));
                    _colors.Add(tint);
                }
                _uv.Add(uv0); _uv.Add(uv1); _uv.Add(uv2); _uv.Add(uv3);
                _indices.Add(baseIndex); _indices.Add(baseIndex + (_face < 0 ? 1 : 2)); _indices.Add(baseIndex + (_face < 0 ? 2 : 1));
                _indices.Add(baseIndex); _indices.Add(baseIndex + (_face < 0 ? 2 : 3)); _indices.Add(baseIndex + (_face < 0 ? 3 : 2));
            }
        }
    }
}
