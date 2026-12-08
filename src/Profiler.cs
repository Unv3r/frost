// Tanı: arayüz iş parçacığının o an ne yaptığını kısa aralıklarla örnekler ve en çok görülen Frost işlevlerini günlüğe yazar.
// Yalnızca test mesajıyla (0x8005, 60) çalışır; normal kullanımda hiçbir şey yapmaz.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Text;
using System.Threading;

namespace Frost
{
    public static class UiProfiler
    {
        public static Thread Ui;

#pragma warning disable 618
        public static void Run(int ms)
        {
            if (Ui == null) return;
            var t = new Thread(() =>
            {
                var leaf = new Dictionary<string, int>();
                var incl = new Dictionary<string, int>();
                int samples = 0, idle = 0;
                try { AppDomain.MonitoringIsEnabled = true; } catch { }
                long a0 = AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize;
                int g0 = GC.CollectionCount(0), g2 = GC.CollectionCount(2);
                var sw = Stopwatch.StartNew();
                while (sw.ElapsedMilliseconds < ms)
                {
                    StackTrace st = null;
                    try
                    {
                        Ui.Suspend();
                        try { st = new StackTrace(Ui, false); } finally { Ui.Resume(); }
                    }
                    catch { }
                    if (st != null)
                    {
                        samples++;
                        var frames = st.GetFrames() ?? new StackFrame[0];
                        string top = frames.Length > 0 ? Name(frames[0]) : "?";
                        if (top.Contains("GetMessage") || top.Contains("WaitMessage") || top.Contains("MsgWait")) idle++;
                        else
                        {
                            Add(leaf, top);
                            var seen = new HashSet<string>();
                            foreach (var f in frames)
                            {
                                var m = f.GetMethod();
                                if (m == null || m.DeclaringType == null || m.DeclaringType.Namespace != "Frost") continue;
                                string n = Name(f);
                                if (seen.Add(n)) Add(incl, n);
                            }
                        }
                    }
                    Thread.Sleep(4);
                }
                var sb = new StringBuilder();
                sb.AppendFormat("Profil: {0} örnek, boşta {1} (%{2:N0}), ayrılan bellek {3:N0} MB, GC0 {4}, GC2 {5}", samples, idle, samples == 0 ? 0 : 100.0 * idle / samples,
                    (AppDomain.CurrentDomain.MonitoringTotalAllocatedMemorySize - a0) / 1048576.0, GC.CollectionCount(0) - g0, GC.CollectionCount(2) - g2);
                sb.Append("\n  Frost işlevleri (kapsayıcı): ");
                foreach (var kv in incl.OrderByDescending(k => k.Value).Take(25)) sb.AppendFormat("\n    {0,5} {1}", kv.Value, kv.Key);
                sb.Append("\n  En üst çerçeve: ");
                foreach (var kv in leaf.OrderByDescending(k => k.Value).Take(12)) sb.AppendFormat("\n    {0,5} {1}", kv.Value, kv.Key);
                DockWindow.Log(sb.ToString());
            }) { IsBackground = true, Priority = ThreadPriority.Highest };
            t.Start();
        }
#pragma warning restore 618

        static void Add(Dictionary<string, int> d, string k) { int v; d.TryGetValue(k, out v); d[k] = v + 1; }
        static string Name(StackFrame f)
        {
            var m = f.GetMethod();
            if (m == null) return "?";
            return (m.DeclaringType != null ? m.DeclaringType.Name + "." : "") + m.Name;
        }
    }
}
