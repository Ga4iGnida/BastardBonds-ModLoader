using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using BBModAPI;
using UnityEngine;

namespace HDRemasterMod {
    public sealed class Main : IBBMod {
        static readonly string[] PixelArtNames = {
            "atlas0", "BASE_01", "OVERLAY_01", "MONSTER_VARIATIONS", "COMBAT_EFFECTS_SS", "BB_Lukatt_CLOUDS_UPPER", "BB_Lukatt_CLOUDS_SHADOW"
        };
        static readonly string[] FontModes = { "palatino", "georgia", "segoe", "off" };

        sealed class CachedTex {
            public string Name;
            public Texture2D Tex;
            public int LastUsed;
            public bool Skip;
        }

        sealed class SavedFont {
            public Font Font;
            public Texture OrigTex;
            public CharacterInfo[] OrigInfo;
        }

        ModContext ctx;
        string cacheDir;
        bool hdEnabled = true;
        bool enforcePoint = true;
        int maxCached = 3;
        string fontMode = "palatino";
        int useCounter;
        float nextScan;
        int scansLeft = 10;

        readonly Dictionary<string, bool> availableCache = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, Texture> origMatTex = new Dictionary<int, Texture>();
        readonly Dictionary<int, Material> trackedMats = new Dictionary<int, Material>();
        readonly Dictionary<string, CachedTex> lru = new Dictionary<string, CachedTex>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<string, bool> pixelSet = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        readonly Dictionary<int, SavedFont> savedFonts = new Dictionary<int, SavedFont>();
        Texture2D activeFontTex;

        public void OnLoad(ModContext context) {
            ctx = context;
            cacheDir = Path.Combine(ctx.ModDir, "cache");
            foreach (string n in PixelArtNames) pixelSet[n] = true;

            hdEnabled = ctx.Config.GetBool("enabled", true);
            enforcePoint = ctx.Config.GetBool("enforcePointForPixelArt", true);
            maxCached = ctx.Config.GetInt("maxCached", 3);
            if (maxCached < 2) maxCached = 2;
            if (maxCached > 8) maxCached = 8;
            fontMode = NormalizeFontMode(ctx.Config.GetString("hdFont", "palatino"));

            if (!ctx.Assets.Exists("config.ini")) SaveConfig();
            IndexCache();

            ModEvents.OnSceneLoaded += OnSceneLoaded;
            ModEvents.OnLateUpdate += OnLateUpdate;
            ctx.RegisterHotkey(KeyCode.F9, ToggleHD);
            ctx.RegisterHotkey(KeyCode.F8, CycleFont);

            ctx.Log.Info("Ready (hd=" + hdEnabled + ", textures=" + availableCache.Count +
                ", maxCached=" + maxCached + ", font=" + fontMode + ", F9=HD/Orig, F8=Font).");
        }

        public void OnUnload() {
            ModEvents.OnSceneLoaded -= OnSceneLoaded;
            ModEvents.OnLateUpdate -= OnLateUpdate;
            RestoreAllMaterials();
            ClearCache();
            RestoreAllFonts();
        }

        static string NormalizeFontMode(string raw) {
            if (string.IsNullOrEmpty(raw)) return "palatino";
            string s = raw.Trim().ToLowerInvariant();
            if (s == "0" || s == "false" || s == "pixel" || s == "off") return "off";
            if (s == "georgia" || s == "segoe" || s == "palatino") return s;
            return "palatino";
        }

        void SaveConfig() {
            try {
                ctx.Config.Set("enabled", hdEnabled);
                ctx.Config.Set("enforcePointForPixelArt", enforcePoint);
                ctx.Config.Set("maxCached", maxCached);
                ctx.Config.Set("hdFont", fontMode);
                ctx.Config.Save();
            } catch { }
        }

        void IndexCache() {
            availableCache.Clear();
            if (!Directory.Exists(cacheDir)) return;
            foreach (string path in Directory.GetFiles(cacheDir, "*.png")) {
                string nm = Path.GetFileNameWithoutExtension(path);
                if (nm.StartsWith("FONT_HD_", StringComparison.OrdinalIgnoreCase)) continue;
                availableCache[nm] = true;
            }
        }

        void ToggleHD() {
            hdEnabled = !hdEnabled;
            SaveConfig();
            ctx.Log.Info("HD textures: " + (hdEnabled ? "ON" : "OFF"));
            if (!hdEnabled) {
                RestoreAllMaterials();
                ClearCache();
            } else {
                scansLeft = 10;
                nextScan = 0f;
            }
        }

