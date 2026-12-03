// Uygulama başına ses: Windows'un ses oturumları (Core Audio IAudioSessionManager2)
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Media;

namespace Frost
{
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionManager2
    {
        [PreserveSig] int GetAudioSessionControl(IntPtr guid, int flags, out IntPtr ctl);
        [PreserveSig] int GetSimpleAudioVolume(IntPtr guid, int flags, out IntPtr vol);
        [PreserveSig] int GetSessionEnumerator(out IAudioSessionEnumerator e);
    }

    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionEnumerator
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int GetSession(int i, out IAudioSessionControl2 s);
    }

    [ComImport, Guid("bfb7ff88-7239-4fc9-8fa2-07c950be9c6d"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IAudioSessionControl2
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName([MarshalAs(UnmanagedType.LPWStr)] out string name);
        [PreserveSig] int SetDisplayName([MarshalAs(UnmanagedType.LPWStr)] string name, ref Guid ctx);
        [PreserveSig] int GetIconPath([MarshalAs(UnmanagedType.LPWStr)] out string path);
        [PreserveSig] int SetIconPath([MarshalAs(UnmanagedType.LPWStr)] string path, ref Guid ctx);
        [PreserveSig] int GetGroupingParam(out Guid g);
        [PreserveSig] int SetGroupingParam(ref Guid g, ref Guid ctx);
        [PreserveSig] int RegisterAudioSessionNotification(IntPtr n);
        [PreserveSig] int UnregisterAudioSessionNotification(IntPtr n);
        [PreserveSig] int GetSessionIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetSessionInstanceIdentifier([MarshalAs(UnmanagedType.LPWStr)] out string id);
        [PreserveSig] int GetProcessId(out uint pid);
        [PreserveSig] int IsSystemSoundsSession();
        [PreserveSig] int SetDuckingPreference(bool optOut);
    }

    [ComImport, Guid("87CE5498-68D6-44E5-9215-6F7EB0E59C8B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISimpleAudioVolume
    {
        [PreserveSig] int SetMasterVolume(float level, ref Guid ctx);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(bool mute, ref Guid ctx);
        [PreserveSig] int GetMute(out bool mute);
    }

    public class AppSession
    {
        public string key, name, exe;
        public bool active, system;
        public float level;
        public bool muted;
        public ImageSource icon;
        internal List<ISimpleAudioVolume> vols = new List<ISimpleAudioVolume>();

        public void SetLevel(double v)
        {
            Guid g = Guid.Empty;
            foreach (var x in vols) try { x.SetMasterVolume((float)Math.Max(0, Math.Min(1, v)), ref g); if (v > 0.005) x.SetMute(false, ref g); } catch { }
            level = (float)v;
        }

        public void ToggleMute()
        {
            Guid g = Guid.Empty; muted = !muted;
            foreach (var x in vols) try { x.SetMute(muted, ref g); } catch { }
        }
    }

    public static class AppVolumes
    {
        static readonly Dictionary<string, ImageSource> icons = new Dictionary<string, ImageSource>();

        // Ses çıkaran (ya da çıkarmış) uygulamalar; aynı uygulamanın oturumları birleştirilir
        public static List<AppSession> List()
        {
            var map = new Dictionary<string, AppSession>();
            try
            {
                var en = (IMMDeviceEnumerator)new MMDeviceEnumeratorCo();
                IMMDevice dev;
                if (en.GetDefaultAudioEndpoint(0, 1, out dev) != 0 || dev == null) return new List<AppSession>();
                Guid iid = typeof(IAudioSessionManager2).GUID; object o;
                if (dev.Activate(ref iid, 23, IntPtr.Zero, out o) != 0) return new List<AppSession>();
                var mgr = (IAudioSessionManager2)o;
                IAudioSessionEnumerator se;
                if (mgr.GetSessionEnumerator(out se) != 0) return new List<AppSession>();
                int n; se.GetCount(out n);
                for (int i = 0; i < n; i++)
                {
                    IAudioSessionControl2 c;
                    if (se.GetSession(i, out c) != 0 || c == null) continue;
                    int state; c.GetState(out state);
                    if (state == 2) continue;   // süresi dolmuş
                    uint pid; c.GetProcessId(out pid);
                    bool sys = c.IsSystemSoundsSession() == 0;
                    string exe = null, name = null;
                    if (sys) name = L.T("Sistem sesleri", "System sounds");
                    else
                    {
                        if (pid == 0) continue;
                        try
                        {
                            var p = Process.GetProcessById((int)pid);
                            try { exe = p.MainModule.FileName; } catch { }
                            try { if (exe != null) name = FileVersionInfo.GetVersionInfo(exe).FileDescription; } catch { }
                            if (string.IsNullOrWhiteSpace(name)) name = p.ProcessName;
                        }
                        catch { continue; }   // süreç kapanmış
                    }
                    string key = sys ? "system" : (exe ?? name).ToLowerInvariant();
                    AppSession a;
                    if (!map.TryGetValue(key, out a))
                    {
                        a = new AppSession { key = key, name = name.Trim(), exe = exe, system = sys };
                        if (exe != null)
                        {
                            ImageSource ic;
                            if (!icons.TryGetValue(exe, out ic)) { try { ic = Shell.FileIcon(exe, 0, true, 32) ?? Shell.Icon(exe, true, 32); } catch { } icons[exe] = ic; }
                            a.icon = ic;
                        }
                        map[key] = a;
                    }
                    var v = c as ISimpleAudioVolume;
                    if (v != null)
                    {
                        float l; bool m;
                        v.GetMasterVolume(out l); v.GetMute(out m);
                        if (a.vols.Count == 0 || state == 1) { a.level = l; a.muted = m; }
                        a.vols.Add(v);
                    }
                    if (state == 1) a.active = true;
                }
            }
            catch (Exception ex) { DockWindow.Log("Uygulama sesleri okunamadı: " + ex.Message); }
            return map.Values.OrderByDescending(a => a.active).ThenBy(a => a.system).ThenBy(a => a.name, StringComparer.CurrentCultureIgnoreCase).ToList();
        }
    }
}
