param([Parameter(Mandatory=$true)][string]$Build,[switch]$RequireSignature)
$ErrorActionPreference = 'Stop'
$Build = (Resolve-Path $Build).Path
$work = Join-Path $env:TEMP ("SecondLife-" + [guid]::NewGuid())
New-Item -ItemType Directory -Path $work | Out-Null
Write-Host "Test directory $work"
foreach ($name in 'SecondLife-Windows.zip','SecondLife-Setup-x64.exe') {
    $file = Join-Path $Build $name
    $hash = (Get-FileHash $file -Algorithm SHA256).Hash
    if ((Get-Content (Join-Path $Build 'SHA256SUMS.txt')) -notcontains "$hash  $name") {
        throw "Checksum mismatch $name"
    }
}
Expand-Archive (Join-Path $Build 'SecondLife-Windows.zip') $work
$exe = Join-Path $work 'windows\SecondLife.exe'
foreach ($path in $exe,(Join-Path $Build 'SecondLife-Setup-x64.exe')) {
    $status = (Get-AuthenticodeSignature $path).Status
    Write-Host "$path signature $status"
    if ($RequireSignature -and $status -ne 'Valid') { throw 'Signature required' }
}
$bytes = [IO.File]::ReadAllBytes($exe)
if ([BitConverter]::ToUInt16($bytes,([BitConverter]::ToInt32($bytes,60)+4)) -ne 0x8664) { throw 'Expected AMD64' }
$log = Join-Path $work 'smoke.log'
$p = Start-Process $exe -ArgumentList "--headless --log-file `"$log`" --quit-after 20 -- --smoke" -PassThru
if (!$p.WaitForExit(90000)) { $p.Kill(); throw 'Smoke timed out' }
$result = Get-Content $log -Raw
if ($p.ExitCode -ne 0 -or $result -match 'ERROR:') { throw "Runtime error $log" }
foreach ($marker in 'TOWN_READY residents=500','RIG_READY bones=15','AUDIO_READY clips=10 rate=22050') {
    if (!$result.Contains($marker)) { throw "Missing $marker" }
}
Write-Host 'PASS Windows portable smoke'
