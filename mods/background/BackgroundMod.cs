using BBModAPI;
using UnityEngine;

namespace BackgroundMod {
    public sealed class Main : IBBMod {
        bool prev;
        public void OnLoad(ModContext ctx) {
            prev = Application.runInBackground;
            Application.runInBackground = true;
            ctx.Log.Info("Application.runInBackground = true (was " + prev + ").");
        }
        public void OnUnload() {
            Application.runInBackground = prev;
        }
    }
}
