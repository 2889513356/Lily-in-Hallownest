using System;
using System.IO;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using BepInEx.Logging;
using UnityEngine;

namespace LilyMod
{
    /// <summary>
    /// 运行时替换玩家角色的图集贴图。
    /// 把皮肤 PNG 放到 BepInEx/plugins/LilyMod/skin/atlas0.png 即可，尺寸必须与原图集一致（4096x4096）。
    /// </summary>
    //[BepInPlugin(Guid, "Lily Mod - Skin Swap", "0.1.0")]
    public class SkinPlugin : BaseUnityPlugin
    {
        public const string Guid = "lilymod.skin";

        private ConfigEntry<string> _skinFile;
        private ConfigEntry<KeyCode> _reloadKey;
        private ConfigEntry<bool> _enabled;
        private ConfigEntry<float> _scale;

        private bool _applied;
        private float _heroSeenAt = -1f;
        private bool _inputBroken;
        private static ManualLogSource _log;

        private string SkinPath
        {
            get
            {
                string p = _skinFile.Value;
                if (Path.IsPathRooted(p)) return p;
                return Path.Combine(Paths.PluginPath, "LilyMod", "skin", p);
            }
        }

        private void Awake()
        {
            _log = Logger;
            _enabled = Config.Bind("Skin", "Enabled", true, "是否启用贴图替换");
            _skinFile = Config.Bind("Skin", "File", "atlas0.png", "皮肤图集文件名（相对 skin 目录）");
            _reloadKey = Config.Bind("Skin", "ReloadKey", KeyCode.F9, "热重载皮肤");
            _scale = Config.Bind("Skin", "Scale", 1.25f,
                "角色几何放大倍数（1.0 = 原尺寸）。只放大顶点，不裁切画面，脚底位置不变。");
            Logger.LogInfo("[LilyMod] skin swap loaded. F9 = reload skin.");
        }

        private void Update()
        {
            if (!_enabled.Value) return;

            if (!_inputBroken)
            {
                try
                {
                    if (Input.GetKeyDown(_reloadKey.Value))
                    {
                        _applied = false;
                        Apply("reload");
                    }
                }
                catch (Exception e)
                {
                    _inputBroken = true;
                    Logger.LogWarning("[LilyMod] 旧输入系统不可用，热重载键停用: " + e.Message);
                }
            }

            if (_applied) return;

            object hero = HeroAccess.GetHeroInstance();
            if (hero == null)
            {
                _heroSeenAt = -1f;
                return;
            }
            if (_heroSeenAt < 0f) _heroSeenAt = Time.time;
            if (Time.time - _heroSeenAt < 0.6f) return;

            Apply("auto");
        }

        /// <summary>
        /// 用反射调用 ImageConversion.LoadImage，避免编译期解析被 Unity 6 的 ReadOnlySpan 重载绊住。
        /// </summary>
        private static bool LoadPng(Texture2D tex, byte[] data)
        {
            try
            {
                Type t = null;
                foreach (var asm in AppDomain.CurrentDomain.GetAssemblies())
                {
                    t = asm.GetType("UnityEngine.ImageConversion", false);
                    if (t != null) break;
                }
                if (t == null) return false;

                var mi = t.GetMethod("LoadImage",
                    BindingFlags.Public | BindingFlags.Static, null,
                    new[] { typeof(Texture2D), typeof(byte[]) }, null);
                if (mi == null) return false;

                object r = mi.Invoke(null, new object[] { tex, data });
                return r is bool && (bool)r;
            }
            catch (Exception e)
            {
                _log?.LogError("[LilyMod] LoadPng 失败: " + e);
                return false;
            }
        }

