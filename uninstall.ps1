# Frost: back to plain Windows
# EN: Quits Frost, removes it from startup and restores the Windows taskbar. Your settings and notes stay in %LOCALAPPDATA%\Frost.
# TR: Frost'u kapatır, başlangıçtan çıkarır ve Windows görev çubuğunu geri getirir. Ayarların ve notların %LOCALAPPDATA%\Frost içinde kalır.
$dir = "$env:LOCALAPPDATA\Frost"
foreach ($name in 'Frost', 'MacDock') {
    $p = Get-Process $name -ErrorAction SilentlyContinue
    if ($p) {
        # bekçi Frost'u yeniden başlatmasın
        Set-Content -Path "$env:LOCALAPPDATA\Frost\clean-exit.txt" -Value '*' -ErrorAction SilentlyContinue
        & $p[0].Path --quit
        for ($i = 0; $i -lt 20 -and (Get-Process $name -ErrorAction SilentlyContinue); $i++) { Start-Sleep -Milliseconds 250 }
        Get-Process $name -ErrorAction SilentlyContinue | Stop-Process -Force
    }
}
$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Remove-ItemProperty $run -Name FrostDock -ErrorAction SilentlyContinue
Remove-ItemProperty $run -Name MacTemaDock -ErrorAction SilentlyContinue
Remove-Item "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Frost.lnk" -ErrorAction SilentlyContinue
Remove-Item (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Frost.lnk') -ErrorAction SilentlyContinue

# Safety net: if Frost was killed, still show the taskbar and restore its auto-hide setting
Add-Type -Namespace FrostUninstall -Name Tb -MemberDefinition @'
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindow(string c, string t);
[DllImport("user32.dll")] public static extern bool ShowWindow(IntPtr h, int c);
[DllImport("user32.dll", CharSet=CharSet.Unicode)] public static extern IntPtr FindWindowEx(IntPtr p, IntPtr a, string c, string t);
[StructLayout(LayoutKind.Sequential)] public struct RECT { public int L, T, R, B; }
[StructLayout(LayoutKind.Sequential)] public struct ABD { public int cb; public IntPtr h; public uint msg; public uint edge; public RECT rc; public IntPtr lp; }
[DllImport("shell32.dll")] public static extern uint SHAppBarMessage(uint m, ref ABD d);
public static void Restore(int state) {
    IntPtr t = FindWindow("Shell_TrayWnd", null); if (t == IntPtr.Zero) return;
    if (state >= 0) { var d = new ABD(); d.cb = Marshal.SizeOf(typeof(ABD)); d.h = t; d.lp = (IntPtr)state; SHAppBarMessage(10, ref d); }
    ShowWindow(t, 5);
    IntPtr s = IntPtr.Zero; while ((s = FindWindowEx(IntPtr.Zero, s, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero) ShowWindow(s, 5);   // other screens
}
'@
$state = -1
try { $state = [int](Get-Content "$dir\dock.json" -Raw | ConvertFrom-Json).savedTaskbarState } catch { }
$reg = @("$dir\backup\original\taskbar.reg", "$dir\backup\taskbar.reg") | Where-Object { Test-Path $_ } | Select-Object -First 1
if ($state -lt 0 -and $reg) {
    $line = Select-String -Path $reg -Pattern '"Settings"=hex:(.*)' -Encoding Unicode
    if ($line) {
        $orig = ($line.Matches[0].Groups[1].Value -split ',')[8]
        if ($orig) { $state = if (([Convert]::ToInt32($orig, 16) -band 1) -eq 1) { 1 } else { 0 } }
    }
}
[FrostUninstall.Tb]::Restore($state)
Write-Host "Back to Windows. Run install.ps1 to turn Frost on again. / Windows görünümüne dönüldü. Tekrar açmak için install.ps1"
