// Frost pencere grupları: Alt+Tab'da işaretlenen pencereleri ekrana dizer, birbirine bağlı tutar.
// Kısayollarla sınır itme, düzen değiştirme, yer değiştirme; fareyle bir pencereyi boyutlandırınca komşular uyum sağlar.
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Frost
{
    public class WindowGroup
    {
        public List<IntPtr> wins = new List<IntPtr>();        // seçim sırası
        public string layout = "cols";                         // cols | rows | main | grid
        public List<double> a = new List<double>();           // ana eksen oranları (sütun genişlikleri / satır yükseklikleri / ana sütun)
        public List<double> b = new List<double>();           // ikincil oranlar (ana düzende sağdaki yığın, ızgarada satırlar)
        public Dictionary<IntPtr, RECT> placed = new Dictionary<IntPtr, RECT>();   // son yerleştirilen görünür dikdörtgenler
        public RECT area;
    }

    public class GroupManager
    {
        delegate void WinEventProc(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time);
        [DllImport("user32.dll")] static extern IntPtr SetWinEventHook(uint min, uint max, IntPtr mod, WinEventProc proc, uint pid, uint tid, uint flags);
        [DllImport("user32.dll")] static extern bool UnhookWinEvent(IntPtr h);

        const int Gap = 0;               // pencereler arası ve kenar boşluğu (px): boşluksuz, ekranı tam doldurur
        const double MinFrac = 0.08;     // bir pencerenin alabileceği en küçük pay

        readonly DockWindow dock;
        readonly List<WindowGroup> groups = new List<WindowGroup>();
        readonly Dictionary<IntPtr, WindowGroup> memberOf = new Dictionary<IntPtr, WindowGroup>();
        readonly Dictionary<IntPtr, DateTime> suppress = new Dictionary<IntPtr, DateTime>();   // kendi hareketlerimizden gelen olayları yok say
        readonly HashSet<IntPtr> iconic = new HashSet<IntPtr>();
        readonly WinEventProc proc;
        IntPtr locHook;
        IntPtr lastFg;

        public GroupManager(DockWindow d)
        {
            dock = d;
            proc = OnLocationChange;
            locHook = SetWinEventHook(0x800B, 0x800B, IntPtr.Zero, proc, 0, 0, 0);   // EVENT_OBJECT_LOCATIONCHANGE
        }

        public void Shutdown()
        {
            if (locHook != IntPtr.Zero) { UnhookWinEvent(locHook); locHook = IntPtr.Zero; }
            foreach (var g in groups.ToList()) Dissolve(g);
        }

        public bool IsGrouped(IntPtr h) { return h != IntPtr.Zero && memberOf.ContainsKey(h); }

        // Alt+Tab için: pencerenin grubu (grup sırasıyla), yoksa null
        public List<IntPtr> GroupOf(IntPtr h)
        {
            WindowGroup g;
            if (h == IntPtr.Zero || !memberOf.TryGetValue(h, out g)) return null;
            return g.wins.Where(x => N.IsWindow(x)).ToList();
        }

        // Grubu bütün olarak öne getir: küçültülmüş üyeleri geri aç, istenen pencereye odaklan
        public void Activate(IntPtr h)
        {
            WindowGroup g;
            if (!memberOf.TryGetValue(h, out g)) { DockWindow.ForceForeground(h); return; }
            bool restored = false;
            foreach (var w in g.wins) if (w != h && N.IsWindow(w) && N.IsIconic(w)) { N.ShowWindow(w, 4); iconic.Remove(w); restored = true; }   // SW_SHOWNOACTIVATE
            if (N.IsIconic(h)) { N.ShowWindow(h, 9); iconic.Remove(h); restored = true; }
            if (restored) { Reset(g); Apply(g, true, IntPtr.Zero); }
            Focus(g, h);
        }
        double Step { get { int s = dock.Config.groupStep; return (s <= 0 ? 10 : s) / 100.0; } }

        List<IntPtr> Visible(WindowGroup g) { return g.wins.Where(h => N.IsWindow(h) && !N.IsIconic(h)).ToList(); }

        // ---------------------------------------------------------- grup kurma / çözme
        public void Create(List<IntPtr> list)
        {
            var wins = list.Where(h => N.IsWindow(h)).Distinct().Take(6).ToList();
            if (wins.Count == 0) return;
            if (wins.Count == 1) { DockWindow.ForceForeground(wins[0]); return; }
            foreach (var h in wins) if (memberOf.ContainsKey(h)) Detach(h, true);
            foreach (var h in wins) if (N.IsIconic(h)) N.ShowWindow(h, 9);
            var g = new WindowGroup { wins = wins, layout = wins.Count <= 3 ? "cols" : "grid" };
            groups.Add(g);
            foreach (var h in wins) memberOf[h] = g;
            Reset(g);
            Apply(g, true, IntPtr.Zero);
            DockWindow.ForceForeground(wins[0]);
            lastFg = wins[0];
            BringTogether(g, wins[0]);
            Borders(g, wins[0]);
        }

        public void Ungroup(IntPtr fg) { WindowGroup g; if (memberOf.TryGetValue(fg, out g)) Dissolve(g); }

        void Dissolve(WindowGroup g)
        {
            foreach (var h in g.wins) { memberOf.Remove(h); iconic.Remove(h); ResetBorder(h); }
            groups.Remove(g);
        }

        void Detach(IntPtr h, bool reflow)
        {
            WindowGroup g;
            if (!memberOf.TryGetValue(h, out g)) return;
            g.wins.Remove(h); g.placed.Remove(h); memberOf.Remove(h); iconic.Remove(h);
            ResetBorder(h);
            if (g.wins.Count < 2) { Dissolve(g); return; }
            if (reflow) { Reset(g); Apply(g, true, IntPtr.Zero); }
        }

        // ---------------------------------------------------------- düzen hesaplama
        static List<double> Equal(int n) { return Enumerable.Repeat(1.0 / Math.Max(1, n), Math.Max(1, n)).ToList(); }
        static int GridCols(int n) { return n <= 4 ? 2 : 3; }

        void Reset(WindowGroup g)
        {
            int n = Math.Max(1, Visible(g).Count);
            g.b = new List<double>();
            switch (g.layout)
            {
                case "main": g.a = new List<double> { 0.5, 0.5 }; g.b = Equal(n - 1); break;
                case "grid": int c = GridCols(n); g.a = Equal(c); g.b = Equal((n + c - 1) / c); break;
                default: g.a = Equal(n); break;
            }
        }

        bool Consistent(WindowGroup g, int n)
        {
            switch (g.layout)
            {
                case "main": return g.a.Count == 2 && g.b.Count == Math.Max(1, n - 1);
                case "grid": int c = GridCols(n); return g.a.Count == c && g.b.Count == (n + c - 1) / c;
                default: return g.a.Count == n;
            }
        }

        static RECT WorkArea(IntPtr h)
        {
            var mi = new MONITORINFO { cbSize = Marshal.SizeOf(typeof(MONITORINFO)) };
            N.GetMonitorInfo(N.MonitorFromWindow(h, 2), ref mi);
            return mi.rcWork;
        }

        Dictionary<IntPtr, RECT> Compute(WindowGroup g, List<IntPtr> vis)
        {
            var area = g.area;
            double W = area.Right - area.Left, H = area.Bottom - area.Top;
            Func<double, double, double, double, RECT> cell = (x0, x1, y0, y1) => new RECT
            {
                Left = (int)Math.Round(area.Left + x0 * W + (x0 < 0.001 ? Gap : Gap / 2.0)),
                Right = (int)Math.Round(area.Left + x1 * W - (x1 > 0.999 ? Gap : Gap / 2.0)),
                Top = (int)Math.Round(area.Top + y0 * H + (y0 < 0.001 ? Gap : Gap / 2.0)),
                Bottom = (int)Math.Round(area.Top + y1 * H - (y1 > 0.999 ? Gap : Gap / 2.0)),
            };
            var r = new Dictionary<IntPtr, RECT>();
            int n = vis.Count;
            switch (g.layout)
            {
                case "rows":
                    { double y = 0; for (int i = 0; i < n; i++) { double y1 = i == n - 1 ? 1 : y + g.a[i]; r[vis[i]] = cell(0, 1, y, y1); y = y1; } break; }
                case "main":
                    {
                        double m = g.a[0];
                        r[vis[0]] = cell(0, m, 0, 1);
                        double y = 0;
                        for (int j = 1; j < n; j++) { double y1 = j == n - 1 ? 1 : y + g.b[j - 1]; r[vis[j]] = cell(m, 1, y, y1); y = y1; }
                        break;
                    }
                case "grid":
                    {
                        int C = g.a.Count, R = g.b.Count;
                        int lastRow = R - 1, lastCount = n - lastRow * C;
                        for (int i = 0; i < n; i++)
                        {
                            int c = i % C, row = i / C;
                            double y0 = g.b.Take(row).Sum(), y1 = row == R - 1 ? 1 : y0 + g.b[row];
                            double x0, x1;
                            if (row == lastRow && lastCount < C) { int k = i - row * C; x0 = k / (double)lastCount; x1 = (k + 1) / (double)lastCount; }   // eksik son satır tüm genişliği paylaşır
                            else { x0 = g.a.Take(c).Sum(); x1 = c == C - 1 ? 1 : x0 + g.a[c]; }
                            r[vis[i]] = cell(x0, x1, y0, y1);
                        }
                        break;
                    }
                default:
                    { double x = 0; for (int i = 0; i < n; i++) { double x1 = i == n - 1 ? 1 : x + g.a[i]; r[vis[i]] = cell(x, x1, 0, 1); x = x1; } break; }
            }
            return r;
        }

        void Apply(WindowGroup g, bool animate, IntPtr except)
        {
            var vis = Visible(g);
            if (vis.Count == 0) return;
            if (!Consistent(g, vis.Count)) Reset(g);
            g.area = WorkArea(vis[0]);
            foreach (var kv in Compute(g, vis))
            {
                g.placed[kv.Key] = kv.Value;
                if (kv.Key != except) PlaceExact(kv.Key, kv.Value, animate);
            }
        }

        // Pencereyi görünür dikdörtgene tam oturt (Windows'un görünmez kenarlıklarını hesaba katarak)
        void PlaceExact(IntPtr h, RECT visual, bool animate)
        {
            if (N.IsZoomed(h)) N.ShowWindow(h, 9);
            RECT wr, vr;
            if (!N.GetWindowRect(h, out wr)) return;
            if (N.DwmGetWindowRect(h, 9, out vr, Marshal.SizeOf(typeof(RECT))) != 0) vr = wr;
            int l = vr.Left - wr.Left, t = vr.Top - wr.Top, r = wr.Right - vr.Right, bt = wr.Bottom - vr.Bottom;
            var to = new RECT { Left = visual.Left - l, Top = visual.Top - t, Right = visual.Right + r, Bottom = visual.Bottom + bt };
            suppress[h] = DateTime.Now.AddMilliseconds(animate ? 450 : 160);
            if (animate) MenuBarWindow.AnimateWindow(h, wr, to); else MenuBarWindow.MoveWindowNow(h, to);
        }

        // ---------------------------------------------------------- sınır itme (Ctrl+Alt+ok)
        // "Ok tuşu, sınırı o yöne iter": öndeki pencerenin o yöndeki komşusu varsa öndeki büyür, yoksa küçülür
        static void Push(List<double> list, int i, int dir, double step)
        {
            int n = list.Count;
            if (n < 2 || dir == 0) return;
            if (dir > 0) { if (i < n - 1) MoveDivider(list, i, step); else MoveDivider(list, i - 1, step); }
            else { if (i > 0) MoveDivider(list, i - 1, -step); else MoveDivider(list, 0, -step); }
        }

        static void MoveDivider(List<double> list, int k, double delta)
        {
            if (k < 0 || k + 1 >= list.Count) return;
            if (list[k] + delta < MinFrac) delta = MinFrac - list[k];
            if (list[k + 1] - delta < MinFrac) delta = list[k + 1] - MinFrac;
            list[k] += delta; list[k + 1] -= delta;
        }

        static void SetBoundary(List<double> list, int k, double pos)
        {
            if (k < 0 || k + 1 >= list.Count) return;
            double before = list.Take(k).Sum(), total = list[k] + list[k + 1];
            double nk = Math.Max(MinFrac, Math.Min(total - MinFrac, pos - before));
            list[k] = nk; list[k + 1] = total - nk;
        }

        public void Nudge(IntPtr fg, int dx, int dy)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            var vis = Visible(g); int i = vis.IndexOf(fg); if (i < 0) return;
            if (!Consistent(g, vis.Count)) Reset(g);
            double s = Step;
            switch (g.layout)
            {
                case "cols": if (dx == 0) return; Push(g.a, i, dx, s); break;
                case "rows": if (dy == 0) return; Push(g.a, i, dy, s); break;
                case "main":
                    if (dx != 0) Push(g.a, i == 0 ? 0 : 1, dx, s);
                    else if (i > 0) Push(g.b, i - 1, dy, s);
                    else return;
                    break;
                case "grid":
                    int C = g.a.Count;
                    if (dx != 0) Push(g.a, i % C, dx, s); else Push(g.b, i / C, dy, s);
                    break;
            }
            Apply(g, true, IntPtr.Zero);
        }

        // ---------------------------------------------------------- diğer grup komutları
        public void CycleLayout(IntPtr fg)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            int n = Visible(g).Count;
            string[] order = n >= 4 ? new[] { "grid", "cols", "rows", "main" } : n == 2 ? new[] { "cols", "rows" } : new[] { "cols", "rows", "main" };
            int idx = Array.IndexOf(order, g.layout);
            g.layout = order[(idx + 1) % order.Length];
            Reset(g);
            Apply(g, true, IntPtr.Zero);
        }

        public void Equalize(IntPtr fg)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            Reset(g);
            Apply(g, true, IntPtr.Zero);
        }

        // Öndeki pencereyi ana pencere yap: ilk sıraya al ve en büyük payı ver
        public void MakeMain(IntPtr fg)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            g.wins.Remove(fg); g.wins.Insert(0, fg);
            if (g.layout == "grid") g.layout = "main";
            Reset(g);
            int n = Visible(g).Count;
            if (g.layout == "main") g.a = new List<double> { 0.6, 0.4 };
            else if (n >= 2) { g.a = new List<double> { 0.6 }; for (int i = 1; i < n; i++) g.a.Add(0.4 / (n - 1)); }
            Apply(g, true, IntPtr.Zero);
        }

        // Öndeki pencereyi gruptaki sırada bir öne/arkaya al (komşusuyla yer değiştir)
        public void Swap(IntPtr fg, int dir)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            int i = g.wins.IndexOf(fg), j = i + dir;
            if (i < 0 || j < 0 || j >= g.wins.Count) return;
            g.wins[i] = g.wins[j]; g.wins[j] = fg;
            Apply(g, true, IntPtr.Zero);
        }

        // Ctrl+Alt+Tab: gruptaki pencereler arasında sırayla dolaş
        public void Cycle(IntPtr fg, bool back)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            var vis = Visible(g); int i = vis.IndexOf(fg); if (i < 0 || vis.Count < 2) return;
            Focus(g, vis[(i + (back ? -1 : 1) + vis.Count) % vis.Count]);
        }

        // Win+ok: o yöndeki en yakın grup penceresine geç
        public void FocusDirection(IntPtr fg, int dx, int dy)
        {
            WindowGroup g; if (!memberOf.TryGetValue(fg, out g)) return;
            RECT cur; if (!g.placed.TryGetValue(fg, out cur)) return;
            double cx = (cur.Left + cur.Right) / 2.0, cy = (cur.Top + cur.Bottom) / 2.0;
            IntPtr best = IntPtr.Zero; double bestScore = double.MaxValue;
            foreach (var h in Visible(g))
            {
                if (h == fg) continue;
                RECT r; if (!g.placed.TryGetValue(h, out r)) continue;
                double ox = (r.Left + r.Right) / 2.0 - cx, oy = (r.Top + r.Bottom) / 2.0 - cy;
                double primary = dx != 0 ? ox * dx : oy * dy, secondary = dx != 0 ? Math.Abs(oy) : Math.Abs(ox);
                if (primary <= 1) continue;   // o yönde değil
                double score = primary + secondary * 2;
                if (score < bestScore) { bestScore = score; best = h; }
            }
            if (best != IntPtr.Zero) Focus(g, best);
        }

        void Focus(WindowGroup g, IntPtr h)
        {
            DockWindow.ForceForeground(h);
            lastFg = h;
            BringTogether(g, h);
            Borders(g, h);
        }

        // ---------------------------------------------------------- birlikte hareket
        // Dock her 400 ms'de bir çağırır: kapanan pencereleri düş, gruba geçilince grubu birlikte öne getir
        public void Watch(IntPtr fg)
        {
            foreach (var g in groups.ToList())
                foreach (var h in g.wins.ToList())
                    if (!N.IsWindow(h)) Detach(h, true);
            if (fg == lastFg) return;
            lastFg = fg;
            WindowGroup grp;
            if (fg != IntPtr.Zero && memberOf.TryGetValue(fg, out grp)) { BringTogether(grp, fg); Borders(grp, fg); }
        }

        static void BringTogether(WindowGroup g, IntPtr fg)
        {
            // diğer grup pencerelerini öndeki pencerenin hemen arkasına diz; araya başka pencere girmesin
            foreach (var h in g.wins)
                if (h != fg && N.IsWindow(h) && !N.IsIconic(h))
                    N.SetWindowPos(h, fg, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0010);   // SWP_NOSIZE | SWP_NOMOVE | SWP_NOACTIVATE
        }

        // Fareyle boyutlandırma / küçültme / taşıma olaylarına grubun uyum sağlaması
        void OnLocationChange(IntPtr hook, uint ev, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
        {
            if (idObject != 0 || idChild != 0 || hwnd == IntPtr.Zero) return;
            WindowGroup g;
            if (!memberOf.TryGetValue(hwnd, out g)) return;
            DateTime until;
            if (suppress.TryGetValue(hwnd, out until) && DateTime.Now < until) return;
            try
            {
                if (N.IsIconic(hwnd)) { if (iconic.Add(hwnd)) { Reset(g); Apply(g, true, IntPtr.Zero); } return; }   // küçültülen pencerenin yerini diğerleri doldursun
                if (iconic.Remove(hwnd)) { Reset(g); Apply(g, true, IntPtr.Zero); return; }                            // geri açılınca yerine dönsün
                if (N.IsZoomed(hwnd)) { Detach(hwnd, true); return; }                                                  // büyütülen pencere gruptan çıkar
                RECT v, old;
                if (N.DwmGetWindowRect(hwnd, 9, out v, Marshal.SizeOf(typeof(RECT))) != 0 && !N.GetWindowRect(hwnd, out v)) return;
                if (!g.placed.TryGetValue(hwnd, out old)) return;
                bool sized = Math.Abs((v.Right - v.Left) - (old.Right - old.Left)) > 2 || Math.Abs((v.Bottom - v.Top) - (old.Bottom - old.Top)) > 2;
                if (!sized)
                {
                    // başlığından sürüklenip uzaklaştırılan pencere gruptan ayrılır
                    if (Math.Abs(v.Left - old.Left) > 60 || Math.Abs(v.Top - old.Top) > 60) Detach(hwnd, true);
                    return;
                }
                FromEdges(g, hwnd, v, old);
                Apply(g, false, hwnd);   // komşuları canlı olarak uydur; sürüklenen pencereye dokunma
                g.placed[hwnd] = v;
            }
            catch (Exception ex) { DockWindow.Log("Grup güncellenemedi: " + ex.Message); }
        }

        // Sürüklenen kenarlardan yeni sınır oranlarını çıkar
        void FromEdges(WindowGroup g, IntPtr h, RECT v, RECT old)
        {
            var vis = Visible(g); int i = vis.IndexOf(h), n = vis.Count;
            if (i < 0 || !Consistent(g, n)) return;
            var area = g.area;
            double W = area.Right - area.Left, H = area.Bottom - area.Top;
            Func<double, double> fx = px => (px - area.Left) / W, fy = py => (py - area.Top) / H;
            bool L = Math.Abs(v.Left - old.Left) > 2, R = Math.Abs(v.Right - old.Right) > 2, T = Math.Abs(v.Top - old.Top) > 2, B = Math.Abs(v.Bottom - old.Bottom) > 2;
            double right = fx(v.Right + Gap / 2.0), left = fx(v.Left - Gap / 2.0), bottom = fy(v.Bottom + Gap / 2.0), top = fy(v.Top - Gap / 2.0);
            switch (g.layout)
            {
                case "cols": if (R && i < n - 1) SetBoundary(g.a, i, right); if (L && i > 0) SetBoundary(g.a, i - 1, left); break;
                case "rows": if (B && i < n - 1) SetBoundary(g.a, i, bottom); if (T && i > 0) SetBoundary(g.a, i - 1, top); break;
                case "main":
                    if (i == 0) { if (R) SetBoundary(g.a, 0, right); }
                    else
                    {
                        if (L) SetBoundary(g.a, 0, left);
                        int j = i - 1, m = n - 1;
                        if (B && j < m - 1) SetBoundary(g.b, j, bottom);
                        if (T && j > 0) SetBoundary(g.b, j - 1, top);
                    }
                    break;
                case "grid":
                    int C = g.a.Count, Rr = g.b.Count, c = i % C, row = i / C;
                    if (R && c < C - 1) SetBoundary(g.a, c, right);
                    if (L && c > 0) SetBoundary(g.a, c - 1, left);
                    if (B && row < Rr - 1) SetBoundary(g.b, row, bottom);
                    if (T && row > 0) SetBoundary(g.b, row - 1, top);
                    break;
            }
        }

        // ---------------------------------------------------------- kenarlık rengi
        void Borders(WindowGroup g, IntPtr fg)
        {
            return;   // renkli kenarlık odağı bozuyordu: pencereler normal (macOS tarzı nötr) kenarlığıyla kalır
            foreach (var h in g.wins)
            {
                int c = h == fg ? 0x00FF840A : 0x00C28B5E;   // öndeki: parlak mavi, diğerleri: soluk mavi (COLORREF 0x00BBGGRR)
                MB.DwmSetWindowAttribute(h, 34, ref c, 4);
            }
        }

        void ResetBorder(IntPtr h)
        {
            if (!N.IsWindow(h)) return;
            int d = unchecked((int)0xFFFFFFFF);
            MB.DwmSetWindowAttribute(h, 34, ref d, 4);
            dock.RestyleWindow(h);   // macOS tarzı pencere stili açıksa onun kenarlığına dön
        }
    }
}
