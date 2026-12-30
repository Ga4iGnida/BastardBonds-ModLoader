using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using UnityEngine;

namespace BBModAPI {
    public sealed class LoadedMod {
        public ModManifest Manifest;
        public IBBMod Instance;
        public ModContext Context;
        public string Status = "pending";
        public string Error = "";
    }

    sealed class HotkeyEntry {
        public string ModId;
        public KeyCode Key;
        public ModAction Handler;
    }

    public static class ModLoader {
        public const string Version = "1.0.0";

        static bool booted;
        static GameObject runnerGo;
        static string gameDir;
        static string modsDir;
        static string logPath;
        static ModLogger coreLog;
        static readonly List<LoadedMod> mods = new List<LoadedMod>();
        static readonly List<string> errors = new List<string>();
        static readonly List<HotkeyEntry> hotkeys = new List<HotkeyEntry>();
        static bool overlayVisible;

        public static IList<LoadedMod> LoadedMods { get { return mods; } }
        public static IList<string> Errors { get { return errors; } }
        public static string ModsDir { get { return modsDir; } }
        public static string LogPath { get { return logPath; } }
        public static bool OverlayVisible { get { return overlayVisible; } set { overlayVisible = value; } }

        public static void Boot() {
            if (booted) return;
            booted = true;
            gameDir = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
            modsDir = Path.Combine(gameDir, "Mods");
            logPath = Path.Combine(modsDir, "modloader.log");
            coreLog = new ModLogger("loader", logPath);
            try {
                if (!Directory.Exists(modsDir)) Directory.CreateDirectory(modsDir);
                File.WriteAllText(logPath,
                    "=== BastardBonds ModLoader v" + Version + " | " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " ===" + Environment.NewLine,
                    Encoding.UTF8);
            } catch { }

            coreLog.Info("GameDir: " + gameDir);
            EnsureRunner();
            LoadAllMods();
        }

        public static void EnsureRunner() {
            if (runnerGo != null) return;
            runnerGo = new GameObject("BBModLoader.Runner");
            UnityEngine.Object.DontDestroyOnLoad(runnerGo);
            runnerGo.AddComponent<BBModRunner>();
        }

        public static void RegisterHotkey(string modId, KeyCode key, ModAction handler) {
            if (handler == null) return;
            hotkeys.Add(new HotkeyEntry { ModId = modId, Key = key, Handler = handler });
        }

        public static void LogHookError(string hookName, Delegate handler, Exception ex) {
            string who = handler != null && handler.Method != null && handler.Method.DeclaringType != null
                ? handler.Method.DeclaringType.FullName + "." + handler.Method.Name
                : "?";
            string msg = "Hook " + hookName + " (" + who + ") failed: " + ex.Message;
            if (errors.Count < 40) errors.Add(msg);
            if (coreLog != null) coreLog.Error(msg, ex);
        }

        static string ResolveSaveDir() {
            try {
                string docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
                string p = Path.Combine(Path.Combine(docs, "BastardBonds"), "Save");
                if (Directory.Exists(p)) return p;
            } catch { }
            return Path.Combine(gameDir, "Save");
        }

        static List<string> ReadEnabledOrder() {
            string listPath = Path.Combine(modsDir, "mods.txt");
            if (!File.Exists(listPath)) return null;
            var res = new List<string>();
            foreach (string raw in File.ReadAllLines(listPath, Encoding.UTF8)) {
                string line = raw.Trim();
                if (line.Length == 0 || line[0] == '#' || line[0] == ';') continue;
                res.Add(line);
            }
            return res;
        }

        public static List<ModManifest> SortManifests(List<ModManifest> manifests, List<string> enabledOrder, out List<string> sortErrors) {
            return ModManifest.Sort(manifests, enabledOrder, out sortErrors);
        }

