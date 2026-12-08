// Menü çubuğundaki sistem göstergeleri için işlemci, bellek ve ağ ölçümü
using System;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;

namespace Frost
{
    // Ağ bağdaştırıcılarının listesini çıkarmak pahalı (her seferinde tüm bağdaştırıcılar sorgulanır),
    // bu yüzden liste 30 sn'de bir yenilenir; aradaki ölçümler yalnızca sayaçları okur
    public static class NetCounter
    {
        static NetworkInterface[] list;
        static DateTime listAt;
        public static bool Read(out long rx, out long tx)
        {
            rx = 0; tx = 0;
            try
            {
                if (list == null || (DateTime.Now - listAt).TotalSeconds > 30)
                {
                    list = NetworkInterface.GetAllNetworkInterfaces().Where(ni => ni.OperationalStatus == OperationalStatus.Up
                        && ni.NetworkInterfaceType != NetworkInterfaceType.Loopback && ni.NetworkInterfaceType != NetworkInterfaceType.Tunnel).ToArray();
                    listAt = DateTime.Now;
                }
                foreach (var ni in list)
                {
                    try { var st = ni.GetIPv4Statistics(); rx += st.BytesReceived; tx += st.BytesSent; }
                    catch { list = null; }
                }
                return true;
            }
            catch { list = null; return false; }
        }
    }

    public class SysStats
    {
        [StructLayout(LayoutKind.Sequential)] struct FT { public uint lo, hi; public ulong V { get { return ((ulong)hi << 32) | lo; } } }
        [StructLayout(LayoutKind.Sequential)] class MEM { public uint len = 64, load; public ulong total, avail, pageTotal, pageAvail, virtTotal, virtAvail, extAvail; }
        [DllImport("kernel32.dll")] static extern bool GetSystemTimes(out FT idle, out FT kernel, out FT user);
        [DllImport("kernel32.dll")] static extern bool GlobalMemoryStatusEx([In, Out] MEM m);

        ulong lastIdle, lastKernel, lastUser;
        long lastRx = -1, lastTx;
        DateTime lastNet;

        public double Cpu = -1, Ram = -1, Down = -1, Up = -1;   // 0..1, bayt/sn

        public void Sample(bool net)
        {
            FT fi, fk, fu;
            if (GetSystemTimes(out fi, out fk, out fu))
            {
                ulong idle = fi.V, kernel = fk.V, user = fu.V;
                if (lastKernel != 0)
                {
                    double total = (kernel - lastKernel) + (user - lastUser), busy = total - (idle - lastIdle);
                    Cpu = total > 0 ? Math.Max(0, Math.Min(1, busy / total)) : 0;
                }
                lastIdle = idle; lastKernel = kernel; lastUser = user;
            }
            var m = new MEM();
            if (GlobalMemoryStatusEx(m) && m.total > 0) Ram = (m.total - m.avail) / (double)m.total;
            if (!net) return;
            long rx, tx;
            if (!NetCounter.Read(out rx, out tx)) return;
            var now = DateTime.Now;
            if (lastRx >= 0)
            {
                double sec = Math.Max(0.5, (now - lastNet).TotalSeconds);
                Down = Math.Max(0, rx - lastRx) / sec; Up = Math.Max(0, tx - lastTx) / sec;
            }
            lastRx = rx; lastTx = tx; lastNet = now;
        }

        public static string Pct(double f) { int p = (int)Math.Round(f * 100); return L.En ? p + "%" : "%" + p; }

        public static string Speed(double b)
        {
            if (b < 0) return "–";
            if (b < 1024 * 1000) return Math.Round(b / 1024) + " KB/s";
            return (b / 1048576).ToString(b < 10 * 1048576 ? "0.0" : "0") + " MB/s";
        }
    }
}
