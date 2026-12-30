using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using UnityEngine;

namespace BBModAPI {
    public delegate void ModAction();
    public delegate void ModSceneHandler(int level, string name);
    public delegate void ModRefStringHandler(ref string value);
    public delegate void ModRefBoolHandler(ref bool value);
    public delegate void ModMaterialHandler(ref Material material);
    public delegate void ModMeshFilterHandler(MeshFilter filter);
    public delegate void ModRectHandler(int which, ref Rect rect);
    public delegate void ModFloatHandler(string name, ref float value);
    public delegate void ModResolutionHandler(ref int width, ref int height, ref bool fullScreen, ref bool handled);
    public delegate bool ModTextSetHandler(TextMesh mesh, string text);
    public delegate bool ModTextGetHandler(TextMesh mesh, ref string text);

    public interface IBBMod {
        void OnLoad(ModContext ctx);
        void OnUnload();
    }

    public sealed class ModLogger {
        readonly string prefix;
        readonly string logPath;
        static readonly object gate = new object();

        public ModLogger(string modId, string logPath) {
            this.prefix = "[" + modId + "]";
            this.logPath = logPath;
        }

        public void Info(string msg) { Write("INFO", msg); }
        public void Warn(string msg) { Write("WARN", msg); }
        public void Error(string msg) { Write("ERR ", msg); }

        public void Error(string msg, Exception ex) {
            Write("ERR ", msg + ": " + ex.GetType().Name + ": " + ex.Message);
        }

        void Write(string level, string msg) {
            string line = DateTime.Now.ToString("HH:mm:ss") + " " + level + " " + prefix + " " + msg;
            try {
                lock (gate) {
                    string dir = Path.GetDirectoryName(logPath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(logPath, line + Environment.NewLine, Encoding.UTF8);
                }
            } catch { }
            try {
                if (level == "ERR ") Debug.LogError(prefix + " " + msg);
                else if (level == "WARN") Debug.LogWarning(prefix + " " + msg);
                else Debug.Log(prefix + " " + msg);
            } catch { }
        }
    }

    public sealed class ModConfig {
        readonly string path;
        readonly Dictionary<string, string> values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        public ModConfig(string path) {
            this.path = path;
            Load();
        }

        public void Load() {
            values.Clear();
            if (!File.Exists(path)) return;
            foreach (string raw in File.ReadAllLines(path, Encoding.UTF8)) {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                int eq = line.IndexOf('=');
                if (eq <= 0) continue;
                values[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
            }
        }

        public string GetString(string key, string fallback) {
            string v;
            return values.TryGetValue(key, out v) ? v : fallback;
        }

        public bool GetBool(string key, bool fallback) {
            string v;
            if (!values.TryGetValue(key, out v)) return fallback;
            v = v.ToLowerInvariant();
            if (v == "1" || v == "true" || v == "yes" || v == "on") return true;
            if (v == "0" || v == "false" || v == "no" || v == "off") return false;
            return fallback;
        }

        public int GetInt(string key, int fallback) {
            string v;
            int n;
            return values.TryGetValue(key, out v) && int.TryParse(v, out n) ? n : fallback;
        }

        public void Set(string key, string value) { values[key] = value ?? ""; }
        public void Set(string key, bool value) { values[key] = value ? "true" : "false"; }
        public void Set(string key, int value) { values[key] = value.ToString(); }

        public void Save() {
            var sb = new StringBuilder();
            var keys = new List<string>(values.Keys);
            keys.Sort(StringComparer.OrdinalIgnoreCase);
            foreach (string k in keys) sb.AppendLine(k + "=" + values[k]);
            File.WriteAllText(path, sb.ToString(), Encoding.UTF8);
        }
    }

    public sealed class ModResources {
        readonly string modDir;
        public ModResources(string modDir) { this.modDir = modDir; }

        public string Resolve(string relativePath) {
            return Path.Combine(modDir, relativePath.Replace('/', Path.DirectorySeparatorChar));
        }

        public bool Exists(string relativePath) { return File.Exists(Resolve(relativePath)); }

