using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using BBModAPI;
using Mono.Cecil;
using Mono.Cecil.Cil;

namespace BBSetup {
    public enum LoaderState { InvalidDir, Clean, Installed, LegacyRuInstalled, ModifiedUnknown }

    public static class Patcher {
        public const string Version = "1.0.0";
        public const string CleanHash = "EDD7989499A1CC1FA035B720D5C50E4CAF819ACA8F7071A6D3E153AA4DC8EA21";

        public static string Sha256(string path) {
            using (var h = SHA256.Create())
            using (var f = File.OpenRead(path))
                return BitConverter.ToString(h.ComputeHash(f)).Replace("-", "");
        }

        static void Check(bool ok, string msg) { if (!ok) throw new Exception(msg); }

        static void EnsureGameClosed(string root) {
            string exe = Path.GetFullPath(Path.Combine(root, "BB.exe"));
            foreach (var p in Process.GetProcessesByName("BB")) {
                using (p) {
                    string procPath = "";
                    try { procPath = p.MainModule.FileName; } catch { continue; }
                    Check(!string.Equals(procPath, exe, StringComparison.OrdinalIgnoreCase),
                        "Сначала закройте Bastard Bonds.");
                }
            }
        }

        public static LoaderState DetectState(string root) {
            if (string.IsNullOrEmpty(root)) return LoaderState.InvalidDir;
            string dir = Path.Combine(root, @"BB_Data\Managed");
            string game = Path.Combine(dir, "Assembly-CSharp.dll");
            if (!File.Exists(Path.Combine(root, "BB.exe")) || !File.Exists(game)) return LoaderState.InvalidDir;
            if (File.Exists(game + ".bbml-original")) return LoaderState.Installed;
            if (File.Exists(game + ".bbru-original")) return LoaderState.LegacyRuInstalled;
            return Sha256(game) == CleanHash ? LoaderState.Clean : LoaderState.ModifiedUnknown;
        }

        public static void VerifyPayload(string baseDir) {
            Check(File.Exists(Path.Combine(baseDir, "BBModLoader.dll")), "Отсутствует BBModLoader.dll. Распакуйте архив целиком.");
            Check(File.Exists(Path.Combine(baseDir, "Mono.Cecil.dll")), "Отсутствует Mono.Cecil.dll. Распакуйте архив целиком.");
        }