        private void Apply(string reason)
        {
            try
            {
                string path = SkinPath;
                if (!File.Exists(path))
                {
                    Logger.LogWarning("[LilyMod] 找不到皮肤文件: " + path + "（跳过）");
                    _applied = true;
                    return;
                }

                object hero = HeroAccess.GetHeroInstance();
                var comp = hero as Component;
                if (comp == null) return;

                // 直接走渲染器材质：tk2d 的 collection.textures 在本版本可能是空的，
                // 但 MeshRenderer.sharedMaterial.mainTexture 一定是那张图集。
                Renderer target = null;
                Texture2D original = null;
                foreach (var r in comp.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.sharedMaterial == null) continue;
                    var t = r.sharedMaterial.mainTexture as Texture2D;
                    if (t == null) continue;
                    // 优先取最大的那张（角色图集 4096²，效果图集更小）
                    if (original == null || (long)t.width * t.height > (long)original.width * original.height)
                    {
                        target = r;
                        original = t;
                    }
                }
                if (original == null)
                {
                    Logger.LogWarning("[LilyMod] 找不到角色图集贴图（renderer/sharedMaterial 均为空）");
                    _applied = true;
                    return;
                }

                byte[] png = File.ReadAllBytes(path);

                var tex = new Texture2D(original.width, original.height, TextureFormat.RGBA32, false);
                if (!LoadPng(tex, png))
                {
                    Logger.LogError("[LilyMod] PNG 解码失败");
                    _applied = true;
                    return;
                }
                if (tex.width != original.width || tex.height != original.height)
                {
                    Logger.LogError($"[LilyMod] 尺寸不匹配: 皮肤 {tex.width}x{tex.height} vs 原图 {original.width}x{original.height}");
                    _applied = true;
                    return;
                }
                tex.name = original.name + "_lily";
                tex.filterMode = original.filterMode;
                tex.wrapMode = original.wrapMode;
                tex.anisoLevel = original.anisoLevel;
                tex.Apply(false, false);

                // 替换所有引用同一张贴图的材质（角色本体 + 斩击特效等都共用这张图集）
                int matCount = 0;
                var doneMats = new System.Collections.Generic.HashSet<int>();
                foreach (var r in comp.GetComponentsInChildren<Renderer>(true))
                {
                    if (r == null || r.sharedMaterial == null) continue;
                    var m = r.sharedMaterial;
                    if (m.mainTexture != original) continue;
                    if (!doneMats.Add(m.GetInstanceID())) continue;
                    m.mainTexture = tex;
                    matCount++;
                }

                // 兜底：若某材质没在 hero 子树上，也把 collection 里的材质刷一遍
                object collection = null;
                try
                {
                    Component animator = null;
                    foreach (var c in comp.GetComponents<Component>())
                    {
                        if (c != null && c.GetType().Name == "tk2dSpriteAnimator") { animator = c; break; }
                    }
                    if (animator != null)
                    {
                        object sprite = Reflect.Get(animator, "Sprite") ?? Reflect.Get(animator, "sprite");
                        if (sprite != null) collection = Reflect.Get(sprite, "Collection");
                    }
                }
                catch { }

                if (collection != null)
                foreach (var arrName in new[] { "materials", "materialInsts" })
                {
                    var mats = Reflect.Get(collection, arrName) as Material[];
                    if (mats == null) continue;
                    foreach (var m in mats)
                    {
                        if (m == null) continue;
                        if (m.mainTexture == original) m.mainTexture = tex;
                    }
                }

                _applied = true;
                Logger.LogInfo($"[LilyMod] 皮肤已应用({reason}) -> {Path.GetFileName(path)}  " +
                               $"src={original.name} {original.width}x{original.height} materials={matCount} " +
                               $"target={(target != null ? target.name : "?")}");

                ApplyGeometry(collection, comp, _scale.Value);
                ApplyClipFps(comp);
            }
            catch (Exception e)
            {
                _applied = true;
                Logger.LogError("[LilyMod] 应用皮肤失败: " + e);
            }
        }

