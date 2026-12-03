// Uygulamaları sanal masaüstlerine dağıtma ve "her zaman üstte".
// Başka bir uygulamanın penceresini masaüstüne taşımak için Windows'un kendi (belgelenmemiş) sanal masaüstü
// arabirimi kullanılır; Windows sürümü desteklemiyorsa özellik sessizce devre dışı kalır.
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace Frost
{
    [ComImport, Guid("6D5140C1-7436-11CE-8034-00AA006009FA"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IServiceProvider10 { [PreserveSig] int QueryService(ref Guid service, ref Guid riid, out IntPtr obj); }

    [ComImport, Guid("92CA9DCD-5622-4BBA-A805-5E9F541BD8C9"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IObjectArray
    {
        [PreserveSig] int GetCount(out uint n);
        [PreserveSig] int GetAt(uint i, ref Guid riid, out IntPtr obj);
    }

    // Windows 11 24H2 ve sonrası
    [ComImport, Guid("53F5CA0B-158F-4124-900C-057158060B27"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVirtualDesktopManagerInternal
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int MoveViewToDesktop(IntPtr view, IntPtr desktop);
        [PreserveSig] int CanViewMoveDesktops(IntPtr view, out bool can);
        [PreserveSig] int GetCurrentDesktop(out IntPtr desktop);
        [PreserveSig] int GetDesktops(out IObjectArray desktops);
        [PreserveSig] int GetAdjacentDesktop(IntPtr from, int dir, out IntPtr desktop);
        [PreserveSig] int SwitchDesktop(IntPtr desktop);
        [PreserveSig] int SwitchDesktopAndMoveForegroundView(IntPtr desktop);
        [PreserveSig] int CreateDesktop(out IntPtr desktop);
        [PreserveSig] int MoveDesktop(IntPtr desktop, int index);
        [PreserveSig] int RemoveDesktop(IntPtr desktop, IntPtr fallback);
    }

    [ComImport, Guid("1841C6D7-4F9D-42C0-AF41-8747538F10E5"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IApplicationViewCollection
    {
        [PreserveSig] int GetViews(out IntPtr a);
        [PreserveSig] int GetViewsByZOrder(out IntPtr a);
        [PreserveSig] int GetViewsByAppUserModelId(IntPtr id, out IntPtr a);
        [PreserveSig] int GetViewForHwnd(IntPtr hwnd, out IntPtr view);
    }

    [ComImport, Guid("a5cd92ff-29be-454c-8d04-d82879fb3f1b"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IVirtualDesktopManagerPublic
    {
        [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr hwnd, out bool on);
        [PreserveSig] int GetWindowDesktopId(IntPtr hwnd, out Guid id);
        [PreserveSig] int MoveWindowToDesktop(IntPtr hwnd, ref Guid id);
    }

    public static class DesktopMover
    {
        static IVirtualDesktopManagerInternal mgr;
        static IApplicationViewCollection views;
        static bool tried;
        static readonly Guid IVirtualDesktopIid = new Guid("3F07F4BE-B107-441A-AF0F-39D82529072C");

        static bool Init()
        {
            if (mgr != null) return true;
            if (tried) return false;
            tried = true;
            try
            {
                var sp = (IServiceProvider10)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2F03A33-21F5-47FA-B4BB-156362A2F239")));
                Guid svc = new Guid("C5E0CDCA-7B6E-41B2-9FC4-D93975CC467B"), iid = typeof(IVirtualDesktopManagerInternal).GUID;
                IntPtr p;
                if (sp.QueryService(ref svc, ref iid, out p) != 0 || p == IntPtr.Zero) { DockWindow.Log("Sanal masaüstü arabirimi bu Windows sürümünde yok"); return false; }
                mgr = (IVirtualDesktopManagerInternal)Marshal.GetObjectForIUnknown(p); Marshal.Release(p);
                Guid vc = typeof(IApplicationViewCollection).GUID;
                if (sp.QueryService(ref vc, ref vc, out p) != 0 || p == IntPtr.Zero) { mgr = null; DockWindow.Log("Pencere görünümü arabirimi bulunamadı"); return false; }
                views = (IApplicationViewCollection)Marshal.GetObjectForIUnknown(p); Marshal.Release(p);
                int n; if (mgr.GetCount(out n) != 0 || n < 1) { mgr = null; views = null; DockWindow.Log("Sanal masaüstü arabirimi beklenen gibi değil"); return false; }
                return true;
            }
            catch (Exception ex) { mgr = null; views = null; DockWindow.Log("Sanal masaüstü arabirimi açılamadı: " + ex.Message); return false; }
        }

        public static bool Available { get { return Init(); } }

        public static int Count { get { int n; return Init() && mgr.GetCount(out n) == 0 ? n : 0; } }

        // index: 0'dan başlar. Yoksa ve create ise yeni masaüstleri eklenir. Dönen işaretçi Marshal.Release ile bırakılmalı.
        static IntPtr DesktopAt(int index, bool create)
        {
            IObjectArray arr;
            if (mgr.GetDesktops(out arr) != 0 || arr == null) return IntPtr.Zero;
            uint n; arr.GetCount(out n);
            while (create && n <= index && n < 20)
            {
                IntPtr nd; if (mgr.CreateDesktop(out nd) != 0) break;
                Marshal.Release(nd);
                Marshal.ReleaseComObject(arr);
                if (mgr.GetDesktops(out arr) != 0 || arr == null) return IntPtr.Zero;
                arr.GetCount(out n);
            }
            IntPtr d = IntPtr.Zero;
            if (index < n) { Guid iid = IVirtualDesktopIid; arr.GetAt((uint)index, ref iid, out d); }
            Marshal.ReleaseComObject(arr);
            return d;
        }

        public static int CurrentIndex()
        {
            if (!Init()) return -1;
            IntPtr cur; if (mgr.GetCurrentDesktop(out cur) != 0) return -1;
            try
            {
                IObjectArray arr; if (mgr.GetDesktops(out arr) != 0) return -1;
                uint n; arr.GetCount(out n);
                Guid iid = IVirtualDesktopIid;
                for (uint i = 0; i < n; i++)
                {
                    IntPtr d; arr.GetAt(i, ref iid, out d);
                    bool same = d == cur; Marshal.Release(d);
                    if (same) { Marshal.ReleaseComObject(arr); return (int)i; }
                }
                Marshal.ReleaseComObject(arr);
                return -1;
            }
            finally { Marshal.Release(cur); }
        }

        public static bool Move(IntPtr hwnd, int index, bool follow)
        {
            if (!Init()) return false;
            IntPtr view = IntPtr.Zero, d = IntPtr.Zero;
            try
            {
                if (views.GetViewForHwnd(hwnd, out view) != 0 || view == IntPtr.Zero) return false;
                d = DesktopAt(index, true);
                if (d == IntPtr.Zero) return false;
                int hr = mgr.MoveViewToDesktop(view, d);
                if (hr != 0) { DockWindow.Log("Pencere masaüstüne taşınamadı: 0x" + hr.ToString("X")); return false; }
                if (follow) { mgr.SwitchDesktop(d); DockWindow.ForceForeground(hwnd); }
                return true;
            }
            catch (Exception ex) { DockWindow.Log("Pencere masaüstüne taşınamadı: " + ex.Message); return false; }
            finally { if (view != IntPtr.Zero) Marshal.Release(view); if (d != IntPtr.Zero) Marshal.Release(d); }
        }

        // Test için: boş masaüstünü kaldırır (pencereleri ilk masaüstüne geçer)
        public static void RemoveAt(int index)
        {
            if (!Init() || index <= 0) return;
            IntPtr d = DesktopAt(index, false), first = DesktopAt(0, false);
            try { if (d != IntPtr.Zero && first != IntPtr.Zero) mgr.RemoveDesktop(d, first); }
            finally { if (d != IntPtr.Zero) Marshal.Release(d); if (first != IntPtr.Zero) Marshal.Release(first); }
        }

        public static Guid WindowDesktop(IntPtr hwnd)
        {
            try
            {
                var m = (IVirtualDesktopManagerPublic)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("aa509086-5ca9-4c25-8f95-589d3c07b48a")));
                Guid g; return m.GetWindowDesktopId(hwnd, out g) == 0 ? g : Guid.Empty;
            }
            catch { return Guid.Empty; }
        }
    }

    public class DesktopRule
    {
        public string key { get; set; }      // WinInfo.key (exe:… ya da aumid:…)
        public string name { get; set; }
        public string exe { get; set; }
        public int desktop { get; set; }     // 1'den başlar
    }

    // Kurala uyan bir uygulamanın yeni penceresi açılınca onu atanmış masaüstüne taşır
    public class DesktopAssigner
    {
        readonly DockWindow dock;
        readonly DispatcherTimer timer;
        readonly HashSet<IntPtr> seen = new HashSet<IntPtr>();
        bool primed;

        public DesktopAssigner(DockWindow d)
        {
            dock = d;
            timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(900) };
            timer.Tick += (s, e) => Tick();
            timer.Start();
        }

        public void Stop() { timer.Stop(); }

        void Tick()
        {
            var rules = dock.Config.desktopRules;
            List<WinInfo> wins;
            try { wins = WinScan.Scan(dock.SelfPid); } catch { return; }
            var now = new HashSet<IntPtr>(wins.Select(w => w.h));
            seen.RemoveWhere(h => !N.IsWindow(h));
            if (!primed || rules == null || rules.Count == 0) { foreach (var h in now) seen.Add(h); primed = true; return; }   // açılışta var olanlara dokunma
            foreach (var w in wins)
            {
                if (seen.Contains(w.h)) continue;
                seen.Add(w.h);
                var r = rules.FirstOrDefault(x => x.key == w.key);
                if (r == null || r.desktop < 1) continue;
                int cur = DesktopMover.CurrentIndex();
                if (cur < 0 || cur == r.desktop - 1) continue;
                if (DesktopMover.Move(w.h, r.desktop - 1, dock.Config.desktopRulesFollow))
                    DockWindow.Log("Pencere " + r.desktop + ". masaüstüne taşındı: " + (r.name ?? w.key));
            }
        }
    }

    public static class AlwaysOnTop
    {
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);

        public static bool IsOn(IntPtr h) { return (N.GetWindowLong(h, -20) & 0x8) != 0; }   // WS_EX_TOPMOST

        public static bool Toggle(IntPtr h)
        {
            bool on = !IsOn(h);
            SetWindowPos(h, on ? new IntPtr(-1) : new IntPtr(-2), 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // NOSIZE|NOMOVE|NOACTIVATE
            return on;
        }
    }
}
