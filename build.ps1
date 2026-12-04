# Frost: build
# EN: Compiles Frost with the C# compiler that ships with Windows (.NET Framework 4.x) into %LOCALAPPDATA%\Frost.
# TR: Frost'u Windows'la gelen C# derleyicisiyle (.NET Framework 4.x) derler ve %LOCALAPPDATA%\Frost içine koyar.
$ErrorActionPreference = 'Stop'
$fw  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319"
$wpf = "$fw\WPF"
$out = "$env:LOCALAPPDATA\Frost"
New-Item -ItemType Directory -Force $out | Out-Null

# Quit a running copy cleanly (it restores the taskbar), then wait for the exe lock. MacDock = the old name.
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

# The media widget reads Windows' media session through Windows.winmd from the Windows SDK; without the SDK it is left out.
$winmd = Get-ChildItem "${env:ProgramFiles(x86)}\Windows Kits\10\UnionMetadata\*\Windows.winmd" -ErrorAction SilentlyContinue |
    Where-Object { $_.Directory.Name -match '^\d' } | Sort-Object { [version]$_.Directory.Name } -Descending | Select-Object -First 1
$media = if ($winmd) { @("/r:$($winmd.FullName)", "/r:$fw\System.Runtime.WindowsRuntime.dll", "/r:$fw\System.Runtime.dll", "/r:$fw\System.Threading.Tasks.dll", "/r:$fw\System.IO.dll") } else { @("/define:NOMEDIA") }
if (-not $winmd) { Write-Host "Windows SDK not found: building without the media widget." }

& "$fw\csc.exe" /nologo /codepage:65001 /target:winexe /platform:x64 /optimize+ `
    /out:"$out\Frost.exe" @media `
    /r:"$wpf\PresentationFramework.dll" /r:"$wpf\PresentationCore.dll" /r:"$wpf\WindowsBase.dll" `
    /r:"$fw\System.Xaml.dll" /r:"$fw\System.Web.Extensions.dll" /r:"$fw\Microsoft.CSharp.dll" `
    /r:"$fw\Microsoft.VisualBasic.dll" /r:"$fw\System.Drawing.dll" /r:"$fw\System.Data.dll" /r:"$fw\System.Management.dll" /r:System.Core.dll `
    "$PSScriptRoot\src\*.cs"
if ($LASTEXITCODE -ne 0) { throw "Build failed." }

Copy-Item "$PSScriptRoot\install.ps1", "$PSScriptRoot\uninstall.ps1" $out -Force
Write-Host "Built: $out\Frost.exe"
