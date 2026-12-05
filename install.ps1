# Frost: install / start
# EN: Builds Frost if needed, backs up your current taskbar and theme settings once, adds Frost to startup, the Start menu and the desktop, and starts it.
# TR: Gerekirse Frost'u derler, mevcut görev çubuğu ve tema ayarlarını bir kez yedekler, başlangıca, Başlat menüsüne ve masaüstüne ekler ve başlatır.
$ErrorActionPreference = 'Stop'
$dir = "$env:LOCALAPPDATA\Frost"
$exe = "$dir\Frost.exe"

if (-not (Test-Path $exe)) {
    if (Test-Path "$PSScriptRoot\build.ps1") { & "$PSScriptRoot\build.ps1" }
    else { throw "Frost.exe not found. Run build.ps1 from the source folder first." }
}

$backup = "$dir\backup"
if (-not (Test-Path "$backup\taskbar.reg")) {
    New-Item -ItemType Directory -Force $backup | Out-Null
    reg export "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\StuckRects3" "$backup\taskbar.reg" /y | Out-Null
    reg export "HKCU\Software\Microsoft\Windows\CurrentVersion\Themes\Personalize" "$backup\theme.reg" /y | Out-Null
    reg export "HKCU\Software\Microsoft\Windows\CurrentVersion\Explorer\Advanced" "$backup\explorer.reg" /y | Out-Null
    Write-Host "Settings backed up / Ayarlar yedeklendi: $backup"
}

$run = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
Remove-ItemProperty $run -Name MacTemaDock -ErrorAction SilentlyContinue   # older name
Set-ItemProperty $run -Name FrostDock -Value "`"$exe`""

# Start menu and desktop shortcuts: start Frost by hand without PowerShell / Başlat menüsü ve masaüstü kısayolları
$shell = New-Object -ComObject WScript.Shell
foreach ($lnk in "$env:APPDATA\Microsoft\Windows\Start Menu\Programs\Frost.lnk", (Join-Path ([Environment]::GetFolderPath('Desktop')) 'Frost.lnk')) {
    $sc = $shell.CreateShortcut($lnk)
    $sc.TargetPath = $exe; $sc.WorkingDirectory = $dir; $sc.Description = "Frost"; $sc.Save()
}
if (-not (Get-Process Frost -ErrorAction SilentlyContinue)) { Start-Process $exe }
Write-Host "Frost is on. / Frost açık."