        /// <summary>
        /// 把每个动画的播放速度改成《终焉之莉莉》原作的节奏。
        /// 序列帧数量是固定的（图集里只有那么多个矩形），如果沿用空洞骑士原本的 fps，
        /// 一段 2 秒的待机会被压进 0.75 秒播完 —— 看起来就是"一直在抽动"。
        /// fps.json 里是按 帧数 / 原动画时长 算出来的目标值。
        /// </summary>
        private void ApplyClipFps(Component hero)
        {
            string path = Path.Combine(Path.GetDirectoryName(SkinPath) ?? ".", "fps.json");
            if (!File.Exists(path)) { Logger.LogWarning("[LilyMod] 缺少 fps.json，跳过速度校正"); return; }

            var map = new System.Collections.Generic.Dictionary<string, float>();
            foreach (var line in File.ReadAllLines(path))
            {
                int i = line.IndexOf(':');
                if (i < 0) continue;
                string k = line.Substring(0, i).Trim().Trim('"', ',', '{', ' ');
                string v = line.Substring(i + 1).Trim().Trim('"', ',', '}');
                float f;
                if (k.Length > 0 && float.TryParse(v, System.Globalization.NumberStyles.Float,
                        System.Globalization.CultureInfo.InvariantCulture, out f))
                    map[k] = f;
            }
            if (map.Count == 0) return;

            object animator = null;
            foreach (var c in hero.GetComponentsInChildren<Component>(true))
            {
                if (c != null && c.GetType().Name == "tk2dSpriteAnimator") { animator = c; break; }
            }
            if (animator == null) { Logger.LogWarning("[LilyMod] 找不到 tk2dSpriteAnimator"); return; }

            object library = Reflect.Get(animator, "Library") ?? Reflect.Get(animator, "library");
            if (library == null) { Logger.LogWarning("[LilyMod] 找不到动画库"); return; }

            var clips = Reflect.Get(library, "clips") as Array;
            if (clips == null) { Logger.LogWarning("[LilyMod] clips 读取失败"); return; }

            int changed = 0;
            var sb = new System.Text.StringBuilder();
            foreach (var clip in clips)
            {
                if (clip == null) continue;
                string nm = Reflect.Get(clip, "name") as string;
                if (nm == null || !map.ContainsKey(nm)) continue;
                object old = Reflect.Get(clip, "fps");
                if (!Reflect.Set(clip, "fps", map[nm])) continue;
                changed++;
                if (changed <= 6)
                    sb.Append(nm + " " + (old != null ? Convert.ToString(old) : "?") + "->" + map[nm].ToString("0.##") + "  ");
            }
            Logger.LogInfo($"[LilyMod] 已按原速校正 {changed} 个动画的 fps: {sb}");
        }

        /// <summary>
        /// 用 tk2d 官方的 sprite.scale 属性放大角色。
        /// 这是 tk2d 支持的正规缩放通道，赋值后内部会重建网格，比直接改顶点可靠。
        /// 缩放围绕 sprite 的锚点（小骑士的精灵锚点在脚底中心），所以脚不会离地。
        /// </summary>
        private void ApplySpriteScale(Component hero, float factor)
        {
            if (Mathf.Abs(factor - 1f) < 0.001f)
            {
                Logger.LogInfo("[LilyMod] Scale=1，跳过放大");
                return;
            }

            int n = 0;
            foreach (var c in hero.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().Name != "tk2dSprite") continue;
                var v = new Vector3(factor, factor, 1f);
                bool ok = false;
                var prop2 = c.GetType().GetProperty("scale",
                    BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                if (prop2 != null && prop2.CanWrite)
                {
                    try { prop2.SetValue(c, v, null); ok = true; } catch { }
                }
                if (!ok)
                {
                    var mi = c.GetType().GetMethod("SetScale", BindingFlags.Public | BindingFlags.Instance,
                        null, new[] { typeof(Vector3) }, null);
                    if (mi != null)
                    {
                        try { mi.Invoke(c, new object[] { v }); ok = true; } catch { }
                    }
                }
                if (ok)
                {
                    n++;
                    Logger.LogInfo("[LilyMod] 已设置 sprite.scale=" + factor + " on " + c.name);
                }
            }
            Logger.LogInfo($"[LilyMod] sprite 缩放 x{factor:0.###} 应用到 {n} 个组件");
        }

