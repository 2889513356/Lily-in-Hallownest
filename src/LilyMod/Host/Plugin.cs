using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace LilyMod
{
    /// <summary>
    /// Phase 0 侦察工具：把《空洞骑士》当前版本中"玩家角色"的真实数据全部导出。
    /// 全程使用反射，不依赖任何具体版本的字段名/类型名，版本不匹配时只会在日志里报哪一项读不到。
    /// </summary>
    [BepInPlugin(Guid, "Lily Mod - Hero Dumper", "0.1.0")]
    public class DumperPlugin : BaseUnityPlugin
    {
        public const string Guid = "lilymod.dumper";

        internal static ManualLogSource Log;

        private ConfigEntry<KeyCode> _dumpKey;
        private bool _autoDumped;
        private bool _inputBroken;
        private float _heroSeenAt = -1f;
        private static string OutDir
        {
            get
            {
                string d = Path.Combine(Paths.PluginPath, "LilyMod", "dump");
                Directory.CreateDirectory(d);
                return d;
            }
        }

        private void Awake()
        {
            Log = Logger;
            _dumpKey = Config.Bind("General", "DumpKey", KeyCode.F10, "按键导出角色数据");
            Logger.LogInfo("[LilyMod] dumper loaded. F10 = dump hero data.");
        }

        private void Update()
        {
            // 这版游戏可能只启用了新输入系统，旧 Input 会抛异常；失败一次就永久停用快捷键轮询。
            if (!_inputBroken)
            {
                try
                {
                    if (Input.GetKeyDown(_dumpKey.Value))
                    {
                        DumpAll("manual");
                        return;
                    }
                }
                catch (Exception e)
                {
                    _inputBroken = true;
                    Logger.LogWarning("[LilyMod] 旧输入系统不可用，F10 快捷键已停用（自动导出仍然有效）: " + e.Message);
                }
            }

            if (_autoDumped) return;

            // 进入存档、角色实体出现后延迟 1 秒自动导出，等动画库初始化完成
            object hero = HeroAccess.GetHeroInstance();
            if (hero == null)
            {
                _heroSeenAt = -1f;
                return;
            }
            if (_heroSeenAt < 0f) _heroSeenAt = Time.time;
            if (Time.time - _heroSeenAt < 1f) return;

            _autoDumped = true;
            DumpAll("auto");
        }

        private void DumpAll(string reason)
        {
            try
            {
                var ctx = new DumpContext();
                ctx.Write($"# Hollow Knight hero dump ({reason}) {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
                ctx.Write($"# unity={Application.unityVersion}  game={Application.version}");

                object hero = HeroAccess.GetHeroInstance();
                if (hero == null)
                {
                    Log.LogWarning("[LilyMod] HeroController.instance 为空，请先进入存档再按 F10。");
                    return;
                }

                var heroType = hero.GetType();
                ctx.Write($"# heroType={heroType.FullName}");

                HeroDump.DumpHeroFields(hero, heroType, ctx);
                HeroDump.DumpHeroHierarchy(hero, ctx);

                var clipsTsv = new StringBuilder();
                var framesTsv = new StringBuilder();
                clipsTsv.AppendLine("clip\tfps\tframe_count\twrap");
                framesTsv.AppendLine("clip\tframe\tsprite_id\tsprite_name\tuv_x\tuv_y\tuv_w\tuv_h\tpos_x0\tpos_y0\tpos_w\tpos_h\trotated\tflipped\tuv_corners");
                HeroDump.DumpAnimator(hero, ctx, clipsTsv, framesTsv);

                HeroDump.DumpAllSpriteCollections(ctx);

                Directory.CreateDirectory(OutDir);
                string txtPath = Path.Combine(OutDir, "hero_dump.txt");
                File.WriteAllText(txtPath, ctx.Text.ToString(), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(OutDir, "clips.tsv"), clipsTsv.ToString(), new UTF8Encoding(false));
                File.WriteAllText(Path.Combine(OutDir, "frames.tsv"), framesTsv.ToString(), new UTF8Encoding(false));

                Log.LogInfo($"[LilyMod] dumped -> {txtPath}");
                Log.LogInfo($"[LilyMod] dumped -> clips.tsv / frames.tsv");
            }
            catch (Exception e)
            {
                Log.LogError("[LilyMod] dump failed: " + e);
            }
        }
    }

    internal class DumpContext
    {
        public readonly StringBuilder Json = new StringBuilder();
        public readonly StringBuilder Text = new StringBuilder();

        public void Write(string line)
        {
            Text.AppendLine(line);
        }
    }

    internal static class HeroAccess
    {
        private static Type _heroType;

        public static Type HeroType
        {
            get
            {
                if (_heroType != null) return _heroType;
                _heroType = Reflect.FindType("HeroController");
                return _heroType;
            }
        }

        public static object GetHeroInstance()
        {
            var t = HeroType;
            if (t == null) return null;
            try
            {
                return Reflect.GetStatic(t, "instance");
            }
            catch (Exception e)
            {
                DumperPlugin.Log?.LogWarning("[LilyMod] read HeroController.instance failed: " + e.Message);
                return null;
            }
        }
    }

    internal static class Reflect
    {
        private const BindingFlags All =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;

        public static Type FindType(string name)
        {
            foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                Type t = null;
                try { t = asm.GetType(name, false); } catch { }
                if (t != null) return t;
                try
                {
                    t = asm.GetTypes().FirstOrDefault(x => x.Name == name);
                }
                catch { }
                if (t != null) return t;
            }
            return null;
        }

        public static object GetStatic(Type t, string member)
        {
            var p = t.GetProperty(member, All);
            if (p != null) return p.GetValue(null, null);
            var f = t.GetField(member, All);
            if (f != null) return f.GetValue(null);
            return null;
        }

        public static object Get(object obj, string member)
        {
            if (obj == null) return null;
            var t = obj.GetType();
            while (t != null)
            {
                var p = t.GetProperty(member, All);
                if (p != null && p.GetIndexParameters().Length == 0)
                {
                    try { return p.GetValue(obj, null); } catch { }
                }
                var f = t.GetField(member, All);
                if (f != null)
                {
                    try { return f.GetValue(obj); } catch { }
                }
                t = t.BaseType;
            }
            return null;
        }

        public static bool Set(object obj, string member, object value)
        {
            if (obj == null) return false;
            var t = obj.GetType();
            while (t != null)
            {
                var p = t.GetProperty(member, All);
                if (p != null && p.CanWrite && p.GetIndexParameters().Length == 0)
                {
                    try { p.SetValue(obj, value, null); return true; } catch { }
                }
                var f = t.GetField(member, All);
                if (f != null)
                {
                    try { f.SetValue(obj, value); return true; } catch { }
                }
                t = t.BaseType;
            }
            return false;
        }

        public static IEnumerable<FieldInfo> AllFields(Type t)
        {
            var seen = new HashSet<string>();
            while (t != null && t != typeof(object))
            {
                foreach (var f in t.GetFields(All | BindingFlags.DeclaredOnly))
                {
                    if (seen.Add(f.Name)) yield return f;
                }
                t = t.BaseType;
            }
        }

        public static IEnumerable<PropertyInfo> AllProperties(Type t)
        {
            var seen = new HashSet<string>();
            while (t != null && t != typeof(object))
            {
                foreach (var p in t.GetProperties(All | BindingFlags.DeclaredOnly))
                {
                    if (seen.Add(p.Name)) yield return p;
                }
                t = t.BaseType;
            }
        }

        public static string Describe(object v)
        {
            if (v == null) return "null";
            if (v is string s) return s;
            if (v is bool b) return b ? "true" : "false";
            if (v is float f) return f.ToString("R", CultureInfo.InvariantCulture);
            if (v is double d) return d.ToString("R", CultureInfo.InvariantCulture);
            if (v is Vector2 v2) return $"({v2.x.ToString("R", CultureInfo.InvariantCulture)},{v2.y.ToString("R", CultureInfo.InvariantCulture)})";
            if (v is Vector3 v3) return $"({v3.x.ToString("R", CultureInfo.InvariantCulture)},{v3.y.ToString("R", CultureInfo.InvariantCulture)},{v3.z.ToString("R", CultureInfo.InvariantCulture)})";
            if (v is UnityEngine.Object o) return $"{v.GetType().Name}:{o.name}";
            var e = v as IEnumerable;
            if (e != null && !(v is string))
            {
                var parts = new List<string>();
                int n = 0;
                foreach (var item in e)
                {
                    parts.Add(Describe(item));
                    if (++n >= 8) { parts.Add("..."); break; }
                }
                return "[" + string.Join(",", parts) + "]";
            }
            return Convert.ToString(v, CultureInfo.InvariantCulture);
        }
    }

    internal static class HeroDump
    {
        public static void DumpHeroFields(object hero, Type heroType, DumpContext ctx)
        {
            ctx.Write("");
            ctx.Write("## HeroController 静态常量/字段（用于手感对齐）");
            foreach (var f in heroType.GetFields(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static))
            {
                object val;
                try
                {
                    val = f.IsLiteral ? f.GetRawConstantValue() : f.GetValue(null);
                }
                catch
                {
                    continue;
                }
                ctx.Write($"  {f.Name} = {Reflect.Describe(val)}");
            }

            ctx.Write("");
            ctx.Write("## HeroController 实例字段（运行时值，抽样）");
            int count = 0;
            foreach (var f in Reflect.AllFields(heroType))
            {
                if (f.IsStatic) continue;
                string desc;
                try { desc = Reflect.Describe(f.GetValue(hero)); }
                catch { continue; }
                ctx.Write($"  {f.Name} = {desc}");
                if (++count > 200) { ctx.Write("  ..."); break; }
            }
        }

        public static void DumpHeroHierarchy(object hero, DumpContext ctx)
        {
            var comp = hero as Component;
            if (comp == null) return;
            var root = comp.gameObject;

            ctx.Write("");
            ctx.Write("## 角色对象层级（含渲染器贴图）");
            ctx.Write($"  {DescribeGO(root, 0)}");

            foreach (Transform child in root.transform)
            {
                Walk(child, 1, ctx);
            }
        }

        private static void Walk(Transform t, int depth, DumpContext ctx)
        {
            if (depth > 3) return;
            ctx.Write("  " + new string(' ', depth * 2) + DescribeGO(t.gameObject, 0).Trim());
            foreach (Transform c in t)
            {
                Walk(c, depth + 1, ctx);
            }
        }

        private static string DescribeGO(GameObject go, int _)
        {
            var sb = new StringBuilder();
            sb.Append(go.name);
            var tr = go.transform;
            sb.Append($"  [pos=({tr.localPosition.x:0.###},{tr.localPosition.y:0.###}) scale=({tr.localScale.x:0.###},{tr.localScale.y:0.###})]");
            var mr = go.GetComponent<MeshRenderer>();
            if (mr != null && mr.sharedMaterial != null)
            {
                var tex = mr.sharedMaterial.mainTexture;
                sb.Append($"  [mat={mr.sharedMaterial.name} tex={(tex != null ? tex.name + " " + tex.width + "x" + tex.height : "null")}]");
            }
            var sr = go.GetComponent<SpriteRenderer>();
            if (sr != null && sr.sprite != null)
            {
                sb.Append($"  [sprite={sr.sprite.name}]");
            }
            return sb.ToString();
        }

        public static void DumpAnimator(object hero, DumpContext ctx, StringBuilder clipsTsv, StringBuilder framesTsv)
        {
            var comp = hero as Component;
            if (comp == null) return;

            Component animator = null;
            foreach (var c in comp.GetComponents<Component>())
            {
                if (c == null) continue;
                if (c.GetType().Name == "tk2dSpriteAnimator") { animator = c; break; }
            }
            if (animator == null)
            {
                ctx.Write("!! 未找到 tk2dSpriteAnimator");
                return;
            }

            ctx.Write("");
            ctx.Write("## 动画库");
            object library = Reflect.Get(animator, "Library");
            if (library == null) library = Reflect.Get(animator, "library");
            ctx.Write($"  library = {library}");
            if (library == null) return;

            var clips = Reflect.Get(library, "clips") as Array;
            if (clips == null)
            {
                ctx.Write("!! clips 读取失败");
                return;
            }

            ctx.Write($"  clip 总数 = {clips.Length}");
            ctx.Write("");
            ctx.Write("## 动画清单");
            foreach (var clip in clips)
            {
                if (clip == null) continue;
                string name = Convert.ToString(Reflect.Get(clip, "name"));
                object fpsObj = Reflect.Get(clip, "fps");
                object wrap = Reflect.Get(clip, "wrapMode");
                var frames = Reflect.Get(clip, "frames") as Array;
                int frameCount = frames != null ? frames.Length : 0;

                var sb = new List<string>();
                for (int i = 0; i < frameCount; i++)
                {
                    var fr = frames.GetValue(i);
                    object col = Reflect.Get(fr, "spriteCollection");
                    object sid = Reflect.Get(fr, "spriteId");
                    int spriteId = Convert.ToInt32(sid);

                    string uv = "";
                    string tsvLine = null;
                    try
                    {
                        SpriteRect.Info info;
                        if (SpriteRect.TryGet(col, spriteId, out info))
                        {
                            uv = $" [{info.UvX},{info.UvY},{info.UvW},{info.UvH}]";
                            tsvLine = string.Join("\t", new[]
                            {
                                name, i.ToString(), spriteId.ToString(), info.SpriteName,
                                info.UvX.ToString(), info.UvY.ToString(), info.UvW.ToString(), info.UvH.ToString(),
                                info.PosX0.ToString("0.###", CultureInfo.InvariantCulture),
                                info.PosY0.ToString("0.###", CultureInfo.InvariantCulture),
                                info.PosW.ToString("0.###", CultureInfo.InvariantCulture),
                                info.PosH.ToString("0.###", CultureInfo.InvariantCulture),
                                info.Rotated ? "1" : "0",
                                info.Flipped ? "1" : "0",
                                info.Corners
                            });
                        }
                    }
                    catch { }
                    if (tsvLine != null) framesTsv.AppendLine(tsvLine);
                    sb.Add($"{i}:{sid}{uv}");
                }

                clipsTsv.AppendLine(string.Join("\t", new[]
                {
                    name, Convert.ToString(fpsObj, CultureInfo.InvariantCulture),
                    frameCount.ToString(), Convert.ToString(wrap)
                }));

                ctx.Write($"  {name,-24} frames={frameCount,-3} fps={fpsObj} wrap={wrap}");
                if (frameCount > 0)
                    ctx.Write("      " + string.Join("  ", sb));
            }
        }

        public static void DumpAllSpriteCollections(DumpContext ctx)
        {
            ctx.Write("");
            ctx.Write("## 场景内 tk2d 精灵集合");
            Type ct = Reflect.FindType("tk2dSpriteCollectionData");
            if (ct == null)
            {
                ctx.Write("!! 未找到 tk2dSpriteCollectionData 类型");
                return;
            }
            try
            {
                var all = Resources.FindObjectsOfTypeAll(ct);
                foreach (var o in all)
                {
                    string nm = Convert.ToString(Reflect.Get(o, "spriteCollectionName"));
                    var texs = Reflect.Get(o, "textures") as Array;
                    var defs = Reflect.Get(o, "spriteDefinitions") as Array;
                    string texInfo = "";
                    if (texs != null && texs.Length > 0)
                    {
                        var t0 = texs.GetValue(0) as Texture2D;
                        if (t0 != null) texInfo = $"{t0.name} {t0.width}x{t0.height}";
                    }
                    ctx.Write($"  {nm,-30} sprites={(defs != null ? defs.Length : 0),-4} tex={texInfo}");
                }
            }
            catch (Exception e)
            {
                ctx.Write("!! 枚举失败: " + e.Message);
            }
        }
    }

    internal static class SpriteRect
    {
        internal struct Info
        {
            public string SpriteName;
            public int UvX, UvY, UvW, UvH;      // 图集内的像素矩形（y 以左下为原点）
            public float PosX0, PosY0, PosW, PosH; // 精灵在本地空间的包围盒（用于判断是否旋转/镜像）
            public bool Rotated, Flipped;
            public string Corners;              // 四角 UV（备用判据：positions 缺失时靠它判断旋转）
        }

        public static bool TryGet(object collection, int spriteId, out Info info)
        {
            info = default(Info);
            if (collection == null || spriteId < 0) return false;

            var defs = Reflect.Get(collection, "spriteDefinitions") as Array;
            if (defs == null || spriteId >= defs.Length) return false;
            var def = defs.GetValue(spriteId);
            if (def == null) return false;

            var uvs = Reflect.Get(def, "uvs") as Vector2[];
            if (uvs == null || uvs.Length == 0) return false;

            float minU = float.MaxValue, maxU = float.MinValue, minV = float.MaxValue, maxV = float.MinValue;
            foreach (var uv in uvs)
            {
                if (uv.x < minU) minU = uv.x;
                if (uv.x > maxU) maxU = uv.x;
                if (uv.y < minV) minV = uv.y;
                if (uv.y > maxV) maxV = uv.y;
            }

            float texW = 4096f, texH = 4096f;
            var texs = Reflect.Get(collection, "textures") as Array;
            if (texs != null && texs.Length > 0)
            {
                var t0 = texs.GetValue(0) as Texture2D;
                if (t0 != null) { texW = t0.width; texH = t0.height; }
            }

            info.UvX = Mathf.RoundToInt(minU * texW);
            info.UvY = Mathf.RoundToInt(minV * texH);
            info.UvW = Mathf.RoundToInt((maxU - minU) * texW);
            info.UvH = Mathf.RoundToInt((maxV - minV) * texH);

            var positions = Reflect.Get(def, "positions") as Vector3[];
            if (positions != null && positions.Length > 0)
            {
                float px0 = float.MaxValue, px1 = float.MinValue, py0 = float.MaxValue, py1 = float.MinValue;
                foreach (var p in positions)
                {
                    if (p.x < px0) px0 = p.x;
                    if (p.x > px1) px1 = p.x;
                    if (p.y < py0) py0 = p.y;
                    if (p.y > py1) py1 = p.y;
                }
                info.PosX0 = px0; info.PosY0 = py0;
                info.PosW = px1 - px0; info.PosH = py1 - py0;

                // UV 的宽高与几何的宽高被交换 => 图集里是旋转 90° 打包的
                if (Mathf.Abs(info.UvW - info.PosH) <= 2 && Mathf.Abs(info.UvH - info.PosW) <= 2
                    && Mathf.Abs(info.UvW - info.UvH) > 2)
                {
                    info.Rotated = true;
                }
            }

            object flipped = Reflect.Get(def, "flipped");
            if (flipped is bool) info.Flipped = (bool)flipped;

            var cornerParts = new List<string>();
            for (int i = 0; i < uvs.Length && i < 4; i++)
                cornerParts.Add(uvs[i].x.ToString("0.####", CultureInfo.InvariantCulture) + ":"
                                + uvs[i].y.ToString("0.####", CultureInfo.InvariantCulture));
            info.Corners = string.Join("|", cornerParts);

            object nm = Reflect.Get(def, "name");
            info.SpriteName = nm == null ? "" : Convert.ToString(nm);
            return true;
        }
    }
}
