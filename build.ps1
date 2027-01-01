# Full rebuild: download components (cached) -> compile NAMP.exe -> run self-test -> build installer
#   powershell -ExecutionPolicy Bypass -File build.ps1 [-SkipTests]
param([switch]$SkipTests)
$ErrorActionPreference = 'Stop'
Set-Location $PSScriptRoot
& .\build\fetch.ps1
& .\build\make-icon.ps1
& .\build\compile.ps1
if (-not $SkipTests) {
    & .\build\run-selftest.ps1
    if ($LASTEXITCODE -ne 0) { throw 'Self-test failed - see build\selftest-*.log' }
    cmd /c rd /s /q "\\?\$PSScriptRoot\build\testenv"
}
$iscc = foreach ($v in 7, 6) { foreach ($d in "$env:LOCALAPPDATA\Programs", $env:ProgramFiles, ${env:ProgramFiles(x86)}) { "$d\Inno Setup $v\ISCC.exe" } }
$iscc = $iscc | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 or 7 is not installed' }
& $iscc /Q installer\NAMP.iss
if ($LASTEXITCODE -ne 0) { throw 'Installer build failed' }
Get-ChildItem .\dist