        /// <summary>
        /// 运行时放大小骑士的精灵几何。
        /// tk2d 每一帧的四边形是"紧贴小骑士轮廓"裁出来的，直接放大贴图内容会被切边；
        /// 这里改的是顶点坐标（positions），UV 不动 —— 等于把同一张图拉伸到更大的四边形上，
        /// 所以角色变大但仍然完整显示，脚底位置保持不变。
        /// </summary>
        private void ApplyGeometry(object collection, Component hero, float factor)
        {
            if (collection == null)
            {
                Logger.LogWarning("[LilyMod] 拿不到 sprite collection，跳过几何放大");
                return;
            }
            if (Mathf.Abs(factor - 1f) < 0.001f) return;

            string listPath = Path.Combine(Path.GetDirectoryName(SkinPath) ?? ".", "expand.json");
            if (!File.Exists(listPath))
            {
                Logger.LogWarning("[LilyMod] 缺少 expand.json，跳过几何放大");
                return;
            }

            int[] ids = ParseIntArray(File.ReadAllText(listPath));
            if (ids == null || ids.Length == 0) return;

            Vector3 sizeBefore = Vector3.zero;
            Component spritePre = null;
            foreach (var c in hero.GetComponentsInChildren<Component>(true))
            {
                if (c != null && c.GetType().Name == "tk2dSprite") { spritePre = c; break; }
            }
            if (spritePre != null)
            {
                var b = Reflect.Get(spritePre, "bounds");
                if (b != null)
                {
                    var sp = b.GetType().GetProperty("size");
                    if (sp != null) { try { sizeBefore = (Vector3)sp.GetValue(b, null); } catch { } }
                }
            }

            var defs = Reflect.Get(collection, "spriteDefinitions") as Array;
            if (defs == null)
            {
                Logger.LogWarning("[LilyMod] spriteDefinitions 为空，跳过几何放大");
                return;
            }

            int scaled = 0;
            foreach (int id in ids)
            {
                if (id < 0 || id >= defs.Length) continue;
                object def = defs.GetValue(id);
                if (def == null) continue;
                var positions = Reflect.Get(def, "positions") as Vector3[];
                if (positions == null || positions.Length < 3) continue;

                float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
                for (int i = 0; i < positions.Length; i++)
                {
                    var p = positions[i];
                    if (p.x < minX) minX = p.x;
                    if (p.x > maxX) maxX = p.x;
                    if (p.y < minY) minY = p.y;
                    if (p.y > maxY) maxY = p.y;
                }
                // 以底边中点为锚点：脚不动，向上、向两侧放大
                float cx = (minX + maxX) * 0.5f;
                float by = minY;
                for (int i = 0; i < positions.Length; i++)
                {
                    var p = positions[i];
                    p.x = cx + (p.x - cx) * factor;
                    p.y = by + (p.y - by) * factor;
                    positions[i] = p;
                }
                Reflect.Set(def, "positions", positions);

                // bounds 也要跟着放大，否则角色在屏幕边缘会被错误剔除
                var bounds = Reflect.Get(def, "boundsData") as Vector3[];
                if (bounds != null && bounds.Length >= 2)
                {
                    var b0 = bounds[0]; var b1 = bounds[1];
                    b0.x = cx + (b0.x - cx) * factor;
                    b0.y = by + (b0.y - by) * factor;
                    b0.z *= factor;
                    b1.x = cx + (b1.x - cx) * factor;
                    b1.y = by + (b1.y - by) * factor;
                    b1.z *= factor;
                    bounds[0] = b0; bounds[1] = b1;
                    Reflect.Set(def, "boundsData", bounds);
                }

                // 清掉可能缓存的 mesh，强制 tk2d 用新顶点重建
                scaled++;
            }

            Logger.LogInfo($"[LilyMod] 几何放大 x{factor:0.###} 已应用到 {scaled}/{ids.Length} 个精灵");

            // 关键：顶点改了不会自动生效，必须让 tk2d 重建网格。
            // 不能用 SetSprite(当前id) —— tk2d 发现 id 没变会直接 return。
            RebuildGeometry(hero);

            // 自检 + 降级：若 bounds 没变大，说明顶点改动被缓存吃掉了，
            // 退回到直接缩放 sprite 子对象的 Transform（一定生效）。
            Vector3 sizeAfter = Vector3.zero;
            if (spritePre != null)
            {
                var b = Reflect.Get(spritePre, "bounds");
                if (b != null)
                {
                    var sp = b.GetType().GetProperty("size");
                    if (sp != null) { try { sizeAfter = (Vector3)sp.GetValue(b, null); } catch { } }
                }
            }
            Logger.LogInfo($"[LilyMod] bounds 自检(std): {sizeBefore.y:0.###} -> {sizeAfter.y:0.###}");

            if (sizeBefore.y > 0.01f && sizeAfter.y < sizeBefore.y * 1.05f)
            {
                Logger.LogWarning("[LilyMod] 顶点缩放未生效，降级为 Transform 缩放");
                FallbackTransformScale(hero, factor);
            }
        }

