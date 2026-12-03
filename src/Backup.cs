// Ayarları yedekleme ve taşıma: Frost ayarları, çalışma alanları, notlar ve hatırlatıcılar tek bir .frost dosyasına yazılır.
// Geri yüklerken dosyalar "import" klasörüne konur ve Frost yeniden başlarken (hiçbir şey kaydetmeden önce) yerlerine geçer.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Web.Script.Serialization;

namespace Frost
{
    public static class Backup
    {
        static readonly string[] Files = { "dock.json", "workspaces.json", "notes.txt", "reminders.json" };
        static string PendingDir { get { return Path.Combine(DockWindow.Dir, "import"); } }

        public static void Export(string target)
        {
            var files = new Dictionary<string, string>();
            foreach (var f in Files)
            {
                string p = Path.Combine(DockWindow.Dir, f);
                if (File.Exists(p)) files[f] = Convert.ToBase64String(File.ReadAllBytes(p));
            }
            var doc = new Dictionary<string, object>
            {
                { "app", "Frost" }, { "version", 1 }, { "created", DateTime.Now.ToString("s") },
                { "files", files }
            };
            File.WriteAllText(target, new JavaScriptSerializer().Serialize(doc));
            DockWindow.Log("Ayarlar dışa aktarıldı: " + files.Count + " dosya");
        }

        // Dosyayı doğrular ve içindeki dosyaların adlarını döndürür; geçersizse hata fırlatır
        public static List<string> Stage(string source)
        {
            var doc = new JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(source));
            object app; object files;
            if (doc == null || !doc.TryGetValue("app", out app) || (app as string) != "Frost" || !doc.TryGetValue("files", out files) || !(files is Dictionary<string, object>))
                throw new InvalidDataException(L.T("Bu bir Frost yedek dosyası değil.", "This is not a Frost backup file."));
            var names = new List<string>();
            if (Directory.Exists(PendingDir)) Directory.Delete(PendingDir, true);
            Directory.CreateDirectory(PendingDir);
            foreach (var kv in (Dictionary<string, object>)files)
            {
                if (Array.IndexOf(Files, kv.Key) < 0) continue;   // yalnızca bilinen dosyalar; yol içeren adlar yok sayılır
                File.WriteAllBytes(Path.Combine(PendingDir, kv.Key), Convert.FromBase64String((string)kv.Value));
                names.Add(kv.Key);
            }
            if (names.Count == 0) { Directory.Delete(PendingDir, true); throw new InvalidDataException(L.T("Yedek dosyası boş.", "The backup file is empty.")); }
            return names;
        }

        // Frost açılırken, ayarlar okunmadan önce çağrılır
        public static void ApplyPending()
        {
            try
            {
                if (!Directory.Exists(PendingDir)) return;
                string keep = Path.Combine(DockWindow.Dir, "backup", "before-import-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                foreach (var f in Files)
                {
                    string src = Path.Combine(PendingDir, f), dst = Path.Combine(DockWindow.Dir, f);
                    if (!File.Exists(src)) continue;
                    if (File.Exists(dst)) { Directory.CreateDirectory(keep); File.Copy(dst, Path.Combine(keep, f), true); }
                    File.Copy(src, dst, true);
                }
                Directory.Delete(PendingDir, true);
                DockWindow.Log("Yedek geri yüklendi; önceki dosyalar: " + keep);
            }
            catch (Exception ex) { DockWindow.Log("Yedek geri yüklenemedi: " + ex.Message); }
        }

        public static void Restart(DockWindow dock)
        {
            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                Process.Start(new ProcessStartInfo("cmd.exe", "/c timeout /t 2 /nobreak >nul & start \"\" \"" + exe + "\"") { CreateNoWindow = true, UseShellExecute = false });
            }
            catch (Exception ex) { DockWindow.Log("Yeniden başlatılamadı: " + ex.Message); return; }
            dock.Close();
        }
    }
}
