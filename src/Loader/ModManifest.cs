using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace BBModAPI {
    // Pure .NET 2.0 manifest model & dependency sorter (zero UnityEngine dependency).
    // Shared by BBModLoader.dll (in-game), BBSetup.exe (CLI), and BBModManager.exe (GUI).
    public sealed class ModManifest {
        public string Id = "";
        public string Name = "";
        public string Version = "1.0.0";
        public string Author = "";
        public string Description = "";
        public string Entry = "";
        public string EntryType = "";
        public string Patcher = "";
        public string GameVersion = "1.2.9";
        public List<string> Requires = new List<string>();
        public List<string> LoadAfter = new List<string>();
        public string Dir = "";

        public static ModManifest Load(string dir) {
            string path = Path.Combine(dir, "mod.json");
            var obj = MiniJson.ParseObject(File.ReadAllText(path, Encoding.UTF8));
            var m = new ModManifest();
            m.Dir = Path.GetFullPath(dir);
            m.Id = Str(obj, "id", Path.GetFileName(dir));
            m.Name = Str(obj, "name", m.Id);
            m.Version = Str(obj, "version", "1.0.0");
            m.Author = Str(obj, "author", "");
            m.Description = Str(obj, "description", "");
            m.Entry = Str(obj, "entry", "");
            m.EntryType = Str(obj, "entryType", "");
            m.Patcher = Str(obj, "patcher", "");
            m.GameVersion = Str(obj, "gameVersion", "1.2.9");
            m.Requires = Arr(obj, "requires");
            m.LoadAfter = Arr(obj, "loadAfter");
            if (m.Id.Length == 0) throw new FormatException("mod.json is missing 'id'.");
            if (m.Entry.Length == 0 && m.Patcher.Length == 0)
                throw new FormatException("mod.json must define 'entry' or 'patcher'.");
            return m;
        }

        static string Str(Dictionary<string, object> d, string key, string fallback) {
            object v;
            if (d.TryGetValue(key, out v) && v is string) return ((string)v).Trim();
            return fallback;
        }

        static List<string> Arr(Dictionary<string, object> d, string key) {
            object v;
            var res = new List<string>();
            if (d.TryGetValue(key, out v) && v is List<string>) {
                foreach (string s in (List<string>)v)
                    if (!string.IsNullOrEmpty(s)) res.Add(s.Trim());
            }
            return res;
        }

        public static List<ModManifest> Sort(List<ModManifest> manifests, List<string> enabledOrder, out List<string> sortErrors) {
            sortErrors = new List<string>();
            var byId = new Dictionary<string, ModManifest>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in manifests) {
                if (byId.ContainsKey(m.Id)) {
                    sortErrors.Add("Duplicate mod id: " + m.Id);
                    continue;
                }
                byId[m.Id] = m;
            }

            var selected = new List<ModManifest>();
            if (enabledOrder != null) {
                var seen = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (string id in enabledOrder) {
                    ModManifest m;
                    if (byId.TryGetValue(id, out m) && !seen.ContainsKey(m.Id)) { seen[m.Id] = true; selected.Add(m); }
                }
            } else {
                selected.AddRange(byId.Values);
                selected.Sort(delegate(ModManifest a, ModManifest b) {
                    return string.Compare(a.Id, b.Id, StringComparison.OrdinalIgnoreCase);
                });
            }

            var activeIds = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in selected) activeIds[m.Id] = true;

            bool changed = true;
            while (changed) {
                changed = false;
                for (int i = selected.Count - 1; i >= 0; i--) {
                    var m = selected[i];
                    foreach (string req in m.Requires) {
                        if (!activeIds.ContainsKey(req)) {
                            sortErrors.Add(m.Id + " requires missing/disabled mod '" + req + "'.");
                            activeIds.Remove(m.Id);
                            selected.RemoveAt(i);
                            changed = true;
                            break;
                        }
                    }
                }
            }

            var orderIndex = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (int i = 0; i < selected.Count; i++) orderIndex[selected[i].Id] = i;

            var indeg = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            var nexts = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (var m in selected) {
                indeg[m.Id] = 0;
                nexts[m.Id] = new List<string>();
            }
            foreach (var m in selected) {
                var all = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
                foreach (string d in m.Requires) if (activeIds.ContainsKey(d)) all[d] = true;
                foreach (string d in m.LoadAfter) if (activeIds.ContainsKey(d)) all[d] = true;
                foreach (string d in all.Keys) {
                    if (string.Equals(d, m.Id, StringComparison.OrdinalIgnoreCase)) continue;
                    nexts[d].Add(m.Id);
                    indeg[m.Id]++;
                }
            }

            var ready = new List<ModManifest>();
            foreach (var m in selected) if (indeg[m.Id] == 0) ready.Add(m);
            var sorted = new List<ModManifest>();
            while (ready.Count > 0) {
                ready.Sort(delegate(ModManifest a, ModManifest b) {
                    return orderIndex[a.Id].CompareTo(orderIndex[b.Id]);
                });
                var cur = ready[0];
                ready.RemoveAt(0);
                sorted.Add(cur);
                foreach (string nxt in nexts[cur.Id]) {
                    indeg[nxt]--;
                    if (indeg[nxt] == 0) {
                        foreach (var cand in selected) {
                            if (string.Equals(cand.Id, nxt, StringComparison.OrdinalIgnoreCase)) { ready.Add(cand); break; }
                        }
                    }
                }
            }
            if (sorted.Count < selected.Count) {
                sortErrors.Add("Circular loadAfter/requires dependency detected; remaining mods loaded in listed order.");
                foreach (var m in selected) {
                    if (!sorted.Contains(m)) sorted.Add(m);
                }
            }
            return sorted;
        }
    }
}
