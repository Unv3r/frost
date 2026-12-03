// Frost pencere stili: tüm pencerelerin başlık çubuğunu ve kenarlığını macOS tarzı nötr tonlara çeker.
// Sadece Windows'un pencere özelliklerini (DWM) kullanır; kapatılınca her pencere Windows varsayılanına döner.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Frost
{
    public class WindowStyler
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr h);
        [DllImport("user32.dll")] static extern IntPtr GetAncestor(IntPtr h, uint flags);

        const int BorderAttr = 34, CaptionAttr = 35, TextAttr = 36;   // DWMWA_BORDER_COLOR, CAPTION_COLOR, TEXT_COLOR
        const int ColorDefault = unchecked((int)0xFFFFFFFF);           // DWMWA_COLOR_DEFAULT

        readonly uint selfPid;
        readonly HashSet<IntPtr> styled = new HashSet<IntPtr>();
        WinEventProc proc;   // çöp toplayıcı silmesin diye alanda
        IntPtr showHook, fgHook;
        bool dark;

        public bool Enabled { get; private set; }
        public Func<IntPtr, bool> KeepBorder;   // pencere grupları kendi kenarlık rengini kullanır

        // Tek bir pencereyi yeniden stillendir (ör. gruptan çıkınca)
        public void Refresh(IntPtr h) { if (Enabled && IsWindow(h) && IsCandidate(h)) Apply(h); }

        public WindowStyler(uint selfPid) { this.selfPid = selfPid; }

        static int Rgb(int r, int g, int b) { return r | (g << 8) | (b << 16); }   // COLORREF

        public void Enable(bool darkTheme)
        {
            dark = darkTheme;
            Enabled = true;
            if (showHook == IntPtr.Zero)
            {
                proc = OnEvent;
                showHook = SetWinEventHook(0x8002, 0x8002, IntPtr.Zero, proc, 0, 0, 0);   // EVENT_OBJECT_SHOW: yeni pencere anında
                fgHook = SetWinEventHook(0x0003, 0x0003, IntPtr.Zero, proc, 0, 0, 0);     // EVENT_SYSTEM_FOREGROUND: emniyet için
            }
            StyleAll();
        }

        public void Disable()
        {
            Enabled = false;
            if (showHook != IntPtr.Zero) { UnhookWinEvent(showHook); showHook = IntPtr.Zero; }
            if (fgHook != IntPtr.Zero) { UnhookWinEvent(fgHook); fgHook = IntPtr.Zero; }
            foreach (var h in styled.ToList()) Restore(h);
            styled.Clear();
        }

        public void SetDark(bool darkTheme)
        {
            if (dark == darkTheme) return;
            dark = darkTheme;
            if (!Enabled) return;
            foreach (var h in styled.ToList()) Apply(h);
            StyleAll();
        }

        // Var olan tüm pencereleri stillendir; kapanmış pencereleri listeden düş
        public void StyleAll()
        {
            if (!Enabled) return;
            styled.RemoveWhere(h => !IsWindow(h));
            N.EnumWindows((h, l) => { if (IsCandidate(h)) Apply(h); return true; }, IntPtr.Zero);
        }

        void OnEvent(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (!Enabled || hwnd == IntPtr.Zero || idObject != 0 || idChild != 0) return;   // yalnızca pencerenin kendisi
            try { if (IsCandidate(hwnd)) Apply(hwnd); } catch { }
        }

        bool IsCandidate(IntPtr h)
        {
            if (!N.IsWindowVisible(h)) return false;
            if (GetAncestor(h, 2) != h) return false;                          // GA_ROOT: sadece üst düzey pencereler
            if ((N.GetWindowLong(h, -16) & 0x00C00000) != 0x00C00000) return false;   // WS_CAPTION: başlık çubuğu olanlar
            uint pid; N.GetWindowThreadProcessId(h, out pid);
            return pid != selfPid;                                            // kendi pencerelerimizi zaten biz çiziyoruz
        }

        void Apply(IntPtr h)
        {
            int border = dark ? Rgb(58, 58, 60) : Rgb(200, 200, 204);
            int caption = dark ? Rgb(40, 40, 42) : Rgb(236, 236, 238);
            int text = dark ? Rgb(229, 229, 231) : Rgb(29, 29, 31);
            if (MB.DwmSetWindowAttribute(h, CaptionAttr, ref caption, 4) != 0) return;   // erişim yoksa (ör. yönetici penceresi) dokunma
            if (KeepBorder == null || !KeepBorder(h)) MB.DwmSetWindowAttribute(h, BorderAttr, ref border, 4);
            MB.DwmSetWindowAttribute(h, TextAttr, ref text, 4);
            styled.Add(h);
        }

        static void Restore(IntPtr h)
        {
            if (!IsWindow(h)) return;
            int d = ColorDefault;
            MB.DwmSetWindowAttribute(h, BorderAttr, ref d, 4);
            d = ColorDefault; MB.DwmSetWindowAttribute(h, CaptionAttr, ref d, 4);
            d = ColorDefault; MB.DwmSetWindowAttribute(h, TextAttr, ref d, 4);
        }
    }
}
