using BBModAPI;
using UnityEngine;

namespace HelloMod {
    public sealed class Main : IBBMod {
        ModContext ctx;
        int presses;

        public void OnLoad(ModContext context) {
            ctx = context;
            string greeting = ctx.Config.GetString("greeting", "Hello from Bastard Bonds ModLoader!");
            ctx.Log.Info(greeting);
            if (!ctx.Assets.Exists("config.ini")) {
                ctx.Config.Set("greeting", greeting);
                ctx.Config.Save();
            }
            ctx.RegisterHotkey(KeyCode.F8, OnF8);
            ModEvents.OnSceneLoaded += OnScene;
        }

        public void OnUnload() {
            ModEvents.OnSceneLoaded -= OnScene;
        }

        void OnScene(int level, string name) {
            ctx.Log.Info("Scene loaded: " + level + " (" + name + ")");
        }

        void OnF8() {
            presses++;
            ctx.Log.Info("F8 pressed " + presses + " time(s).");
        }
    }
}
