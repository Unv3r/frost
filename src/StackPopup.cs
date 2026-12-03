// Frost yığın paneli: arama, sıralama, klasörlerde gezinme, çoklu seçim, sürükle-bırak,
// yeniden adlandırma, Hızlı Bakış (Boşluk) ve boyutlandırılabilir pencere
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Effects;
using System.Windows.Threading;

namespace Frost
{
    public class StackPopup : Window
    {
        static readonly FontFamily UiFont = new FontFamily("Segoe UI Variable Text, Segoe UI");
        static readonly FontFamily IconFont = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");
        static readonly CompareInfo Tr = new CultureInfo("tr-TR").CompareInfo;
        static readonly StringComparer TrCmp = StringComparer.Create(new CultureInfo("tr-TR"), true);
        const double Shadow = 30, MinW = 420, MinH = 300;

        readonly DockWindow dock;
        readonly Border panel, back, searchBox, quick;
        readonly TextBlock title, status, searchHint;
        readonly TextBox search;
        readonly WrapPanel grid;
        readonly ScrollViewer scroll;
        readonly StackPanel sortBar;
        readonly Slider sizeSlider;
        readonly ScaleTransform scale = new ScaleTransform(1, 1);

        // içerik
        StackCategory cat;                         // açılan yığın
        readonly Stack<string> pathStack = new Stack<string>();   // yığın içinde açılan klasörler
        List<StackItem> items = new List<StackItem>();
        List<StackItem> shown = new List<StackItem>();
        readonly Dictionary<StackItem, Border> cells = new Dictionary<StackItem, Border>();
        readonly HashSet<StackItem> selected = new HashSet<StackItem>();
        StackItem anchorItem;                      // Shift ile aralık seçimi için
        Point downAt; StackItem downItem;
        double anchorX, anchorY, anchorW; bool openRight;
        bool dark;
        TextBox renameBox;
        Brush fg, fg2, selBg, hoverBg, chipBg, chipSel;
        int pumpGen;

        public StackCategory Category { get { return IsVisible ? cat : null; } }
        DockConfig Cfg { get { return dock.Config; } }
        int IconPx { get { return Math.Max(40, Math.Min(128, Cfg.stackIconSize <= 0 ? 64 : Cfg.stackIconSize)); } }

        public StackPopup(DockWindow d)
        {
            dock = d;
            Title = "Frost Yığın";
            WindowStyle = WindowStyle.None; AllowsTransparency = true; Background = Brushes.Transparent;
            ShowInTaskbar = false; Topmost = true; ResizeMode = ResizeMode.NoResize;

            // ---- üst çubuk: geri, başlık, arama, sıralama, Gezgin'de aç
            back = Chip("", true, () => GoUp());
            back.Margin = new Thickness(0, 0, 8, 0);
            title = new TextBlock { FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
            searchHint = new TextBlock { Text = L.T("Ara"), FontSize = 13, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(26, 0, 0, 1), IsHitTestVisible = false };
            search = new TextBox { BorderThickness = new Thickness(0), Background = Brushes.Transparent, FontSize = 13, FontFamily = UiFont, VerticalContentAlignment = VerticalAlignment.Center, Margin = new Thickness(22, 0, 6, 0) };
            search.TextChanged += (s, e) => { searchHint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; Apply(); };
            var sg = new Grid();
            sg.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0), Opacity = 0.7 });
            sg.Children.Add(searchHint);
            sg.Children.Add(search);
            searchBox = new Border { Child = sg, Width = 170, Height = 28, CornerRadius = new CornerRadius(8), Margin = new Thickness(10, 0, 8, 0) };
            sortBar = new StackPanel { Orientation = Orientation.Horizontal };
            var openBtn = Chip("", true, () => OpenInExplorer());
            openBtn.Margin = new Thickness(8, 0, 0, 0);
            openBtn.ToolTip = L.T("Dosya Gezgini'nde aç");

            var top = new DockPanel { LastChildFill = true, Margin = new Thickness(0, 0, 0, 10) };
            var right = new StackPanel { Orientation = Orientation.Horizontal };
            right.Children.Add(searchBox); right.Children.Add(sortBar); right.Children.Add(openBtn);
            DockPanel.SetDock(back, Dock.Left); DockPanel.SetDock(right, Dock.Right);
            top.Children.Add(back); top.Children.Add(right); top.Children.Add(title);

            // ---- orta: öğe ızgarası
            grid = new WrapPanel();
            scroll = new ScrollViewer { Content = grid, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, Background = Brushes.Transparent };
            scroll.MouseLeftButtonDown += (s, e) => { if (e.OriginalSource == scroll || e.OriginalSource == grid) ClearSelection(); };