        public string ReadText(string relativePath) {
            return File.ReadAllText(Resolve(relativePath), Encoding.UTF8);
        }

        public Texture2D LoadTexture(string relativePath, FilterMode filter, TextureWrapMode wrap) {
            string p = Resolve(relativePath);
            if (!File.Exists(p)) return null;
            byte[] bytes = File.ReadAllBytes(p);
            var tex = new Texture2D(2, 2, TextureFormat.ARGB32, false);
            tex.LoadImage(bytes);
            tex.filterMode = filter;
            tex.wrapMode = wrap;
            return tex;
        }
    }

    public sealed class ModContext {
        public string ModId { get; private set; }
        public string ModDir { get; private set; }
        public string GameDir { get; private set; }
        public string SaveDir { get; private set; }
        public ModManifest Manifest { get; private set; }
        public ModLogger Log { get; private set; }
        public ModConfig Config { get; private set; }
        public ModResources Assets { get; private set; }

        public ModContext(ModManifest manifest, string gameDir, string saveDir, string logPath) {
            Manifest = manifest;
            ModId = manifest.Id;
            ModDir = manifest.Dir;
            GameDir = gameDir;
            SaveDir = saveDir;
            Log = new ModLogger(manifest.Id, logPath);
            Config = new ModConfig(Path.Combine(manifest.Dir, "config.ini"));
            Assets = new ModResources(manifest.Dir);
        }

        public void RegisterHotkey(KeyCode key, ModAction handler) {
            ModLoader.RegisterHotkey(ModId, key, handler);
        }
    }

    // Central hook hub called by patched Assembly-CSharp.dll instructions.
    // Every subscriber runs inside an isolated try/catch so one faulty mod never crashes the game.
    public static class ModEvents {
        public static event ModAction OnUpdate;
        public static event ModAction OnLateUpdate;
        public static event ModAction OnGUI;
        public static event ModSceneHandler OnSceneLoaded;
        public static event ModAction OnTitleGUI;
        public static event ModRefStringHandler OnTextTranslate;
        public static event ModRefStringHandler OnNameCharRegex;
        public static event ModMaterialHandler OnHelpMaterial;
        public static event ModMeshFilterHandler OnOverworldMapCreated;
        public static event ModRectHandler OnOverworldButtonRect;
        public static event ModFloatHandler OnOverworldButtonX;
        public static event ModResolutionHandler OnResolutionRequest;
        public static event ModRefBoolHandler OnQueryFullScreen;
        public static event ModTextSetHandler OnTextMeshSet;
        public static event ModTextGetHandler OnTextMeshGet;

        public static void RaiseUpdate() {
            var h = OnUpdate;
            if (h == null) return;
            foreach (ModAction fn in h.GetInvocationList()) {
                try { fn(); } catch (Exception e) { ModLoader.LogHookError("OnUpdate", fn, e); }
            }
        }

        public static void RaiseLateUpdate() {
            var h = OnLateUpdate;
            if (h == null) return;
            foreach (ModAction fn in h.GetInvocationList()) {
                try { fn(); } catch (Exception e) { ModLoader.LogHookError("OnLateUpdate", fn, e); }
            }
        }

        public static void RaiseGUI() {
            var h = OnGUI;
            if (h == null) return;
            foreach (ModAction fn in h.GetInvocationList()) {
                try { fn(); } catch (Exception e) { ModLoader.LogHookError("OnGUI", fn, e); }
            }
        }

        public static void RaiseSceneLoaded(int level, string name) {
            var h = OnSceneLoaded;
            if (h == null) return;
            foreach (ModSceneHandler fn in h.GetInvocationList()) {
                try { fn(level, name); } catch (Exception e) { ModLoader.LogHookError("OnSceneLoaded", fn, e); }
            }
        }

        public static void TitleGUI() {
            ModLoader.EnsureRunner();
            var h = OnTitleGUI;
            if (h == null) return;
            foreach (ModAction fn in h.GetInvocationList()) {
                try { fn(); } catch (Exception e) { ModLoader.LogHookError("OnTitleGUI", fn, e); }
            }
        }

