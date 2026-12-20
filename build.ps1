param([switch]$Test)
$ErrorActionPreference = 'Stop'
$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (!(Test-Path $csc)) { throw 'Install .NET Framework 4.8 on 64-bit Windows.' }
$out = Join-Path $PSScriptRoot 'build'
New-Item -ItemType Directory -Path $out -Force | Out-Null
$exe = Join-Path $out 'LamzuTray.exe'
& $csc /nologo /target:winexe /optimize+ "/win32icon:$PSScriptRoot\src\LamzuTray.ico" /codepage:65001 "/out:$exe" "$PSScriptRoot\src\LamzuTray.cs"
if ($LASTEXITCODE -ne 0) { throw 'Compilation failed' }
if ($Test) {
    $run = New-Item -ItemType Directory -Path (Join-Path $out ([guid]::NewGuid().ToString()))
    $p = Start-Process -FilePath $exe -ArgumentList '--test' -WorkingDirectory $run.FullName -WindowStyle Hidden -PassThru
    if (!$p.WaitForExit(60000)) { $p.Kill(); throw 'Tests timed out' }
    $report = Get-Content (Join-Path $run.FullName 'checks3.txt') -Raw
    if ($p.ExitCode -ne 0 -or $report -notmatch '^PASS:') { throw 'Tests failed' }
    Write-Output $report
}
Get-FileHash $exe -Algorithm SHA256
