using BBModAPI;
using UnityEngine;

namespace RuLocalizationMod {
    public sealed class Main : IBBMod {
        public void OnLoad(ModContext ctx) {
            Russian.ModDir = ctx.ModDir;
            Russian.Log = ctx.Log;

            ModEvents.OnTitleGUI += HandleTitleGUI;
            ModEvents.OnTextTranslate += HandleTranslate;
            ModEvents.OnTextMeshSet += HandleTextMeshSet;
            ModEvents.OnTextMeshGet += HandleTextMeshGet;
            ModEvents.OnHelpMaterial += HandleHelpMaterial;
            ModEvents.OnOverworldMapCreated += HandleOverworldMap;
            ModEvents.OnOverworldButtonRect += HandleOverworldRect;
            ModEvents.OnOverworldButtonX += HandleOverworldButtonX;
            ModEvents.OnNameCharRegex += HandleNameRegex;

            ctx.Log.Info("Russian localization ready (F2 in title menu toggles RU/EN). Enabled=" + Russian.Enabled);
        }

        public void OnUnload() {
            ModEvents.OnTitleGUI -= HandleTitleGUI;
            ModEvents.OnTextTranslate -= HandleTranslate;
            ModEvents.OnTextMeshSet -= HandleTextMeshSet;
            ModEvents.OnTextMeshGet -= HandleTextMeshGet;
            ModEvents.OnHelpMaterial -= HandleHelpMaterial;
            ModEvents.OnOverworldMapCreated -= HandleOverworldMap;
            ModEvents.OnOverworldButtonRect -= HandleOverworldRect;
            ModEvents.OnOverworldButtonX -= HandleOverworldButtonX;
            ModEvents.OnNameCharRegex -= HandleNameRegex;
        }

        static void HandleTitleGUI() { Russian.Menu(); }
        static void HandleTranslate(ref string text) { text = Russian.Prepare(text); }
        static bool HandleTextMeshSet(TextMesh mesh, string text) { Russian.Set(mesh, text); return true; }
        static bool HandleTextMeshGet(TextMesh mesh, ref string text) { text = Russian.Get(mesh); return true; }
        static void HandleHelpMaterial(ref Material m) { m = Russian.PatchHelp(m); }
        static void HandleOverworldMap(MeshFilter mf) { Russian.AttachMapLabels(mf); }
        static void HandleOverworldRect(int which, ref Rect r) {
            if (Russian.Enabled) r = Russian.OverworldRect(which);
        }
        static void HandleOverworldButtonX(string name, ref float x) {
            if (!Russian.Enabled) return;
            if (name == "Save") x = 1.78f;
            else if (name == "Party") x = 1.28f;
        }
        static void HandleNameRegex(ref string pattern) {
            if (Russian.Enabled && pattern == "[^a-zA-Z]") pattern = "[^a-zA-ZА-Яа-яЁё]";
        }
    }
}
