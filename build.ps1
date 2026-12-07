# Build AutoShutdown.exe bằng trình biên dịch C# có sẵn trong Windows (.NET Framework 4.x) – không cần cài SDK.
$ErrorActionPreference = 'Stop'
$root = $PSScriptRoot
$csc  = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { throw "Không tìm thấy csc.exe: $csc" }

$out = Join-Path $root 'bin'
New-Item -ItemType Directory -Force $out | Out-Null

& $csc /nologo /target:winexe /optimize+ /codepage:65001 `
    "/out:$out\AutoShutdown.exe" `
    /r:System.dll /r:System.Drawing.dll /r:System.Windows.Forms.dll `
    (Get-ChildItem (Join-Path $root 'src') -Filter *.cs | ForEach-Object FullName)

if ($LASTEXITCODE -ne 0) { throw "Build lỗi (exit $LASTEXITCODE)" }
Write-Host "OK -> $out\AutoShutdown.exe"
