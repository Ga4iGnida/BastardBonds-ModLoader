using System;
using System.Runtime.InteropServices;
using UnityEngine;

namespace BBModAPI {
    // Fixed 1280x720 logical canvas scaled uniformly inside any 16:9 / 4:3 / QHD viewport.
    // Unity cameras (ScreenPointToRay) always keep physical screen pixels.
    public static class DisplayHost {
        static int desktopW, desktopH;

        [DllImport("user32.dll")]
        static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")]
        static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")]
        static extern int GetDeviceCaps(IntPtr dc, int index);

        public static int DesktopWidth { get { EnsureDesktop(); return desktopW; } }
        public static int DesktopHeight { get { EnsureDesktop(); return desktopH; } }
        static float Scale { get { return Mathf.Min(Screen.width / 1280f, Screen.height / 720f); } }

        static void EnsureDesktop() {
            if (desktopW > 0 && desktopH > 0) return;
            desktopW = Screen.currentResolution.width;
            desktopH = Screen.currentResolution.height;
            IntPtr dc = GetDC(IntPtr.Zero);
            if (dc != IntPtr.Zero) {
                try {
                    int x = GetDeviceCaps(dc, 118); // DESKTOPHORZRES
                    int y = GetDeviceCaps(dc, 117); // DESKTOPVERTRES
                    if (x >= 800 && y >= 600) { desktopW = x; desktopH = y; }
                } finally { ReleaseDC(IntPtr.Zero, dc); }
            }
        }

        public static int Width() { return 1280; }
        public static int Height() { return 720; }

        public static Vector3 Logical(Vector3 p) {
            float s = Scale;
            return new Vector3((p.x - Screen.width * 0.5f) / s + 640f, (p.y - Screen.height * 0.5f) / s + 360f, p.z);
        }

        public static Vector3 Mouse() { return Logical(Input.mousePosition); }
        public static Vector3 Project(Camera camera, Vector3 position) { return Logical(camera.WorldToScreenPoint(position)); }

        public static Rect Fit(Rect r) {
            float w = 1280f * Scale / Screen.width;
            float h = 720f * Scale / Screen.height;
            return new Rect((1f - w) * 0.5f + r.x * w, (1f - h) * 0.5f + r.y * h, r.width * w, r.height * h);
        }

        public static bool FullScreen() {
            bool full = Screen.fullScreen;
            ModEvents.RaiseQueryFullScreen(ref full);
            return full;
        }

        public static void Resolution(int w, int h, bool full) {
            ModLoader.EnsureRunner();
            EnsureDesktop();
            if (ModEvents.RaiseResolutionRequest(ref w, ref h, ref full)) return;
            if (full && desktopW >= 800 && desktopH >= 600) { w = desktopW; h = desktopH; }
            else if (!full && desktopW < 1280) { w = desktopW; h = Mathf.Min(desktopH, 720); }
            Screen.SetResolution(w, h, full);
        }

        public static void DrawLetterbox() {
            if (Event.current.type != EventType.Repaint) return;
            Color old = GUI.color;
            GUI.color = Color.black;
            Rect r = Fit(new Rect(0, 0, 1, 1));
            float x = r.x * Screen.width, y = r.y * Screen.height;
            if (y > 0f) {
                GUI.DrawTexture(new Rect(0, 0, Screen.width, y), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(0, Screen.height - y, Screen.width, y), Texture2D.whiteTexture);
            }
            if (x > 0f) {
                GUI.DrawTexture(new Rect(0, 0, x, Screen.height), Texture2D.whiteTexture);
                GUI.DrawTexture(new Rect(Screen.width - x, 0, x, Screen.height), Texture2D.whiteTexture);
            }
            GUI.color = old;
        }

        public static Matrix4x4 Matrix() {
            float s = Scale;
            return Matrix4x4.TRS(new Vector3(Screen.width * 0.5f - 640f * s, Screen.height * 0.5f - 360f * s, 0f),
                Quaternion.identity, new Vector3(s, s, 1f));
        }
    }
}