        static void LoadAllMods() {
            var discovered = new List<ModManifest>();
            if (!Directory.Exists(modsDir)) return;
            foreach (string dir in Directory.GetDirectories(modsDir)) {
                string manifestPath = Path.Combine(dir, "mod.json");
                if (!File.Exists(manifestPath)) continue;
                try {
                    discovered.Add(ModManifest.Load(dir));
                } catch (Exception e) {
                    string msg = "Bad mod.json in " + Path.GetFileName(dir) + ": " + e.Message;
                    errors.Add(msg);
                    coreLog.Error(msg);
                }
            }

            List<string> enabled = ReadEnabledOrder();
            if (enabled == null) coreLog.Info("mods.txt not found; loading all discovered mods.");
            List<string> sortErrors;
            var ordered = SortManifests(discovered, enabled, out sortErrors);
            foreach (string err in sortErrors) {
                errors.Add(err);
                coreLog.Warn(err);
            }

            string saveDir = ResolveSaveDir();
            foreach (var manifest in ordered) {
                var entry = new LoadedMod { Manifest = manifest };
                mods.Add(entry);
                if (string.IsNullOrEmpty(manifest.Entry)) {
                    entry.Status = "patcher";
                    coreLog.Info("Patcher-only mod registered: " + manifest.Id + " v" + manifest.Version);
                    continue;
                }
                string dllPath = Path.Combine(manifest.Dir, manifest.Entry);
                if (!File.Exists(dllPath)) {
                    entry.Status = "error";
                    entry.Error = "Missing entry DLL: " + manifest.Entry;
                    errors.Add(manifest.Id + ": " + entry.Error);
                    coreLog.Error(manifest.Id + ": " + entry.Error);
                    continue;
                }
                try {
                    Assembly asm = Assembly.LoadFrom(dllPath);
                    Type target = FindEntryType(asm, manifest.EntryType);
                    if (target == null) throw new MissingMemberException("No IBBMod implementation found in " + manifest.Entry);
                    var mod = (IBBMod)Activator.CreateInstance(target);
                    var ctx = new ModContext(manifest, gameDir, saveDir, logPath);
                    entry.Instance = mod;
                    entry.Context = ctx;
                    mod.OnLoad(ctx);
                    entry.Status = "loaded";
                    coreLog.Info("Loaded " + manifest.Id + " v" + manifest.Version + " (" + manifest.Name + ")");
                } catch (Exception e) {
                    entry.Status = "error";
                    entry.Error = e.Message;
                    errors.Add(manifest.Id + ": " + e.Message);
                    coreLog.Error("Failed to load " + manifest.Id, e);
                }
            }
            coreLog.Info("Ready. Active mods: " + mods.Count + ", errors: " + errors.Count);
        }

        static Type FindEntryType(Assembly asm, string preferred) {
            if (!string.IsNullOrEmpty(preferred)) {
                Type t = asm.GetType(preferred, false);
                if (t != null && typeof(IBBMod).IsAssignableFrom(t) && !t.IsAbstract) return t;
            }
            foreach (Type t in asm.GetTypes()) {
                if (typeof(IBBMod).IsAssignableFrom(t) && !t.IsAbstract && t.IsClass) return t;
            }
            return null;
        }

        public static void DispatchHotkeys() {
            for (int i = 0; i < hotkeys.Count; i++) {
                var hk = hotkeys[i];
                if (Input.GetKeyDown(hk.Key)) {
                    try { hk.Handler(); } catch (Exception e) { LogHookError("Hotkey(" + hk.Key + ")", hk.Handler, e); }
                }
            }
        }

        public static void UnloadAll() {
            for (int i = mods.Count - 1; i >= 0; i--) {
                var m = mods[i];
                if (m.Instance == null) continue;
                try { m.Instance.OnUnload(); }
                catch (Exception e) { coreLog.Error("OnUnload failed for " + m.Manifest.Id, e); }
            }
        }
    }

    public sealed class BBModRunner : MonoBehaviour {
        int lastW, lastH, lastScene = -1, lastCamCount;
        int styledScaleInt;
        Texture2D bgTex, cardTex, goldTex;
        GUIStyle titleStyle, textStyle, mutedStyle, errStyle, btnStyle;

        void Update() {
            if (Input.GetKeyDown(KeyCode.F10))
                ModLoader.OverlayVisible = !ModLoader.OverlayVisible;
            ModLoader.DispatchHotkeys();
            ModEvents.RaiseUpdate();
        }

        void LateUpdate() {
            ModEvents.RaiseLateUpdate();
            int n = Camera.allCamerasCount;
            if (lastW != Screen.width || lastH != Screen.height || lastScene != Application.loadedLevel || lastCamCount != n) {
                if (lastScene != Application.loadedLevel) {
                    lastScene = Application.loadedLevel;
                    ModEvents.RaiseSceneLoaded(lastScene, Application.loadedLevelName);
                }
                var full = new Rect(0, 0, 1, 1);
                var fit = DisplayHost.Fit(full);
                foreach (Camera c in Camera.allCameras) {
                    if (c.targetTexture != null) continue;
                    var r = c.rect;
                    if (Mathf.Abs(r.center.x - 0.5f) < 0.001f && Mathf.Abs(r.center.y - 0.5f) < 0.001f &&
                        (r.width > 0.999f || r.height > 0.999f)) {
                        c.rect = fit;
                        c.aspect = 16f / 9f;
                    }
                }
                lastW = Screen.width; lastH = Screen.height; lastCamCount = n;
            }
        }

        void OnApplicationQuit() {
            ModLoader.UnloadAll();
        }

