using System;
using System.Runtime.InteropServices;
using System.Text;
using BBModAPI;
using UnityEngine;

namespace BorderlessMod {
    public sealed class Main : IBBMod {
        const int GWL_STYLE = -16;
        const int GWL_EXSTYLE = -20;
        const uint WS_CAPTION = 0x00C00000;
        const uint WS_THICKFRAME = 0x00040000;
        const uint WS_MINIMIZEBOX = 0x00020000;
        const uint WS_MAXIMIZEBOX = 0x00010000;
        const uint WS_SYSMENU = 0x00080000;
        const uint WS_OVERLAPPEDWINDOW = 0x00CF0000;
        const uint WS_POPUP = 0x80000000;
        const uint WS_VISIBLE = 0x10000000;
        const uint WS_EX_DLGMODALFRAME = 0x00000001;
        const uint WS_EX_WINDOWEDGE = 0x00000100;
        const uint WS_EX_CLIENTEDGE = 0x00000200;
        const uint WS_EX_STATICEDGE = 0x00020000;
        const uint SWP_NOACTIVATE = 0x0010;
        const uint SWP_FRAMECHANGED = 0x0020;
        const uint SWP_SHOWWINDOW = 0x0040;
        const uint SWP_NOSENDCHANGING = 0x0400;
        const uint MONITOR_DEFAULTTONEAREST = 2;

        delegate bool EnumWindowsProc(IntPtr hwnd, IntPtr lParam);

        [StructLayout(LayoutKind.Sequential)]
        struct RECT { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        struct MONITORINFO {
            public uint cbSize;
            public RECT rcMonitor;
            public RECT rcWork;
            public uint dwFlags;
        }

        [DllImport("kernel32.dll")] static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] static extern bool EnumWindows(EnumWindowsProc cb, IntPtr lParam);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassNameW(IntPtr hwnd, StringBuilder buf, int max);
        [DllImport("user32.dll")] static extern int GetWindowLongW(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern int SetWindowLongW(IntPtr hwnd, int index, int value);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int cx, int cy, uint flags);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out RECT rect);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfoW(IntPtr mon, ref MONITORINFO info);

        ModContext ctx;
        bool startBorderless = true;
        bool bootApplied;
        bool active;
        int winW = 1280, winH = 720;
        float nextCheckTime;
        int lastLoggedStyle = -1;
        IntPtr cachedHwnd;
        int savedStyle, savedExStyle;
        bool hasSavedStyle;

        public void OnLoad(ModContext context) {
            ctx = context;
            startBorderless = ctx.Config.GetBool("startBorderless", true);
            winW = ctx.Config.GetInt("windowWidth", 1280);
            winH = ctx.Config.GetInt("windowHeight", 720);
            if (winW < 640) winW = 1280;
            if (winH < 480) winH = 720;
            if (!ctx.Assets.Exists("config.ini")) {
                ctx.Config.Set("startBorderless", startBorderless);
                ctx.Config.Set("windowWidth", winW);
                ctx.Config.Set("windowHeight", winH);
                try { ctx.Config.Save(); } catch { }
            }

            ModEvents.OnResolutionRequest += OnResolution;
            ModEvents.OnQueryFullScreen += OnQueryFullScreen;
            ModEvents.OnLateUpdate += OnLateUpdate;
            ctx.RegisterHotkey(KeyCode.F11, Toggle);
            ctx.Log.Info("Ready (startBorderless=" + startBorderless + ", F11 toggles borderless/windowed).");
        }

        public void OnUnload() {
            ModEvents.OnResolutionRequest -= OnResolution;
            ModEvents.OnQueryFullScreen -= OnQueryFullScreen;
            ModEvents.OnLateUpdate -= OnLateUpdate;
            if (active) ApplyWindowed();
        }

        void Toggle() {
            if (active) ApplyWindowed();
            else ApplyBorderless();
        }

        void OnQueryFullScreen(ref bool full) {
            if (active) full = true;
        }

        void OnResolution(ref int w, ref int h, ref bool full, ref bool handled) {
            handled = true;
            if (!bootApplied && startBorderless) {
                bootApplied = true;
                ApplyBorderless();
                return;
            }
            bootApplied = true;
            if (full) ApplyBorderless();
            else ApplyWindowed();
        }

        void ApplyBorderless() {
            IntPtr hwnd = FindGameWindow();
            RECT r = GetMonitorRect(hwnd, false);
            int mw = r.Right - r.Left;
            int mh = r.Bottom - r.Top;
            if (mw < 640 || mh < 480) {
                mw = DisplayHost.DesktopWidth;
                mh = DisplayHost.DesktopHeight;
                r.Left = 0; r.Top = 0;
            }
            active = true;
            if (Screen.width != mw || Screen.height != mh || Screen.fullScreen)
                Screen.SetResolution(mw, mh, false);
            lastLoggedStyle = -1;
            nextCheckTime = Time.realtimeSinceStartup + 0.15f;
            ApplyBorderlessStyle(hwnd, r.Left, r.Top, mw, mh, false);
        }