        void CycleFont() {
            int idx = 0;
            for (int i = 0; i < FontModes.Length; i++) {
                if (FontModes[i] == fontMode) { idx = i; break; }
            }
            fontMode = FontModes[(idx + 1) % FontModes.Length];
            SaveConfig();
            ctx.Log.Info("Font mode: " + fontMode);
            ApplyFonts();
        }

        void OnSceneLoaded(int level, string name) {
            // Re-scan scene materials aggressively for a few seconds and evict unused 4K textures.
            scansLeft = 12;
            nextScan = 0f;
            trackedMats.Clear();
            origMatTex.Clear();
            ClearCache();
            ApplyFonts();
        }

        void OnLateUpdate() {
            if (scansLeft <= 0 || Time.realtimeSinceStartup < nextScan) return;
            scansLeft--;
            nextScan = Time.realtimeSinceStartup + 0.35f;
            ScanMaterials();
            ApplyFonts();
        }

        void ScanMaterials() {
            if (!hdEnabled && !enforcePoint) return;
            UnityEngine.Object[] objs;
            try { objs = Resources.FindObjectsOfTypeAll(typeof(Material)); }
            catch { return; }

            for (int i = 0; i < objs.Length; i++) {
                Material m = objs[i] as Material;
                if (m == null) continue;
                Texture t = m.mainTexture;
                if (t == null) continue;
                int mid = m.GetInstanceID();

                Texture orig;
                if (!origMatTex.TryGetValue(mid, out orig)) {
                    orig = t;
                    origMatTex[mid] = orig;
                    trackedMats[mid] = m;
                }

                string nm = orig.name;
                if (string.IsNullOrEmpty(nm)) continue;

                // Keep pixel-art atlases razor sharp (FilterMode.Point).
                if (enforcePoint && pixelSet.ContainsKey(nm) && t.filterMode != FilterMode.Point) {
                    t.filterMode = FilterMode.Point;
                    continue;
                }

                if (!hdEnabled) {
                    if (m.mainTexture != orig) m.mainTexture = orig;
                    continue;
                }

                // Skip world map if ru-localization already cloned & erased it (unless HD clean map exists).
                string cacheKey = nm;
                if (string.Equals(nm, "BB_Lukatt_COMPILED", StringComparison.OrdinalIgnoreCase)) {
                    if (availableCache.ContainsKey("BB_Lukatt_COMPILED_CLEAN") &&
                        PlayerPrefs.GetInt("BBRU.Language", 1) != 0) {
                        cacheKey = "BB_Lukatt_COMPILED_CLEAN";
                    } else if (PlayerPrefs.GetInt("BBRU.Language", 1) != 0) {
                        continue; // Never put English HD labels back over Russian map!
                    }
                }

                if (!availableCache.ContainsKey(cacheKey)) continue;
                Texture2D hd = GetOrLoad(cacheKey);
                if (hd != null && m.mainTexture != hd) {
                    m.mainTexture = hd;
                }
            }
        }

        Texture2D GetOrLoad(string name) {
            CachedTex entry;
            if (lru.TryGetValue(name, out entry)) {
                entry.LastUsed = ++useCounter;
                return entry.Tex;
            }

            string path = Path.Combine(cacheDir, name + ".png");
            if (!File.Exists(path)) return null;

            EvictIfNeeded(name);
            try {
                byte[] bytes = File.ReadAllBytes(path);
                var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                tex.LoadImage(bytes);
                tex.filterMode = FilterMode.Bilinear;
                tex.wrapMode = TextureWrapMode.Clamp;
                tex.hideFlags = HideFlags.HideAndDontSave;
                lru[name] = new CachedTex { Name = name, Tex = tex, LastUsed = ++useCounter };
                ctx.Log.Info("Loaded HD " + name + " (" + tex.width + "x" + tex.height + "), cached=" + lru.Count);
                return tex;
            } catch (Exception e) {
                ctx.Log.Error("Failed loading HD texture " + name, e);
                lru[name] = new CachedTex { Name = name, Tex = null, LastUsed = ++useCounter, Skip = true };
                return null;
            }
        }

        void EvictIfNeeded(string incoming) {
            while (lru.Count >= maxCached) {
                string oldestKey = null;
                int oldestUse = int.MaxValue;
                foreach (var pair in lru) {
                    if (string.Equals(pair.Key, incoming, StringComparison.OrdinalIgnoreCase)) continue;
                    if (pair.Value.LastUsed < oldestUse) { oldestUse = pair.Value.LastUsed; oldestKey = pair.Key; }
                }
                if (oldestKey == null) break;
                var victim = lru[oldestKey];
                lru.Remove(oldestKey);
                if (victim.Tex != null) {
                    foreach (var mp in trackedMats) {
                        Material m = mp.Value;
                        if (m != null && m.mainTexture == victim.Tex) {
                            Texture orig;
                            if (origMatTex.TryGetValue(mp.Key, out orig)) m.mainTexture = orig;
                        }
                    }
                    UnityEngine.Object.Destroy(victim.Tex);
                }
            }
        }

