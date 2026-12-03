// Yığınlara ve yığın paneline dosya bırakma: Windows'un kurallarıyla taşı/kopyala,
// Windows'un kendi ilerleme ve "değiştir/atla" pencereleriyle, arka planda
using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using Microsoft.VisualBasic.FileIO;

namespace Frost
{
    public static class FileDrops
    {
        public static string Desktop { get { return Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory); } }

        public static string[] Files(IDataObject data)
        {
            if (data == null || !data.GetDataPresent(DataFormats.FileDrop)) return null;
            return data.GetData(DataFormats.FileDrop) as string[];
        }

        static bool SameDrive(string a, string b)
        {
            try { return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)), Path.GetPathRoot(Path.GetFullPath(b)), StringComparison.OrdinalIgnoreCase); }
            catch { return false; }
        }

        // Windows kuralı: aynı diskte taşı, başka diskte kopyala; Ctrl = kopyala, Shift = taşı
        public static DragDropEffects EffectFor(DragEventArgs e, string targetDir)
        {
            var files = Files(e.Data);
            if (files == null || files.Length == 0 || string.IsNullOrEmpty(targetDir)) return DragDropEffects.None;
            // zaten hedef klasördeyse ya da bir klasörü kendi içine bırakıyorsa yok say
            if (files.All(f => string.Equals(Path.GetDirectoryName(f), targetDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None;
            if (files.Any(f => targetDir.StartsWith(f.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase) || string.Equals(f.TrimEnd('\\'), targetDir.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))) return DragDropEffects.None;
            bool ctrl = (e.KeyStates & DragDropKeyStates.ControlKey) != 0, shift = (e.KeyStates & DragDropKeyStates.ShiftKey) != 0;
            DragDropEffects want = ctrl ? DragDropEffects.Copy : shift ? DragDropEffects.Move : (SameDrive(files[0], targetDir) ? DragDropEffects.Move : DragDropEffects.Copy);
            if ((e.AllowedEffects & want) != 0) return want;
            if ((e.AllowedEffects & DragDropEffects.Copy) != 0) return DragDropEffects.Copy;
            if ((e.AllowedEffects & DragDropEffects.Move) != 0) return DragDropEffects.Move;
            return DragDropEffects.None;
        }

        // Taşıma/kopyalamayı arka planda, Windows'un kendi pencereleriyle yapar; bitince done() arayüz iş parçacığında çağrılır
        public static void Transfer(string[] files, string targetDir, bool move, Action done)
        {
            var disp = Application.Current != null ? Application.Current.Dispatcher : null;
            var t = new Thread(() =>
            {
                foreach (var src in files)
                {
                    try
                    {
                        string dest = Path.Combine(targetDir, Path.GetFileName(src.TrimEnd('\\')));
                        if (string.Equals(src.TrimEnd('\\'), dest, StringComparison.OrdinalIgnoreCase)) continue;
                        if (Directory.Exists(src))
                        {
                            if (move) FileSystem.MoveDirectory(src, dest, UIOption.AllDialogs, UICancelOption.DoNothing);
                            else FileSystem.CopyDirectory(src, dest, UIOption.AllDialogs, UICancelOption.DoNothing);
                        }
                        else if (File.Exists(src))
                        {
                            if (move) FileSystem.MoveFile(src, dest, UIOption.AllDialogs, UICancelOption.DoNothing);
                            else FileSystem.CopyFile(src, dest, UIOption.AllDialogs, UICancelOption.DoNothing);
                        }
                    }
                    catch (Exception ex) { DockWindow.Log((move ? "Taşınamadı: " : "Kopyalanamadı: ") + src + " → " + ex.Message); }
                }
                if (done != null && disp != null) disp.BeginInvoke(done);
            });
            t.SetApartmentState(ApartmentState.STA);   // Windows'un dosya işlemi pencereleri için
            t.IsBackground = true;
            t.Start();
        }
    }
}