        Texture2D Solid(Color c) {
            var t = new Texture2D(1, 1, TextureFormat.ARGB32, false);
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        static int Round(float v) { return (int)(v + 0.5f); }

        void EnsureStyles(float s) {
            int key = Round(s * 100f);
            if (titleStyle != null && styledScaleInt == key) return;
            styledScaleInt = key;
            if (bgTex == null) {
                bgTex = Solid(new Color(0.10f, 0.09f, 0.11f, 0.94f));
                cardTex = Solid(new Color(0.17f, 0.15f, 0.18f, 0.95f));
                goldTex = Solid(new Color(0.96f, 0.76f, 0.40f, 1f));
            }

            titleStyle = new GUIStyle();
            titleStyle.fontSize = Round(18f * s);
            titleStyle.normal.textColor = new Color(0.96f, 0.76f, 0.40f, 1f);

            textStyle = new GUIStyle();
            textStyle.fontSize = Round(13f * s);
            textStyle.wordWrap = true;
            textStyle.normal.textColor = new Color(0.96f, 0.93f, 0.87f, 1f);

            mutedStyle = new GUIStyle();
            mutedStyle.fontSize = Round(11f * s);
            mutedStyle.wordWrap = true;
            mutedStyle.normal.textColor = new Color(0.70f, 0.66f, 0.62f, 1f);

            errStyle = new GUIStyle();
            errStyle.fontSize = Round(11f * s);
            errStyle.wordWrap = true;
            errStyle.normal.textColor = new Color(0.98f, 0.45f, 0.42f, 1f);

            btnStyle = new GUIStyle();
            btnStyle.fontSize = Round(13f * s);
            btnStyle.alignment = TextAnchor.MiddleCenter;
            btnStyle.normal.textColor = new Color(0.12f, 0.10f, 0.12f, 1f);
            btnStyle.normal.background = goldTex;
        }

        void OnGUI() {
            DisplayHost.DrawLetterbox();
            ModEvents.RaiseGUI();
            if (!ModLoader.OverlayVisible) return;

            if (Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Escape) {
                ModLoader.OverlayVisible = false;
                Event.current.Use();
                return;
            }

            // Render in native physical screen pixels (no GUI.matrix upscale!) so TTF fonts stay razor-sharp.
            float s = Mathf.Min(Screen.width / 1280f, Screen.height / 720f);
            if (s < 0.5f) s = 0.5f;
            EnsureStyles(s);

            float pw = 700f * s, ph = 560f * s;
            float px = (Screen.width - pw) * 0.5f;
            float py = (Screen.height - ph) * 0.5f;
            GUI.DrawTexture(new Rect(px, py, pw, ph), bgTex);
            GUI.DrawTexture(new Rect(px, py, pw, 3f * s), goldTex);
            GUI.Label(new Rect(px + 22f * s, py + 14f * s, 540f * s, 30f * s),
                "Bastard Bonds ModLoader  v" + ModLoader.Version + "   (" + ModLoader.LoadedMods.Count + " mods)", titleStyle);
            if (GUI.Button(new Rect(px + pw - 96f * s, py + 14f * s, 76f * s, 28f * s), "Close", btnStyle)) {
                ModLoader.OverlayVisible = false;
            }

            float y = py + 58f * s;
            var list = ModLoader.LoadedMods;
            if (list.Count == 0) {
                GUI.Label(new Rect(px + 22f * s, y + 10f * s, 656f * s, 44f * s),
                    "No mods loaded. Put mod folders in <Game>/Mods/ and enable them in BBModManager.exe.", mutedStyle);
            } else {
                for (int i = 0; i < list.Count && y < py + 430f * s; i++) {
                    var m = list[i];
                    GUI.DrawTexture(new Rect(px + 20f * s, y, 660f * s, 62f * s), cardTex);
                    string badge = m.Status == "loaded" ? "[OK] " : (m.Status == "patcher" ? "[PATCH] " : "[ERR] ");
                    GUI.Label(new Rect(px + 32f * s, y + 7f * s, 495f * s, 22f * s),
                        badge + m.Manifest.Name + "  v" + m.Manifest.Version + "  (" + m.Manifest.Id + ")", textStyle);
                    if (!string.IsNullOrEmpty(m.Manifest.Author))
                        GUI.Label(new Rect(px + 530f * s, y + 8f * s, 140f * s, 20f * s), "by " + m.Manifest.Author, mutedStyle);
                    if (m.Status == "error")
                        GUI.Label(new Rect(px + 32f * s, y + 29f * s, 636f * s, 28f * s), m.Error, errStyle);
                    else
                        GUI.Label(new Rect(px + 32f * s, y + 29f * s, 636f * s, 28f * s), m.Manifest.Description, mutedStyle);
                    y += 68f * s;
                }
            }

            var errs = ModLoader.Errors;
            if (errs.Count > 0) {
                float ey = py + 430f * s;
                GUI.Label(new Rect(px + 22f * s, ey, 636f * s, 18f * s), "Errors (" + errs.Count + "):", errStyle);
                ey += 18f * s;
                for (int i = 0; i < errs.Count && i < 3; i++) {
                    GUI.Label(new Rect(px + 22f * s, ey, 636f * s, 16f * s), "- " + errs[i], errStyle);
                    ey += 16f * s;
                }
            }

            GUI.Label(new Rect(px + 22f * s, py + ph - 28f * s, 636f * s, 20f * s),
                "F10 / Esc: close  |  Screen: " + Screen.width + "x" + Screen.height + "  |  Log: Mods/modloader.log", mutedStyle);
        }
    }
}