        void RestoreAllMaterials() {
            foreach (var mp in trackedMats) {
                Material m = mp.Value;
                Texture orig;
                if (m != null && origMatTex.TryGetValue(mp.Key, out orig) && orig != null && m.mainTexture != orig)
                    m.mainTexture = orig;
            }
        }

        void ClearCache() {
            RestoreAllMaterials();
            foreach (var pair in lru) {
                if (pair.Value.Tex != null) UnityEngine.Object.Destroy(pair.Value.Tex);
            }
            lru.Clear();
        }

        void ApplyFonts() {
            if (!Directory.Exists(cacheDir)) return;
            UnityEngine.Object[] objs;
            try { objs = Resources.FindObjectsOfTypeAll(typeof(Font)); }
            catch { return; }

            for (int i = 0; i < objs.Length; i++) {
                Font f = objs[i] as Font;
                if (f == null || f.name != "FONT_XBOX_PRE" || f.material == null) continue;
                int id = f.GetInstanceID();
                SavedFont saved;
                if (!savedFonts.TryGetValue(id, out saved)) {
                    saved = new SavedFont {
                        Font = f,
                        OrigTex = f.material.mainTexture,
                        OrigInfo = f.characterInfo
                    };
                    savedFonts[id] = saved;
                }

                if (fontMode == "off") {
                    if (activeFontTex != null && f.material.mainTexture == activeFontTex) {
                        f.material.mainTexture = saved.OrigTex;
                        f.characterInfo = saved.OrigInfo;
                    }
                    continue;
                }

                string imgPath = Path.Combine(cacheDir, "FONT_HD_" + fontMode + ".png");
                string metaPath = Path.Combine(cacheDir, "FONT_HD_" + fontMode + ".txt");
                if (!File.Exists(imgPath) || !File.Exists(metaPath)) continue;

                // Always swap cleanly when mode changed or font object is new.
                string targetName = "FONT_HD_" + fontMode;
                if (activeFontTex != null && activeFontTex.name == targetName && f.material.mainTexture == activeFontTex)
                    continue;

                try {
                    byte[] bytes = File.ReadAllBytes(imgPath);
                    var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
                    tex.LoadImage(bytes);
                    tex.name = targetName;
                    tex.filterMode = FilterMode.Bilinear;
                    tex.wrapMode = TextureWrapMode.Clamp;
                    tex.hideFlags = HideFlags.HideAndDontSave;

                    var infos = ParseFontMetrics(metaPath);
                    if (infos.Length == 0) { UnityEngine.Object.Destroy(tex); continue; }

                    var prev = activeFontTex;
                    activeFontTex = tex;
                    f.material.mainTexture = tex;
                    f.characterInfo = infos;
                    if (prev != null && prev != tex) UnityEngine.Object.Destroy(prev);
                    ctx.Log.Info("Applied smooth HD font '" + fontMode + "' (" + tex.width + "x" + tex.height + ", " + infos.Length + " glyphs).");
                } catch (Exception e) {
                    ctx.Log.Error("Failed applying HD font " + fontMode, e);
                }
            }
        }

        void RestoreAllFonts() {
            foreach (var pair in savedFonts) {
                var s = pair.Value;
                if (s.Font != null && s.Font.material != null) {
                    s.Font.material.mainTexture = s.OrigTex;
                    s.Font.characterInfo = s.OrigInfo;
                }
            }
            if (activeFontTex != null) {
                UnityEngine.Object.Destroy(activeFontTex);
                activeFontTex = null;
            }
        }

        static CharacterInfo[] ParseFontMetrics(string path) {
            var list = new List<CharacterInfo>();
            var inv = CultureInfo.InvariantCulture;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8)) {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#') continue;
                string[] p = line.Split('\t');
                if (p.Length < 10) continue;
                var ci = new CharacterInfo();
                ci.index = int.Parse(p[0], inv);
                ci.width = float.Parse(p[1], inv);
                ci.vert = new Rect(
                    float.Parse(p[2], inv), float.Parse(p[3], inv),
                    float.Parse(p[4], inv), float.Parse(p[5], inv));
                ci.uv = new Rect(
                    float.Parse(p[6], inv), float.Parse(p[7], inv),
                    float.Parse(p[8], inv), float.Parse(p[9], inv));
                list.Add(ci);
            }
            return list.ToArray();
        }
    }
}