            // ---- alt çubuk: durum, simge boyutu, boyutlandırma tutamacı
            status = new TextBlock { FontSize = 12, FontFamily = UiFont, VerticalAlignment = VerticalAlignment.Center };
            sizeSlider = new Slider { Minimum = 40, Maximum = 128, Width = 120, Value = IconPx, VerticalAlignment = VerticalAlignment.Center, IsMoveToPointEnabled = true, Focusable = false };
            sizeSlider.ValueChanged += (s, e) => { Cfg.stackIconSize = (int)e.NewValue; Render(); };
            sizeSlider.PreviewMouseUp += (s, e) => dock.SaveSettings();
            var grip = new Thumb { Width = 16, Height = 16, Cursor = Cursors.SizeNWSE, Margin = new Thickness(10, 0, -6, -6), VerticalAlignment = VerticalAlignment.Bottom };
            grip.Template = GripTemplate();
            grip.DragDelta += (s, e) => ResizeBy(e.HorizontalChange, e.VerticalChange);
            grip.DragCompleted += (s, e) => { Cfg.stackPopupW = (int)Width; Cfg.stackPopupH = (int)Height; dock.SaveSettings(); };
            var bottom = new DockPanel { Margin = new Thickness(0, 8, 0, 0), LastChildFill = true };
            var br = new StackPanel { Orientation = Orientation.Horizontal };
            br.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 11, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0), Opacity = 0.6 });
            br.Children.Add(sizeSlider);
            br.Children.Add(new TextBlock { Text = "", FontFamily = IconFont, FontSize = 15, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(6, 0, 0, 0), Opacity = 0.6 });
            br.Children.Add(grip);
            DockPanel.SetDock(br, Dock.Right);
            bottom.Children.Add(br); bottom.Children.Add(status);

            // ---- Hızlı Bakış katmanı
            quick = new Border { Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(14), Margin = new Thickness(-6) };
            quick.MouseLeftButtonUp += (s, e) => CloseQuickLook();

            var body = new DockPanel { Margin = new Thickness(14, 12, 14, 10) };
            DockPanel.SetDock(top, Dock.Top); DockPanel.SetDock(bottom, Dock.Bottom);
            body.Children.Add(top); body.Children.Add(bottom); body.Children.Add(scroll);
            var layers = new Grid();
            layers.Children.Add(body);
            layers.Children.Add(quick);

            panel = new Border
            {
                Child = layers, CornerRadius = new CornerRadius(18), BorderThickness = new Thickness(1), Margin = new Thickness(Shadow),
                RenderTransformOrigin = new Point(0, 0), RenderTransform = scale,
                Effect = new DropShadowEffect { BlurRadius = 30, ShadowDepth = 8, Direction = 270, Opacity = 0.35 }
            };
            Content = panel;
            TextOptions.SetTextFormattingMode(panel, TextFormattingMode.Display);

            Deactivated += (s, e) => { if (renameBox == null && !dropping) CloseSoft(); };

            // ---- dosya bırakma: panelin boş yerine = şu anki klasöre (yığında masaüstüne)
            AllowDrop = true;
            DragEventHandler over = (s, e) =>
            {
                if (e.Handled) return;   // bir klasör hücresi zaten karşıladı
                e.Effects = FileDrops.EffectFor(e, DropTarget);
                ShowDropHint(e.Effects, null);
                e.Handled = true;
            };
            DragEnter += over;
            DragOver += over;
            DragLeave += (s, e) => ShowDropHint(DragDropEffects.None, null);
            Drop += (s, e) =>
            {
                ShowDropHint(DragDropEffects.None, null);
                if (e.Handled) return;
                e.Handled = true;
                DoDrop(e, DropTarget);
            };
            PreviewKeyDown += OnKey;
            PreviewTextInput += (s, e) =>
            {
                // panelde yazmaya başlayınca arama kutusuna geçer
                if (renameBox != null || search.IsKeyboardFocused || string.IsNullOrEmpty(e.Text) || char.IsControl(e.Text[0]) || e.Text == " ") return;
                search.Focus();
                search.Text += e.Text;
                search.CaretIndex = search.Text.Length;
                e.Handled = true;
            };
        }

        static Brush B(string hex) { var b = (SolidColorBrush)new BrushConverter().ConvertFromString(hex); b.Freeze(); return b; }

        static ControlTemplate GripTemplate()
        {
            const string x = @"<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' TargetType='Thumb'>
 <Grid Background='Transparent'>
  <Path Data='M 14,4 L 4,14 M 14,9 L 9,14' Stroke='#808080' StrokeThickness='1.3' StrokeStartLineCap='Round' StrokeEndLineCap='Round'/>
 </Grid>
</ControlTemplate>";
            return (ControlTemplate)System.Windows.Markup.XamlReader.Parse(x);
        }

        Border Chip(string glyph, bool icon, Action click)
        {
            var b = new Border
            {
                CornerRadius = new CornerRadius(7), Padding = new Thickness(8, 4, 8, 4), Cursor = Cursors.Hand, VerticalAlignment = VerticalAlignment.Center,
                Child = new TextBlock { Text = glyph, FontFamily = icon ? IconFont : UiFont, FontSize = icon ? 13 : 12.5 }
            };
            b.MouseEnter += (s, e) => { if (!"on".Equals(b.Tag)) b.Background = hoverBg; };
            b.MouseLeave += (s, e) => { if (!"on".Equals(b.Tag)) b.Background = chipBg; };
            b.MouseLeftButtonUp += (s, e) => { e.Handled = true; click(); };
            return b;
        }

        void Theme()
        {
            dark = dock.IsDark;
            fg = B(dark ? "#FFF2F2F7" : "#FF1D1D1F");
            fg2 = B(dark ? "#FF98989F" : "#FF6E6E73");
            selBg = B(Accent.Hex(dark, dark ? (byte)0x4D : (byte)0x33));
            hoverBg = B(dark ? "#26FFFFFF" : "#14000000");
            chipBg = Brushes.Transparent;
            chipSel = B(dark ? "#40FFFFFF" : "#1F000000");
            panel.Background = B(dark ? "#F2242426" : "#F5F7F7F9");
            panel.BorderBrush = B(dark ? "#2EFFFFFF" : "#B3FFFFFF");
            title.Foreground = fg; status.Foreground = fg2;
            searchBox.Background = B(dark ? "#1FFFFFFF" : "#12000000");
            search.Foreground = fg; search.CaretBrush = fg; searchHint.Foreground = fg2;
            ((TextBlock)((Grid)searchBox.Child).Children[0]).Foreground = fg;
            quick.Background = B(dark ? "#F21C1C1E" : "#F7FFFFFF");
            foreach (var tb in FindTexts(back)) tb.Foreground = fg;
            BuildSortBar();
        }

        static IEnumerable<TextBlock> FindTexts(Border b) { var t = b.Child as TextBlock; if (t != null) yield return t; }

        void BuildSortBar()
        {
            sortBar.Children.Clear();
            string[][] modes = { new[] { "date", L.T("Tarih") }, new[] { "name", L.T("Ad") }, new[] { "size", L.T("Boyut") }, new[] { "kind", L.T("Tür") } };
            var wrap = new StackPanel { Orientation = Orientation.Horizontal };
            foreach (var m in modes)
            {
                string key = m[0];
                var chip = Chip(m[1], false, () => { Cfg.stackSort = key; dock.SaveSettings(); BuildSortBar(); Apply(); });
                bool on = (Cfg.stackSort ?? "date") == key;
                chip.Tag = on ? "on" : null;
                chip.Background = on ? chipSel : chipBg;
                ((TextBlock)chip.Child).Foreground = fg;
                chip.Padding = new Thickness(9, 3, 9, 4);
                wrap.Children.Add(chip);
            }
            sortBar.Children.Add(new Border { Child = wrap, CornerRadius = new CornerRadius(8), Padding = new Thickness(2), Background = B(dark ? "#14FFFFFF" : "#0D000000") });
        }

        // ---------------------------------------------------------- açma / kapama
        public void Open(StackCategory c, double anchorLeft, double anchorTop, double anchorWidth, bool stacksOnLeft)
        {
            anchorX = anchorLeft; anchorY = anchorTop; anchorW = anchorWidth; openRight = stacksOnLeft;
            cat = c;
            pathStack.Clear();
            search.Text = "";
            Theme();
            LoadItems();
            SizeAndPlace();
            if (!IsVisible) Show();
            Activate();
            Keyboard.Focus(this);
            var dur = TimeSpan.FromMilliseconds(150);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            scale.CenterX = openRight ? 0 : Width - Shadow * 2;
            panel.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, dur));
            scale.BeginAnimation(ScaleTransform.ScaleXProperty, new DoubleAnimation(0.94, 1, dur) { EasingFunction = ease });
            scale.BeginAnimation(ScaleTransform.ScaleYProperty, new DoubleAnimation(0.94, 1, dur) { EasingFunction = ease });
        }

        // Masaüstü değişince (dosya eklendi/silindi) açık paneli tazele
        public void Refresh(StackCategory c)
        {
            if (!IsVisible) return;
            cat = c;
            LoadItems();
        }

        public void CloseSoft()
        {
            if (!IsVisible) return;
            CloseQuickLook();
            var a = new DoubleAnimation(0, TimeSpan.FromMilliseconds(110));
            a.Completed += (s, e) => Hide();
            panel.BeginAnimation(OpacityProperty, a);
        }

        void SizeAndPlace()
        {
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            double w = Cfg.stackPopupW, h = Cfg.stackPopupH;
            if (w <= 0 || h <= 0)
            {
                // otomatik: öğe sayısına göre makul bir boyut
                int cols = Math.Max(4, Math.Min(7, (int)Math.Ceiling(Math.Sqrt(Math.Max(1, items.Count) * 1.6))));
                int rows = Math.Max(2, Math.Min(5, (int)Math.Ceiling(items.Count / (double)cols)));
                w = cols * (IconPx + 44) + 28 + Shadow * 2 + 20;
                h = rows * (IconPx + 66) + 110 + Shadow * 2;
            }
            w = Math.Max(MinW + Shadow * 2, Math.Min(sw - 40, w));
            h = Math.Max(MinH + Shadow * 2, Math.Min(sh - 80, h));
            Width = w; Height = h;
            Left = openRight ? anchorX + anchorW + 4 - Shadow : anchorX - w + Shadow - 4;
            Left = Math.Max(-Shadow + 8, Math.Min(sw - w + Shadow - 8, Left));
            Top = Math.Max(30 - Shadow + 8, Math.Min(sh - h + Shadow - 90, anchorY - Shadow));
        }

        void ResizeBy(double dx, double dy)
        {
            double sw = SystemParameters.PrimaryScreenWidth, sh = SystemParameters.PrimaryScreenHeight;
            Width = Math.Max(MinW + Shadow * 2, Math.Min(sw - Left, Width + dx));
            Height = Math.Max(MinH + Shadow * 2, Math.Min(sh - Top, Height + dy));
        }

        // ---------------------------------------------------------- içerik
        string CurrentFolder { get { return pathStack.Count > 0 ? pathStack.Peek() : null; } }

        void LoadItems()
        {
            if (CurrentFolder == null) items = cat.items.ToList();
            else
            {
                items = new List<StackItem>();
                try
                {
                    foreach (var fi in new DirectoryInfo(CurrentFolder).EnumerateFileSystemInfos())
                        if ((fi.Attributes & FileAttributes.Hidden) == 0 && !fi.Name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                            items.Add(StackItem.From(fi));
                }
                catch (Exception ex) { DockWindow.Log("Klasör okunamadı: " + ex.Message); }
            }
            back.Visibility = pathStack.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
            title.Text = CurrentFolder == null ? cat.title : System.IO.Path.GetFileName(CurrentFolder);
            selected.Clear(); anchorItem = null;
            Apply();
        }

        void Apply()
        {
            string q = search.Text.Trim();
            const CompareOptions co = CompareOptions.IgnoreCase | CompareOptions.IgnoreNonSpace;
            IEnumerable<StackItem> list = q.Length == 0 ? items : items.Where(i => Tr.IndexOf(i.name, q, co) >= 0);
            switch (Cfg.stackSort ?? "date")
            {
                case "name": list = list.OrderBy(i => i.isDir ? 0 : 1).ThenBy(i => i.name, TrCmp); break;
                case "size": list = list.OrderByDescending(i => i.size).ThenBy(i => i.name, TrCmp); break;
                case "kind": list = list.OrderBy(i => i.isDir ? 0 : 1).ThenBy(i => System.IO.Path.GetExtension(i.path).ToLowerInvariant()).ThenBy(i => i.name, TrCmp); break;
                default: list = list.OrderByDescending(i => i.modified); break;
            }
            shown = list.ToList();
            selected.RemoveWhere(i => !shown.Contains(i));
            Render();
        }

        void Render()
        {
            grid.Children.Clear();
            cells.Clear();
            int gen = ++pumpGen;
            var queue = new List<KeyValuePair<Image, StackItem>>();
            foreach (var it in shown) { var c = ItemCell(it, queue); cells[it] = c; grid.Children.Add(c); }
            if (shown.Count == 0)
                grid.Children.Add(new TextBlock { Text = search.Text.Length > 0 ? L.T("Eşleşen dosya yok") : L.T("Bu klasör boş"), Foreground = fg2, FontSize = 13, FontFamily = UiFont, Margin = new Thickness(12, 20, 12, 20) });
            PaintSelection();
            // küçük resimleri arayüzü dondurmadan sırayla yükle
            int i = 0;
            int size = IconPx > 64 ? 256 : 128;
            Action pump = null;
            pump = () =>
            {
                if (gen != pumpGen) return;
                for (int n = 0; n < 4 && i < queue.Count; n++, i++)
                {
                    var kv = queue[i];
                    kv.Key.Source = IsPhoto(kv.Value.path) ? Shell.Thumb(kv.Value.path, true, size) : Shell.Icon(kv.Value.path, true, size);
                }
                if (i < queue.Count) Dispatcher.BeginInvoke(DispatcherPriority.Background, pump);
            };
            Dispatcher.BeginInvoke(DispatcherPriority.Background, pump);
        }

        static bool IsPhoto(string path)
        {
            switch (System.IO.Path.GetExtension(path).ToLowerInvariant())
            {
                case ".jpg": case ".jpeg": case ".png": case ".gif": case ".bmp": case ".webp": case ".heic": case ".tif": case ".tiff": return true;
                default: return false;
            }
        }

        Border ItemCell(StackItem it, List<KeyValuePair<Image, StackItem>> queue)
        {
            int px = IconPx;
            bool photo = IsPhoto(it.path);
            var img = new Image { Width = px, Height = px, Stretch = photo ? Stretch.UniformToFill : Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
            queue.Add(new KeyValuePair<Image, StackItem>(img, it));
            FrameworkElement pic = photo ? (FrameworkElement)new Border { Width = px, Height = px, CornerRadius = new CornerRadius(6), ClipToBounds = true, Child = img } : img;
            var name = new TextBlock
            {
                Text = it.name, FontSize = 12, FontFamily = UiFont, Foreground = fg, TextAlignment = TextAlignment.Center,
                TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, MaxHeight = 34, Margin = new Thickness(0, 6, 0, 0)
            };
            var sp = new StackPanel();
            sp.Children.Add(pic);
            sp.Children.Add(name);
            var cell = new Border { Child = sp, Width = px + 40, Padding = new Thickness(6, 8, 6, 6), Margin = new Thickness(3), CornerRadius = new CornerRadius(10), Background = Brushes.Transparent, Tag = it };
            cell.ToolTip = it.name + "\n" + Describe(it);
            cell.MouseEnter += (s, e) => { if (!selected.Contains(it)) cell.Background = hoverBg; };
            cell.MouseLeave += (s, e) => { if (!selected.Contains(it)) cell.Background = Brushes.Transparent; };
            cell.MouseLeftButtonDown += (s, e) =>
            {
                e.Handled = true;
                if (e.ClickCount == 2) { OpenItem(it); return; }
                bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
                if (shift && anchorItem != null && shown.Contains(anchorItem))
                {
                    int a = shown.IndexOf(anchorItem), b = shown.IndexOf(it);
                    if (!ctrl) selected.Clear();
                    for (int k = Math.Min(a, b); k <= Math.Max(a, b); k++) selected.Add(shown[k]);
                }
                else if (ctrl) { if (!selected.Remove(it)) selected.Add(it); anchorItem = it; }
                else if (!selected.Contains(it)) { selected.Clear(); selected.Add(it); anchorItem = it; }
                PaintSelection();
                downAt = e.GetPosition(this); downItem = it;
            };
            cell.MouseLeftButtonUp += (s, e) =>
            {
                // seçili birden çok öğeden birine sürüklemeden tıklanınca sadece o kalsın
                if (downItem == it && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0 && selected.Count > 1)
                { selected.Clear(); selected.Add(it); anchorItem = it; PaintSelection(); }
                downItem = null;
            };
            cell.MouseMove += (s, e) =>
            {
                if (downItem != it || e.LeftButton != MouseButtonState.Pressed) return;
                var p = e.GetPosition(this);
                if (Math.Abs(p.X - downAt.X) < 6 && Math.Abs(p.Y - downAt.Y) < 6) return;
                downItem = null;
                var paths = (selected.Contains(it) ? selected.Select(x => x.path) : new[] { it.path }).ToArray();
                try { DragDrop.DoDragDrop(cell, new DataObject(DataFormats.FileDrop, paths), DragDropEffects.Copy | DragDropEffects.Move | DragDropEffects.Link); }
                catch (Exception ex) { DockWindow.Log("Sürükleme hatası: " + ex.Message); }
            };
            cell.MouseRightButtonUp += (s, e) =>
            {
                e.Handled = true;
                if (!selected.Contains(it)) { selected.Clear(); selected.Add(it); anchorItem = it; PaintSelection(); }
                ItemMenu(it);
            };
            if (it.isDir)
            {
                // klasörün üstüne bırakılan öğe o klasörün içine gider
                cell.AllowDrop = true;
                DragEventHandler over = (s, e) =>
                {
                    e.Effects = FileDrops.EffectFor(e, it.path);
                    e.Handled = true;
                    cell.Background = e.Effects == DragDropEffects.None ? Brushes.Transparent : B(Accent.Hex(dark, 0x66));
                    ShowDropHint(e.Effects, it.name);
                };
                cell.DragEnter += over;
                cell.DragOver += over;
                cell.DragLeave += (s, e) => { cell.Background = selected.Contains(it) ? selBg : Brushes.Transparent; };
                cell.Drop += (s, e) =>
                {
                    e.Handled = true;
                    cell.Background = selected.Contains(it) ? selBg : Brushes.Transparent;
                    ShowDropHint(DragDropEffects.None, null);
                    DoDrop(e, it.path);
                };
            }
            return cell;
        }

        static string Describe(StackItem it)
        {
            string when = it.modified.ToString(L.T("d MMMM yyyy HH:mm"), L.Culture);
            return it.isDir ? L.T("Klasör · ") + when : FormatSize(it.size) + " · " + when;
        }

        static string FormatSize(long b)
        {
            if (b < 1024) return b + " B";
            double k = b / 1024.0;
            if (k < 1024) return k.ToString("0", L.Culture) + " KB";
            double m = k / 1024.0;
            if (m < 1024) return m.ToString("0.#", L.Culture) + " MB";
            return (m / 1024.0).ToString("0.##", L.Culture) + " GB";
        }

        void PaintSelection()
        {
            foreach (var kv in cells) kv.Value.Background = selected.Contains(kv.Key) ? selBg : Brushes.Transparent;
            string s = shown.Count + L.T(" öğe");
            if (selected.Count > 0)
            {
                s += "  ·  " + selected.Count + L.T(" seçili");
                long total = selected.Where(x => !x.isDir).Sum(x => x.size);
                if (total > 0) s += " (" + FormatSize(total) + ")";
            }
            if (CurrentFolder != null) s += "  ·  " + CurrentFolder;
            status.Text = s;
        }

        void ClearSelection() { selected.Clear(); anchorItem = null; PaintSelection(); }

        // ---------------------------------------------------------- dosya bırakma
        bool dropping;
        string DropTarget { get { return CurrentFolder ?? FileDrops.Desktop; } }

        void ShowDropHint(DragDropEffects eff, string folderName)
        {
            if (eff == DragDropEffects.None) { panel.BorderBrush = B(dark ? "#2EFFFFFF" : "#B3FFFFFF"); panel.BorderThickness = new Thickness(1); PaintSelection(); return; }
            panel.BorderBrush = B(Accent.Hex(dark));
            panel.BorderThickness = new Thickness(2);
            string where = folderName ?? (CurrentFolder != null ? System.IO.Path.GetFileName(CurrentFolder) : L.T("Masaüstü"));
            status.Text = (eff == DragDropEffects.Move ? L.T("Taşınacak: ") : L.T("Kopyalanacak: ")) + where;
        }

        void DoDrop(DragEventArgs e, string target)
        {
            var files = FileDrops.Files(e.Data);
            var eff = FileDrops.EffectFor(e, target);
            if (files == null || eff == DragDropEffects.None) return;
            e.Effects = eff;
            dropping = true;   // Windows'un ilerleme penceresi açılınca panel kapanmasın
            FileDrops.Transfer(files, target, eff == DragDropEffects.Move, () =>
            {
                dropping = false;
                if (IsVisible && CurrentFolder != null) LoadItems();   // klasör içindeysek listeyi tazele (masaüstü izleyicisi yığınları kendisi yeniler)
            });
        }

        // ---------------------------------------------------------- eylemler
        void OpenItem(StackItem it)
        {
            if (it.isDir) { pathStack.Push(it.path); search.Text = ""; LoadItems(); return; }   // klasörün içine gir
            try { Process.Start(new ProcessStartInfo(it.path) { UseShellExecute = true, WorkingDirectory = System.IO.Path.GetDirectoryName(it.path) }); }
            catch (Exception ex) { DockWindow.Log("Açılamadı (" + it.path + "): " + ex.Message); }
            CloseSoft();
        }

        void GoUp()
        {
            if (pathStack.Count == 0) return;
            pathStack.Pop();
            search.Text = "";
            LoadItems();
        }

        void OpenInExplorer()
        {
            try
            {
                if (CurrentFolder != null) Process.Start("explorer.exe", "\"" + CurrentFolder + "\"");
                else if (selected.Count == 1) Process.Start("explorer.exe", "/select,\"" + selected.First().path + "\"");
                else Process.Start("explorer.exe", "\"" + Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory) + "\"");
            }
            catch { }
            CloseSoft();
        }

        void Recycle(IEnumerable<StackItem> list)
        {
            foreach (var it in list.ToList())
            {
                try
                {
                    if (it.isDir) Microsoft.VisualBasic.FileIO.FileSystem.DeleteDirectory(it.path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    else Microsoft.VisualBasic.FileIO.FileSystem.DeleteFile(it.path, Microsoft.VisualBasic.FileIO.UIOption.OnlyErrorDialogs, Microsoft.VisualBasic.FileIO.RecycleOption.SendToRecycleBin);
                    items.Remove(it);
                }
                catch (Exception ex) { DockWindow.Log("Çöpe taşınamadı: " + ex.Message); }
            }
            selected.Clear();
            Apply();
        }

        void ItemMenu(StackItem it)
        {
            var res = dock.MenuRes;
            var cm = new ContextMenu { Style = (Style)res["DockMenu"], Placement = PlacementMode.MousePoint, PlacementTarget = this };
            Action<string, Action> add = (t, a) => { var m = new MenuItem { Header = t, Style = (Style)res["DockMenuItem"] }; m.Click += (s, e) => a(); cm.Items.Add(m); };
            bool many = selected.Count > 1;
            if (!many)
            {
                add(it.isDir ? L.T("Klasörü Aç") : L.T("Aç"), () => OpenItem(it));
                if (it.isDir) add(L.T("Dosya Gezgini'nde Aç"), () => { try { Process.Start("explorer.exe", "\"" + it.path + "\""); } catch { } CloseSoft(); });
                add(L.T("Hızlı Bakış  (Boşluk)"), () => QuickLook(it));
                add(L.T("Konumunu Göster"), () => { try { Process.Start("explorer.exe", "/select,\"" + it.path + "\""); } catch { } CloseSoft(); });
                add(L.T("Yeniden Adlandır  (F2)"), () => BeginRename(it));
                add(L.T("Yolu Kopyala"), () => { try { Clipboard.SetText(it.path); } catch { } });
            }
            else add(L.T("Yolları Kopyala"), () => { try { Clipboard.SetText(string.Join(Environment.NewLine, selected.Select(x => x.path))); } catch { } });
            cm.Items.Add(new Separator { Style = (Style)res["DockSep"] });
            add(many ? L.T(selected.Count + " öğeyi Çöp Kutusuna Taşı", "Move " + selected.Count + " Items to Trash") : L.T("Çöp Kutusuna Taşı"), () => Recycle(selected.ToList()));
            cm.IsOpen = true;
        }

        // ---------------------------------------------------------- yeniden adlandırma
        void BeginRename(StackItem it)
        {
            Border cell;
            if (!cells.TryGetValue(it, out cell)) return;
            var sp = (StackPanel)cell.Child;
            var label = (TextBlock)sp.Children[1];
            string full = System.IO.Path.GetFileName(it.path);
            renameBox = new TextBox { Text = full, FontSize = 12, FontFamily = UiFont, TextAlignment = TextAlignment.Center, Margin = new Thickness(0, 6, 0, 0), Foreground = fg, CaretBrush = fg, Background = B(dark ? "#33FFFFFF" : "#FFFFFFFF") };
            sp.Children[1] = renameBox;
            renameBox.Focus();
            int dot = it.isDir ? -1 : full.LastIndexOf('.');
            renameBox.Select(0, dot > 0 ? dot : full.Length);
            Action<bool> finish = null;
            finish = commit =>
            {
                if (renameBox == null) return;
                string newName = renameBox.Text.Trim();
                renameBox = null;
                sp.Children[1] = label;
                if (!commit || newName.Length == 0 || newName == full) return;
                try
                {
                    string dest = System.IO.Path.Combine(System.IO.Path.GetDirectoryName(it.path), newName);
                    if (it.isDir) Directory.Move(it.path, dest); else File.Move(it.path, dest);
                    it.path = dest;
                    it.name = it.isDir || !(newName.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) || newName.EndsWith(".url", StringComparison.OrdinalIgnoreCase)) ? newName : System.IO.Path.GetFileNameWithoutExtension(newName);
                    label.Text = it.name;
                }
                catch (Exception ex) { MessageBox.Show(this, L.T("Yeniden adlandırılamadı: ") + ex.Message, "Frost", MessageBoxButton.OK, MessageBoxImage.Warning); }
            };
            renameBox.KeyDown += (s, e) => { if (e.Key == Key.Enter) { e.Handled = true; finish(true); } else if (e.Key == Key.Escape) { e.Handled = true; finish(false); } };
            renameBox.LostKeyboardFocus += (s, e) => finish(true);
        }

        // ---------------------------------------------------------- Hızlı Bakış
        void QuickLook(StackItem it)
        {
            var sp = new DockPanel { Margin = new Thickness(18) };
            var caption = new StackPanel { Margin = new Thickness(0, 12, 0, 0) };
            caption.Children.Add(new TextBlock { Text = it.name, Foreground = fg, FontSize = 15, FontWeight = FontWeights.SemiBold, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis });
            caption.Children.Add(new TextBlock { Text = Describe(it) + L.T("   ·   Kapatmak için Boşluk / Esc"), Foreground = fg2, FontSize = 12, FontFamily = UiFont, HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 3, 0, 0) });
            DockPanel.SetDock(caption, Dock.Bottom);
            sp.Children.Add(caption);
            if (IsPhoto(it.path))
            {
                // fotoğrafın kendisi, pencereye sığacak şekilde
                try
                {
                    var bi = new System.Windows.Media.Imaging.BitmapImage();
                    bi.BeginInit(); bi.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; bi.DecodePixelWidth = 1600;
                    bi.UriSource = new Uri(it.path); bi.EndInit(); bi.Freeze();
                    var img = new Image { Source = bi, Stretch = Stretch.Uniform };
                    RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.HighQuality);
                    sp.Children.Add(new Border { Child = img, CornerRadius = new CornerRadius(8), ClipToBounds = true });
                }
                catch { sp.Children.Add(new Image { Source = Shell.Icon(it.path, true, 256), Width = 160, Height = 160 }); }
            }
            else if (!it.isDir && IsText(it.path) && it.size < 512 * 1024)
            {
                // metin dosyasının ilk satırları
                string text;
                try { text = string.Join("\n", File.ReadLines(it.path).Take(200)); } catch { text = ""; }
                sp.Children.Add(new ScrollViewer
                {
                    VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                    Content = new TextBlock { Text = text, Foreground = fg, FontFamily = new FontFamily("Cascadia Mono, Consolas"), FontSize = 12.5, TextWrapping = TextWrapping.Wrap }
                });
            }
            else sp.Children.Add(new Image { Source = Shell.Thumb(it.path, true, 256), Width = 180, Height = 180, VerticalAlignment = VerticalAlignment.Center });
            quick.Child = sp;
            quick.Visibility = Visibility.Visible;
            quick.BeginAnimation(OpacityProperty, new DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(130)));
        }

        static bool IsText(string path)
        {
            switch (System.IO.Path.GetExtension(path).ToLowerInvariant())
            {
                case ".txt": case ".md": case ".json": case ".xml": case ".csv": case ".log": case ".ini": case ".cs": case ".js": case ".ts": case ".py": case ".html": case ".htm": case ".css": case ".ps1": case ".bat": return true;
                default: return false;
            }
        }

        bool QuickOpen { get { return quick.Visibility == Visibility.Visible; } }

        void CloseQuickLook()
        {
            if (!QuickOpen) return;
            quick.Visibility = Visibility.Collapsed;
            quick.Child = null;
        }

        // ---------------------------------------------------------- klavye
        void OnKey(object sender, KeyEventArgs e)
        {
            if (renameBox != null) return;   // yeniden adlandırırken tuşlar kutuya gitsin
            bool inSearch = search.IsKeyboardFocused;
            switch (e.Key)
            {
                case Key.Escape:
                    if (QuickOpen) CloseQuickLook();
                    else if (search.Text.Length > 0) search.Text = "";
                    else CloseSoft();
                    e.Handled = true; break;
                case Key.Space:
                    if (inSearch) return;
                    if (QuickOpen) CloseQuickLook();
                    else if (selected.Count > 0) QuickLook(anchorItem != null && selected.Contains(anchorItem) ? anchorItem : selected.First());
                    e.Handled = true; break;
                case Key.Enter:
                    if (selected.Count == 1) OpenItem(selected.First());
                    else if (selected.Count == 0 && shown.Count > 0 && inSearch) OpenItem(shown[0]);
                    e.Handled = true; break;
                case Key.Back:
                    if (inSearch && search.Text.Length > 0) return;
                    GoUp(); e.Handled = true; break;
                case Key.Delete:
                    if (inSearch || selected.Count == 0) return;
                    Recycle(selected.ToList()); e.Handled = true; break;
                case Key.F2:
                    if (selected.Count == 1) BeginRename(selected.First());
                    e.Handled = true; break;
                case Key.A:
                    if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && !inSearch)
                    { foreach (var it in shown) selected.Add(it); PaintSelection(); e.Handled = true; }
                    break;
            }
        }
    }
}