        /// <summary>最终兜底：直接缩放 sprite 子对象的 Transform。</summary>
        private void FallbackTransformScale(Component hero, float factor)
        {
            int n = 0;
            foreach (var c in hero.GetComponentsInChildren<Component>(true))
            {
                if (c == null || c.GetType().Name != "tk2dSprite") continue;
                var t = c.transform;
                var s = t.localScale;
                t.localScale = new Vector3(s.x * factor, s.y * factor, s.z);
                n++;
            }
            Logger.LogInfo($"[LilyMod] Transform 缩放 x{factor} 已应用到 {n} 个 sprite");
        }

        /// <summary>强制 tk2d 用新的顶点数据重建当前帧的网格。</summary>
        private void RebuildGeometry(Component hero)
        {
            Component spriteComp = null;
            foreach (var c in hero.GetComponentsInChildren<Component>(true))
            {
                if (c != null && c.GetType().Name == "tk2dSprite") { spriteComp = c; break; }
            }
            if (spriteComp == null)
            {
                Logger.LogWarning("[LilyMod] 找不到 tk2dSprite，无法重建网格");
                return;
            }

            var flag = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

            // 首选：直接调 UpdateGeometry
            try
            {
                var mi = spriteComp.GetType().GetMethod("UpdateGeometry", flag, null, Type.EmptyTypes, null);
                if (mi != null)
                {
                    mi.Invoke(spriteComp, null);
                    Logger.LogInfo("[LilyMod] 已调用 UpdateGeometry");
                }
                else Logger.LogWarning("[LilyMod] 没有 UpdateGeometry 方法");
            }
            catch (Exception e) { Logger.LogWarning("[LilyMod] UpdateGeometry 失败: " + e.Message); }

            // 兜底：把 spriteId 设成 -1 再设回来，绕开"id 未变就返回"的短路
            try
            {
                var idField = spriteComp.GetType().GetField("_spriteId", flag)
                              ?? spriteComp.GetType().GetField("spriteId", flag);
                var idProp = spriteComp.GetType().GetProperty("spriteId", flag);
                object cur = idField != null ? idField.GetValue(spriteComp) : (idProp != null ? idProp.GetValue(spriteComp, null) : null);
                if (cur != null)
                {
                    int id = Convert.ToInt32(cur);
                    var setter = spriteComp.GetType().GetMethod("SetSprite", flag, null, new[] { typeof(int) }, null);
                    if (setter != null)
                    {
                        setter.Invoke(spriteComp, new object[] { -1 });
                        setter.Invoke(spriteComp, new object[] { id });
                        Logger.LogInfo("[LilyMod] 已通过 SetSprite(-1→" + id + ") 重建网格");
                    }
                }
            }
            catch (Exception e) { Logger.LogWarning("[LilyMod] SetSprite 兜底失败: " + e.Message); }

            // 自检：读回 sprite 的本地 bounds，确认几何真的变了
            try
            {
                var b = Reflect.Get(spriteComp, "bounds");
                if (b != null)
                {
                    var sizeP = b.GetType().GetProperty("size");
                    var size = sizeP != null ? sizeP.GetValue(b, null) : null;
                    if (size != null)
                    {
                        var sz = (Vector3)size;
                        Logger.LogInfo($"[LilyMod] 重建后 sprite.bounds.size = {sz.x:0.###} x {sz.y:0.###}");
                    }
                }
            }
            catch { }
        }

        /// <summary>极简 JSON 整数数组解析（避免引入 JSON 库）。</summary>
        private static int[] ParseIntArray(string s)
        {
            var list = new System.Collections.Generic.List<int>();
            int cur = 0; bool has = false;
            foreach (char c in s)
            {
                if (c >= '0' && c <= '9') { cur = cur * 10 + (c - '0'); has = true; }
                else { if (has) { list.Add(cur); cur = 0; has = false; } }
            }
            if (has) list.Add(cur);
            return list.ToArray();
        }
    }
}
