$ErrorActionPreference = "Stop"

$csc = "C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
if (-not (Test-Path $csc)) {
    throw "Nenalezen kompilátor $csc"
}

$dir = Split-Path -Parent $MyInvocation.MyCommand.Path
$out = Join-Path $dir "AppTrigger.exe"

$sources = @(
    (Join-Path $dir "Program.cs"),
    (Join-Path $dir "Models.cs"),
    (Join-Path $dir "ProcessWatcher.cs"),
    (Join-Path $dir "Dialogs.cs"),
    (Join-Path $dir "MainForm.cs")
)

& $csc /nologo /target:winexe /optimize+ /platform:anycpu /utf8output `
    /out:$out `
    /r:System.dll `
    /r:System.Core.dll `
    /r:System.Drawing.dll `
    /r:System.Windows.Forms.dll `
    /r:System.Web.Extensions.dll `
    $sources

if ($LASTEXITCODE -ne 0) {
    throw "Kompilace selhala s kódem $LASTEXITCODE"
}

Write-Host "Hotovo: $out"
Get-Item $out | Select-Object Name, Length, LastWriteTime