        public static string Translate(string text) {
            if (text == null) return null;
            var h = OnTextTranslate;
            if (h == null) return text;
            string cur = text;
            foreach (ModRefStringHandler fn in h.GetInvocationList()) {
                try { fn(ref cur); } catch (Exception e) { ModLoader.LogHookError("OnTextTranslate", fn, e); }
            }
            return cur;
        }

        public static string FilterNamePattern(string pattern) {
            var h = OnNameCharRegex;
            if (h == null) return pattern;
            string cur = pattern;
            foreach (ModRefStringHandler fn in h.GetInvocationList()) {
                try { fn(ref cur); } catch (Exception e) { ModLoader.LogHookError("OnNameCharRegex", fn, e); }
            }
            return cur;
        }

        public static Material PatchHelpMaterial(Material m) {
            var h = OnHelpMaterial;
            if (h == null) return m;
            Material cur = m;
            foreach (ModMaterialHandler fn in h.GetInvocationList()) {
                try { fn(ref cur); } catch (Exception e) { ModLoader.LogHookError("OnHelpMaterial", fn, e); }
            }
            return cur;
        }

        public static void OverworldMapCreated(MeshFilter mf) {
            var h = OnOverworldMapCreated;
            if (h == null) return;
            foreach (ModMeshFilterHandler fn in h.GetInvocationList()) {
                try { fn(mf); } catch (Exception e) { ModLoader.LogHookError("OnOverworldMapCreated", fn, e); }
            }
        }

        public static Rect OverworldButtonRect(int which) {
            Rect r = which == 0 ? new Rect(1200f, 0f, 80f, 36f) : new Rect(1100f, 0f, 100f, 36f);
            var h = OnOverworldButtonRect;
            if (h == null) return r;
            foreach (ModRectHandler fn in h.GetInvocationList()) {
                try { fn(which, ref r); } catch (Exception e) { ModLoader.LogHookError("OnOverworldButtonRect", fn, e); }
            }
            return r;
        }

        public static float OverworldButtonX(float defaultX, string buttonName) {
            float x = defaultX;
            var h = OnOverworldButtonX;
            if (h == null) return x;
            foreach (ModFloatHandler fn in h.GetInvocationList()) {
                try { fn(buttonName, ref x); } catch (Exception e) { ModLoader.LogHookError("OnOverworldButtonX", fn, e); }
            }
            return x;
        }

        public static bool RaiseResolutionRequest(ref int w, ref int h, ref bool full) {
            var ev = OnResolutionRequest;
            if (ev == null) return false;
            bool handled = false;
            foreach (ModResolutionHandler fn in ev.GetInvocationList()) {
                try { fn(ref w, ref h, ref full, ref handled); } catch (Exception e) { ModLoader.LogHookError("OnResolutionRequest", fn, e); }
            }
            return handled;
        }

        public static void RaiseQueryFullScreen(ref bool full) {
            var ev = OnQueryFullScreen;
            if (ev == null) return;
            foreach (ModRefBoolHandler fn in ev.GetInvocationList()) {
                try { fn(ref full); } catch (Exception e) { ModLoader.LogHookError("OnQueryFullScreen", fn, e); }
            }
        }

        public static void SetText(TextMesh mesh, string text) {
            if (mesh == null) return;
            var h = OnTextMeshSet;
            if (h != null) {
                foreach (ModTextSetHandler fn in h.GetInvocationList()) {
                    try {
                        if (fn(mesh, text)) return;
                    } catch (Exception e) { ModLoader.LogHookError("OnTextMeshSet", fn, e); }
                }
            }
            mesh.text = Translate(text);
        }

        public static string GetText(TextMesh mesh) {
            if (mesh == null) return "";
            var h = OnTextMeshGet;
            if (h != null) {
                string result = null;
                foreach (ModTextGetHandler fn in h.GetInvocationList()) {
                    try {
                        if (fn(mesh, ref result)) return result;
                    } catch (Exception e) { ModLoader.LogHookError("OnTextMeshGet", fn, e); }
                }
            }
            return mesh.text;
        }
    }
}