        void ApplyWindowed() {
            active = false;
            nextCheckTime = 0f;
            lastLoggedStyle = -1;
            IntPtr hwnd = FindGameWindow();
            int w = winW, h = winH;
            RECT work = GetMonitorRect(hwnd, true);
            int availW = work.Right - work.Left;
            int availH = work.Bottom - work.Top;
            if (availW >= 800 && w > availW) w = availW;
            if (availH >= 600 && h > availH) h = availH;
            Screen.SetResolution(w, h, false);
            if (hwnd != IntPtr.Zero) {
                int st = hasSavedStyle ? savedStyle : (int)(WS_OVERLAPPEDWINDOW | WS_VISIBLE);
                int ex = hasSavedStyle ? savedExStyle : 0;
                SetWindowLongW(hwnd, GWL_STYLE, st);
                SetWindowLongW(hwnd, GWL_EXSTYLE, ex);
                int x = work.Left + Math.Max(0, (availW - w) / 2);
                int y = work.Top + Math.Max(0, (availH - h) / 2);
                SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, SWP_FRAMECHANGED | SWP_SHOWWINDOW);
            }
            if (ctx != null) ctx.Log.Info("Windowed " + w + "x" + h);
        }

        void ApplyBorderlessStyle(IntPtr hwnd, int x, int y, int w, int h, bool skipChanging) {
            if (hwnd == IntPtr.Zero) return;
            int curStyle = GetWindowLongW(hwnd, GWL_STYLE);
            int curEx = GetWindowLongW(hwnd, GWL_EXSTYLE);
            if (!hasSavedStyle) {
                savedStyle = curStyle;
                savedExStyle = curEx;
                hasSavedStyle = true;
            }
            uint strip = WS_CAPTION | WS_THICKFRAME | WS_MINIMIZEBOX | WS_MAXIMIZEBOX | WS_SYSMENU;
            uint stripEx = WS_EX_DLGMODALFRAME | WS_EX_WINDOWEDGE | WS_EX_CLIENTEDGE | WS_EX_STATICEDGE;
            int newStyle = (int)(((uint)curStyle & ~strip) | WS_POPUP | WS_VISIBLE);
            int newEx = (int)((uint)curEx & ~stripEx);
            RECT curRect;
            bool rectOk = GetWindowRect(hwnd, out curRect) &&
                curRect.Left == x && curRect.Top == y &&
                (curRect.Right - curRect.Left) == w && (curRect.Bottom - curRect.Top) == h;
            if (curStyle != newStyle || curEx != newEx || !rectOk) {
                SetWindowLongW(hwnd, GWL_STYLE, newStyle);
                SetWindowLongW(hwnd, GWL_EXSTYLE, newEx);
                uint flags = SWP_FRAMECHANGED | SWP_NOACTIVATE | SWP_SHOWWINDOW | (skipChanging ? SWP_NOSENDCHANGING : 0u);
                SetWindowPos(hwnd, IntPtr.Zero, x, y, w, h, flags);
                int after = GetWindowLongW(hwnd, GWL_STYLE);
                if (after != lastLoggedStyle && ctx != null) {
                    lastLoggedStyle = after;
                    ctx.Log.Info("Borderless " + w + "x" + h + " at (" + x + "," + y + ") screen=" +
                        Screen.width + "x" + Screen.height + " style 0x" +
                        curStyle.ToString("X8") + " -> 0x" + after.ToString("X8"));
                }
            }
        }

        void OnLateUpdate() {
            if (!active) return;
            float now = Time.realtimeSinceStartup;
            if (now < nextCheckTime) return;
            nextCheckTime = now + 0.25f;
            IntPtr hwnd = FindGameWindow();
            if (hwnd == IntPtr.Zero) return;
            RECT r = GetMonitorRect(hwnd, false);
            int mw = r.Right - r.Left;
            int mh = r.Bottom - r.Top;
            if (mw >= 640 && mh >= 480) ApplyBorderlessStyle(hwnd, r.Left, r.Top, mw, mh, true);
        }

        IntPtr FindGameWindow() {
            if (cachedHwnd != IntPtr.Zero) return cachedHwnd;
            uint myPid = GetCurrentProcessId();
            IntPtr found = IntPtr.Zero;
            var sb = new StringBuilder(64);
            EnumWindows(delegate(IntPtr hwnd, IntPtr lp) {
                uint pid;
                GetWindowThreadProcessId(hwnd, out pid);
                if (pid != myPid) return true;
                sb.Length = 0;
                GetClassNameW(hwnd, sb, sb.Capacity);
                if (sb.ToString() == "UnityWndClass") { found = hwnd; return false; }
                return true;
            }, IntPtr.Zero);
            cachedHwnd = found;
            return found;
        }

        static RECT GetMonitorRect(IntPtr hwnd, bool workArea) {
            var mi = new MONITORINFO();
            mi.cbSize = (uint)Marshal.SizeOf(typeof(MONITORINFO));
            IntPtr mon = MonitorFromWindow(hwnd, MONITOR_DEFAULTTONEAREST);
            if (mon != IntPtr.Zero && GetMonitorInfoW(mon, ref mi))
                return workArea ? mi.rcWork : mi.rcMonitor;
            return new RECT();
        }
    }
}