        public static string Install(string root, string baseDir, bool copyBuiltinMods) {
            root = Path.GetFullPath(root);
            EnsureGameClosed(root);
            VerifyPayload(baseDir);

            string dir = Path.Combine(root, @"BB_Data\Managed");
            string game = Path.Combine(dir, "Assembly-CSharp.dll");
            string backup = game + ".bbml-original";
            string stamp = game + ".bbml-sha256";
            string loaderDll = Path.Combine(dir, "BBModLoader.dll");
            string legacyBackup = game + ".bbru-original";
            string legacyStamp = game + ".bbru-sha256";
            string legacyDll = Path.Combine(dir, "BBRussian.dll");
            string legacyTsv = Path.Combine(dir, "BBRussian.tsv");
            string legacyHelp = Path.Combine(dir, "BBRU_Help");

            LoaderState state = DetectState(root);
            Check(state != LoaderState.InvalidDir, "Укажите папку с BB.exe.");
            Check(state != LoaderState.ModifiedUnknown,
                "Assembly-CSharp.dll изменён неизвестным патчем. Проверьте целостность файлов в Steam.");

            bool migrating = state == LoaderState.LegacyRuInstalled;
            bool updating = state == LoaderState.Installed;
            string sourceOrig = updating ? backup : (migrating ? legacyBackup : game);
            Check(Sha256(sourceOrig) == CleanHash, "Резервная копия отличается от оригинала Steam 1.2.9.");

            if (updating) {
                string curHash = Sha256(game);
                Check(curHash == CleanHash || (File.Exists(stamp) && curHash == File.ReadAllText(stamp).Trim()),
                    "Игра изменена вне загрузчика. Проверьте целостность файлов в Steam или удалите лоадер.");
            }

            // Copy built-in mods first so optional patchers can see Mods/mods.txt
            string targetModsDir = Path.Combine(root, "Mods");
            if (copyBuiltinMods) SyncBuiltinMods(Path.Combine(baseDir, "Mods"), targetModsDir, migrating);

            // Copy manager & loader dependencies alongside BB.exe if run from separate extracted folder
            CopyOptionalFile(Path.Combine(baseDir, "BBModManager.exe"), Path.Combine(root, "BBModManager.exe"));
            CopyOptionalFile(Path.Combine(baseDir, "BBSetup.exe"), Path.Combine(root, "BBSetup.exe"));
            CopyOptionalFile(Path.Combine(baseDir, "Mono.Cecil.dll"), Path.Combine(root, "Mono.Cecil.dll"));

            string temp = Path.Combine(dir, ".bbml-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            string tmpGame = Path.Combine(temp, "Assembly-CSharp.dll");
            string loaderSrc = Path.Combine(baseDir, "BBModLoader.dll");
            bool done = false;
            string savedLoader = null;
            try {
                PatchAssembly(dir, sourceOrig, loaderSrc, targetModsDir, tmpGame);
                string newHash = Sha256(tmpGame);

                if (!updating && !File.Exists(backup)) File.Copy(sourceOrig, backup, true);
                if (File.Exists(loaderDll)) {
                    savedLoader = Path.Combine(temp, "old-loader.dll");
                    File.Move(loaderDll, savedLoader);
                }
                File.Copy(loaderSrc, loaderDll, true);
                File.Replace(tmpGame, game, null);
                File.WriteAllText(stamp, newHash, Encoding.ASCII);
                done = true;

                if (migrating) {
                    TryDelete(legacyBackup);
                    TryDelete(legacyStamp);
                    TryDelete(legacyDll);
                    TryDelete(legacyTsv);
                    if (Directory.Exists(legacyHelp) && (File.GetAttributes(legacyHelp) & FileAttributes.ReparsePoint) == 0) {
                        try { Directory.Delete(legacyHelp, true); } catch { }
                    }
                }
            } finally {
                if (!done && savedLoader != null && File.Exists(savedLoader)) {
                    TryDelete(loaderDll);
                    File.Move(savedLoader, loaderDll);
                }
                if (!done && !updating && !migrating) TryDelete(backup);
                try { Directory.Delete(temp, true); } catch { }
            }

            if (migrating) return "Выполнена миграция с BastardBonds-RU на ModLoader " + Version + ".";
            return updating ? "ModLoader обновлён до " + Version + "." : "ModLoader " + Version + " установлен.";
        }

        public static string Remove(string root) {
            root = Path.GetFullPath(root);
            EnsureGameClosed(root);
            string dir = Path.Combine(root, @"BB_Data\Managed");
            string game = Path.Combine(dir, "Assembly-CSharp.dll");
            string backup = game + ".bbml-original";
            string stamp = game + ".bbml-sha256";
            string loaderDll = Path.Combine(dir, "BBModLoader.dll");
            Check(File.Exists(backup), "Резервная копия ModLoader не найдена.");
            Check(Sha256(backup) == CleanHash, "Резервная копия повреждена.");

            string temp = Path.Combine(dir, ".bbml-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            try {
                string tmp = Path.Combine(temp, "orig.dll");
                File.Copy(backup, tmp, true);
                File.Replace(tmp, game, null);
            } finally {
                try { Directory.Delete(temp, true); } catch { }
            }
            TryDelete(backup);
            TryDelete(stamp);
            TryDelete(loaderDll);
            return "Оригинал Assembly-CSharp.dll восстановлен. Папка Mods/ сохранена.";
        }

        static void CopyOptionalFile(string src, string dst) {
            try {
                if (!File.Exists(src)) return;
                if (string.Equals(Path.GetFullPath(src), Path.GetFullPath(dst), StringComparison.OrdinalIgnoreCase)) return;
                File.Copy(src, dst, true);
            } catch { }
        }

        static void TryDelete(string path) {
            try { if (File.Exists(path)) File.Delete(path); } catch { }
        }

        static void SyncBuiltinMods(string srcModsDir, string dstModsDir, bool migrating) {
            if (!Directory.Exists(srcModsDir)) return;
            if (!Directory.Exists(dstModsDir)) Directory.CreateDirectory(dstModsDir);
            foreach (string modDir in Directory.GetDirectories(srcModsDir)) {
                string id = Path.GetFileName(modDir);
                if (!File.Exists(Path.Combine(modDir, "mod.json"))) continue;
                string dst = Path.Combine(dstModsDir, id);
                CopyDirPreserveConfig(modDir, dst);
            }
            string listPath = Path.Combine(dstModsDir, "mods.txt");
            if (!File.Exists(listPath)) {
                var defaults = new List<string>();
                foreach (string d in new[] { "ru-localization", "borderless", "background" }) {
                    if (File.Exists(Path.Combine(Path.Combine(dstModsDir, d), "mod.json")))
                        defaults.Add(d);
                }
                File.WriteAllLines(listPath, defaults.ToArray(), Encoding.UTF8);
            } else if (migrating) {
                var lines = File.ReadAllLines(listPath, Encoding.UTF8).Select(x => x.Trim()).Where(x => x.Length > 0).ToList();
                if (!lines.Any(x => string.Equals(x, "ru-localization", StringComparison.OrdinalIgnoreCase))) {
                    lines.Insert(0, "ru-localization");
                    File.WriteAllLines(listPath, lines.ToArray(), Encoding.UTF8);
                }
            }
        }

        static void CopyDirPreserveConfig(string src, string dst) {
            if (!Directory.Exists(dst)) Directory.CreateDirectory(dst);
            foreach (string file in Directory.GetFiles(src)) {
                string name = Path.GetFileName(file);
                string target = Path.Combine(dst, name);
                if (string.Equals(name, "config.ini", StringComparison.OrdinalIgnoreCase) && File.Exists(target)) continue;
                File.Copy(file, target, true);
            }
            foreach (string sub in Directory.GetDirectories(src)) {
                CopyDirPreserveConfig(sub, Path.Combine(dst, Path.GetFileName(sub)));
            }
        }

        static List<ModManifest> EnabledMods(string modsDir) {
            var res = new List<ModManifest>();
            if (!Directory.Exists(modsDir)) return res;
            var all = new List<ModManifest>();
            foreach (string dir in Directory.GetDirectories(modsDir)) {
                if (!File.Exists(Path.Combine(dir, "mod.json"))) continue;
                try { all.Add(ModManifest.Load(dir)); } catch { }
            }
            string listPath = Path.Combine(modsDir, "mods.txt");
            if (!File.Exists(listPath)) return all;
            var enabled = File.ReadAllLines(listPath, Encoding.UTF8)
                .Select(l => l.Trim())
                .Where(l => l.Length > 0 && l[0] != '#' && l[0] != ';')
                .ToList();
            List<string> unused;
            return ModManifest.Sort(all, enabled, out unused);
        }

        static void PatchAssembly(string managedDir, string origPath, string loaderDllPath, string modsDir, string outPath) {
            int textMeshHooks = 0;
            int nameRegexHooks = 0;
            using (var resolver = new DefaultAssemblyResolver()) {
                resolver.AddSearchDirectory(managedDir);
                resolver.AddSearchDirectory(Path.GetDirectoryName(loaderDllPath));
                using (var mod = ModuleDefinition.ReadModule(origPath, new ReaderParameters { AssemblyResolver = resolver }))
                using (var ldr = ModuleDefinition.ReadModule(loaderDllPath)) {
                    var boot = mod.ImportReference(ldr.GetType("BBModAPI.ModLoader").Methods.Single(m => m.Name == "Boot"));
                    var display = ldr.GetType("BBModAPI.DisplayHost").Methods.ToDictionary(m => m.Name, m => mod.ImportReference(m));
                    var ev = ldr.GetType("BBModAPI.ModEvents").Methods.ToDictionary(m => m.Name, m => mod.ImportReference(m));

                    // 1. Bootstrap loader at the very start of Initialize::Start
                    var initStart = mod.GetType("Initialize").Methods.Single(m => m.Name == "Start");
                    initStart.Body.GetILProcessor().InsertBefore(initStart.Body.Instructions[0], Instruction.Create(OpCodes.Call, boot));

                    // 2. Display / Input / Name regex hooks (preserving v1.0.3 ScreenPointToRay fix!)
                    foreach (var type in mod.GetTypes()) {
                        string owner = type.FullName.Split('/')[0];
                        if (owner == "tk2dCamera") {
                            var update = type.Methods.Single(m => m.Name == "UpdateCameraMatrix");
                            var il = update.Body.GetILProcessor();
                            foreach (var read in update.Body.Instructions.Where(x => x.OpCode == OpCodes.Ldfld &&
                                x.Operand.ToString().Contains("tk2dCameraSettings::rect")).ToArray())
                                il.InsertAfter(read, il.Create(OpCodes.Call, display["Fit"]));
                        }
                        if (type.Namespace.Length != 0 || owner.StartsWith("tk2d") || owner == "MapEditor" || owner == "MapCreation")
                            continue;
                        foreach (var method in type.Methods.Where(m => m.HasBody)) {
                            var il = method.Body.GetILProcessor();
                            for (int i = 0; i < method.Body.Instructions.Count; i++) {
                                var ins = method.Body.Instructions[i];
                                if ((owner == "CharacterCreation3" || owner == "CharacterCreationLight") &&
                                    ins.OpCode == OpCodes.Ldstr && (string)ins.Operand == "[^a-zA-Z]") {
                                    il.InsertAfter(ins, il.Create(OpCodes.Call, ev["FilterNamePattern"]));
                                    nameRegexHooks++;
                                    i++;
                                    continue;
                                }
                                var mr = ins.Operand as MethodReference;
                                if (mr == null) continue;
                                string key = null;
                                switch (mr.DeclaringType.FullName + "." + mr.Name) {
                                    case "UnityEngine.Screen.SetResolution": key = "Resolution"; break;
                                    case "UnityEngine.Screen.get_fullScreen": key = "FullScreen"; break;
                                    case "UnityEngine.Screen.get_width": key = "Width"; break;
                                    case "UnityEngine.Screen.get_height": key = "Height"; break;
                                    case "UnityEngine.Input.get_mousePosition":
                                        var next = ins.Next;
                                        while (next != null && next.OpCode == OpCodes.Nop) next = next.Next;
                                        var consumer = next == null ? null : next.Operand as MethodReference;
                                        if (consumer != null && consumer.DeclaringType.FullName == "UnityEngine.Camera" &&
                                            consumer.Name == "ScreenPointToRay") break;
                                        key = "Mouse";
                                        break;
                                    case "UnityEngine.Camera.WorldToScreenPoint": key = "Project"; break;
                                }
                                if (key != null) { ins.OpCode = OpCodes.Call; ins.Operand = display[key]; }
                            }
                        }
                    }
                    Check(nameRegexHooks == 2, "Не найдены оба поля проверки имени героя.");

                    // 3. PixelGUI label / message panel translation hooks
                    foreach (var fn in mod.GetType("PixelGUI").Methods.Where(m => m.Name == "MakeScrollLabel" || m.Name == "MakeLabel")) {
                        var il = fn.Body.GetILProcessor();
                        var first = fn.Body.Instructions[0];
                        il.InsertBefore(first, il.Create(OpCodes.Ldarg_3));
                        il.InsertBefore(first, il.Create(OpCodes.Call, ev["Translate"]));
                        il.InsertBefore(first, il.Create(OpCodes.Starg, fn.Parameters[2]));
                    }
                    var panel = mod.GetType("PixelGUI").Methods.Single(m => m.Name == "MakeGUIMessagePanel");
                    var pil = panel.Body.GetILProcessor();
                    var pstart = panel.Body.Instructions[0];
                    pil.InsertBefore(pstart, pil.Create(OpCodes.Ldarg, panel.Parameters[3]));
                    pil.InsertBefore(pstart, pil.Create(OpCodes.Call, ev["Translate"]));
                    pil.InsertBefore(pstart, pil.Create(OpCodes.Starg, panel.Parameters[3]));

                    // 4. TitlePage::OnGUI hook
                    var titleGui = mod.GetType("TitlePage").Methods.Single(m => m.Name == "OnGUI");
                    titleGui.Body.GetILProcessor().InsertBefore(titleGui.Body.Instructions[0], Instruction.Create(OpCodes.Call, ev["TitleGUI"]));

                    // 5. Overworld map & button hooks
                    var owIter = mod.GetType("OverworldScript").NestedTypes.FirstOrDefault(t => t.Name.StartsWith("<CreateMap>"));
                    if (owIter != null) {
                        var om = owIter.Methods.FirstOrDefault(m => m.Name == "MoveNext");
                        if (om != null && om.HasBody) {
                            var oi = om.Body.Instructions;
                            var op = om.Body.GetILProcessor();
                            for (int k = 0; k < oi.Count - 40; k++) {
                                if (oi[k].OpCode == OpCodes.Ldstr && (string)oi[k].Operand == "OverworldMapBase") {
                                    for (int j = k; j < k + 40; j++) {
                                        var mr = oi[j].Operand as MethodReference;
                                        if (mr != null && mr.Name == "set_mesh" && mr.DeclaringType.FullName == "UnityEngine.MeshFilter") {
                                            var mfField = oi[j - 3].Operand as FieldReference;
                                            if (mfField != null) {
                                                op.InsertAfter(oi[j], op.Create(OpCodes.Call, ev["OverworldMapCreated"]));
                                                op.InsertAfter(oi[j], op.Create(OpCodes.Ldfld, mfField));
                                                op.InsertAfter(oi[j], op.Create(OpCodes.Ldarg_0));
                                            }
                                            break;
                                        }
                                    }
                                    break;
                                }
                            }
                            for (int k = 0; k < oi.Count - 8; k++) {
                                if (oi[k].OpCode == OpCodes.Ldstr) {
                                    string nm = oi[k].Operand as string;
                                    if (nm == "Save" || nm == "Party") {
                                        for (int j = k + 1; j <= k + 8; j++) {
                                            if (oi[j].OpCode == OpCodes.Ldc_R4) {
                                                float val = (float)oi[j].Operand;
                                                if ((nm == "Save" && Math.Abs(val - 1.9f) < 0.01f) ||
                                                    (nm == "Party" && Math.Abs(val - 1.6f) < 0.01f)) {
                                                    var call = op.Create(OpCodes.Call, ev["OverworldButtonX"]);
                                                    var ld = op.Create(OpCodes.Ldstr, nm);
                                                    op.InsertAfter(oi[j], call);
                                                    op.InsertAfter(oi[j], ld);
                                                    break;
                                                }
                                            }
                                        }
                                    }
                                }
                            }
                        }
                    }

                    // 6. Help screen material hook (F1/H)
                    foreach (string hTypeName in new[] { "MapExplore", "OverworldScript" }) {
                        var hIter = mod.GetType(hTypeName).NestedTypes.FirstOrDefault(t => t.Name.StartsWith("<UpdateHelpPage>"));
                        if (hIter == null) continue;
                        var hMove = hIter.Methods.FirstOrDefault(m => m.Name == "MoveNext");
                        if (hMove == null || !hMove.HasBody) continue;
                        var hi = hMove.Body.Instructions;
                        var hp = hMove.Body.GetILProcessor();
                        for (int k = 0; k < hi.Count; k++) {
                            var mr = hi[k].Operand as MethodReference;
                            if (mr != null && mr.Name == "set_material" && mr.DeclaringType.FullName == "UnityEngine.Renderer") {
                                hp.InsertBefore(hi[k], hp.Create(OpCodes.Call, ev["PatchHelpMaterial"]));
                                k++;
                            }
                        }
                    }

                    // 7. Overworld Save/Party click rects hook
                    var owUpd = mod.GetType("OverworldScript").Methods.FirstOrDefault(m => m.Name == "Update");
                    if (owUpd != null && owUpd.HasBody) {
                        var ui = owUpd.Body.Instructions;
                        for (int k = 0; k < ui.Count - 5; k++) {
                            if (ui[k].OpCode == OpCodes.Ldc_R4 && ui[k + 4].OpCode == OpCodes.Newobj &&
                                ui[k + 4].Operand.ToString().Contains("UnityEngine.Rect::.ctor")) {
                                float x = (float)ui[k].Operand, y = (float)ui[k + 1].Operand;
                                float w = (float)ui[k + 2].Operand, h = (float)ui[k + 3].Operand;
                                int which = -1;
                                if (Math.Abs(x - 1200f) < 1f && Math.Abs(y) < 1f && Math.Abs(w - 80f) < 1f && Math.Abs(h - 36f) < 1f) which = 0;
                                else if (Math.Abs(x - 1100f) < 1f && Math.Abs(y) < 1f && Math.Abs(w - 100f) < 1f && Math.Abs(h - 36f) < 1f) which = 1;
                                if (which >= 0) {
                                    ui[k].OpCode = OpCodes.Ldc_I4; ui[k].Operand = which;
                                    ui[k + 1].OpCode = OpCodes.Call; ui[k + 1].Operand = ev["OverworldButtonRect"];
                                    ui[k + 2].OpCode = OpCodes.Nop; ui[k + 2].Operand = null;
                                    ui[k + 3].OpCode = OpCodes.Nop; ui[k + 3].Operand = null;
                                    ui[k + 4].OpCode = OpCodes.Nop; ui[k + 4].Operand = null;
                                }
                            }
                        }
                    }

                    // 8. TextMesh set_text / get_text hooks
                    foreach (var type in mod.GetTypes()) {
                        foreach (var m in type.Methods.Where(x => x.HasBody)) {
                            foreach (var ins in m.Body.Instructions) {
                                var target = ins.Operand as MethodReference;
                                if (target == null || target.DeclaringType.FullName != "UnityEngine.TextMesh" ||
                                    (target.Name != "set_text" && target.Name != "get_text")) continue;
                                ins.OpCode = OpCodes.Call;
                                ins.Operand = target.Name == "set_text" ? ev["SetText"] : ev["GetText"];
                                textMeshHooks++;
                            }
                        }
                    }
                    Check(textMeshHooks > 0, "Не найдены вызовы TextMesh.");

                    // 9. Optional pre-launch Mono.Cecil patchers declared by enabled mods ("patcher": "MyPatch.dll")
                    foreach (var m in EnabledMods(modsDir)) {
                        if (string.IsNullOrEmpty(m.Patcher)) continue;
                        string pPath = Path.Combine(m.Dir, m.Patcher);
                        Check(File.Exists(pPath), "Мод " + m.Id + ": не найден patcher DLL " + m.Patcher);
                        try {
                            Assembly pAsm = Assembly.LoadFrom(pPath);
                            MethodInfo apply = pAsm.GetTypes()
                                .Select(t => t.GetMethod("Apply", BindingFlags.Public | BindingFlags.Static, null, new[] { typeof(ModuleDefinition) }, null))
                                .FirstOrDefault(mi => mi != null);
                            Check(apply != null, "Не найден public static void Apply(ModuleDefinition) в " + m.Patcher);
                            apply.Invoke(null, new object[] { mod });
                        } catch (Exception ex) {
                            throw new Exception("Ошибка pre-launch patcher мода '" + m.Id + "': " +
                                (ex.InnerException != null ? ex.InnerException.Message : ex.Message));
                        }
                    }

                    mod.Write(outPath);
                }
            }
            using (var check = ModuleDefinition.ReadModule(outPath)) {
                Check(check.AssemblyReferences.Any(r => r.Name == "BBModLoader"), "Проверка ссылки на BBModLoader не пройдена.");
            }
        }
    }
}
