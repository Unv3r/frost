// Bağlı Bluetooth cihazları ve pil düzeyleri: Windows'un aygıt kaydından (SetupAPI) okunur, hiçbir şey indirilmez
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;

namespace Frost
{
    public class BtDevice { public string address, name; public bool connected; public int battery = -1; }

    public static class BtDevices
    {
        [StructLayout(LayoutKind.Sequential)] struct SP_DEVINFO_DATA { public int cbSize; public Guid ClassGuid; public int DevInst; public IntPtr Reserved; }
        [StructLayout(LayoutKind.Sequential)] struct DEVPROPKEY { public Guid fmtid; public int pid; public DEVPROPKEY(string g, int p) { fmtid = new Guid(g); pid = p; } }
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern IntPtr SetupDiGetClassDevsW(IntPtr guid, string enumerator, IntPtr parent, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiEnumDeviceInfo(IntPtr set, int index, ref SP_DEVINFO_DATA d);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDeviceInstanceIdW(IntPtr set, ref SP_DEVINFO_DATA d, StringBuilder id, int size, out int req);
        [DllImport("setupapi.dll", CharSet = CharSet.Unicode)] static extern bool SetupDiGetDevicePropertyW(IntPtr set, ref SP_DEVINFO_DATA d, ref DEVPROPKEY key, out int type, byte[] buf, int size, out int req, int flags);
        [DllImport("setupapi.dll")] static extern bool SetupDiDestroyDeviceInfoList(IntPtr set);

        static DEVPROPKEY FriendlyName = new DEVPROPKEY("a45c254e-df1c-4efd-8020-67d146a850e0", 14);
        static DEVPROPKEY IsConnected = new DEVPROPKEY("83da6326-97a6-4088-9453-a1923f573b29", 15);
        static DEVPROPKEY Battery = new DEVPROPKEY("104ea319-6ee2-4701-bd47-8ddbf425bbe5", 2);
        static readonly Regex Addr = new Regex(@"(?:DEV_|&)([0-9A-F]{12})(?=\\|_|$)", RegexOptions.IgnoreCase);

        // Şu an bağlı cihazlar (adı ve biliniyorsa pil yüzdesi); arka planda çağrılmalı
        public static List<BtDevice> Connected()
        {
            var map = new Dictionary<string, BtDevice>();
            foreach (var en in new[] { "BTHENUM", "BTHLE" }) Scan(en, map);
            return map.Values.Where(d => d.connected && !string.IsNullOrWhiteSpace(d.name)).OrderBy(d => d.name).ToList();
        }

        static void Scan(string enumerator, Dictionary<string, BtDevice> map)
        {
            IntPtr set = SetupDiGetClassDevsW(IntPtr.Zero, enumerator, IntPtr.Zero, 0x2 | 0x4);   // DIGCF_PRESENT | DIGCF_ALLCLASSES
            if (set == IntPtr.Zero || set == new IntPtr(-1)) return;
            try
            {
                var d = new SP_DEVINFO_DATA { cbSize = Marshal.SizeOf(typeof(SP_DEVINFO_DATA)) };
                var sb = new StringBuilder(512);
                for (int i = 0; SetupDiEnumDeviceInfo(set, i, ref d); i++)
                {
                    int req;
                    if (!SetupDiGetDeviceInstanceIdW(set, ref d, sb, sb.Capacity, out req)) continue;
                    string id = sb.ToString();
                    var m = Addr.Match(id);
                    if (!m.Success) continue;
                    string a = m.Groups[1].Value.ToUpperInvariant();
                    if (a == "000000000000") continue;
                    BtDevice dev;
                    if (!map.TryGetValue(a, out dev)) { dev = new BtDevice { address = a }; map[a] = dev; }
                    bool isDevNode = id.IndexOf("\\DEV_", StringComparison.OrdinalIgnoreCase) >= 0;
                    if (isDevNode)
                    {
                        string n = Str(set, ref d, FriendlyName);
                        if (!string.IsNullOrWhiteSpace(n)) dev.name = n;
                        byte[] c = Prop(set, ref d, IsConnected);
                        if (c != null && c.Length > 0 && c[0] != 0) dev.connected = true;
                    }
                    byte[] b = Prop(set, ref d, Battery);
                    if (b != null && b.Length > 0 && b[0] <= 100) dev.battery = Math.Max(dev.battery, b[0]);
                }
            }
            finally { SetupDiDestroyDeviceInfoList(set); }
        }

        static byte[] Prop(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            int type, req;
            var buf = new byte[256];
            if (!SetupDiGetDevicePropertyW(set, ref d, ref key, out type, buf, buf.Length, out req, 0)) return null;
            var r = new byte[Math.Min(req, buf.Length)];
            Array.Copy(buf, r, r.Length);
            return r;
        }

        static string Str(IntPtr set, ref SP_DEVINFO_DATA d, DEVPROPKEY key)
        {
            var b = Prop(set, ref d, key);
            return b == null ? null : Encoding.Unicode.GetString(b).TrimEnd('\0');
        }

        // Cihaz adına göre uygun simge (Segoe Fluent Icons)
        public static string Glyph(string name)
        {
            string n = (name ?? "").ToLowerInvariant();
            if (Regex.IsMatch(n, "bud|pods|momentum|headphone|headset|kulaklık|wh-|wf-|earbud|airpod|freebuds|galaxy buds|qc|tune")) return "";
            if (Regex.IsMatch(n, "mouse|fare|mx master|mx anywhere")) return "";
            if (Regex.IsMatch(n, "keyboard|klavye|keys")) return "";
            if (Regex.IsMatch(n, "controller|gamepad|xbox|dualsense|dualshock")) return "";
            if (Regex.IsMatch(n, "speaker|hoparlör|soundbar|boombox|jbl|bose|sonos|philips|bx3")) return "";
            if (Regex.IsMatch(n, "phone|telefon|iphone|galaxy|pixel|redmi")) return "";
            return "";
        }
    }
}
