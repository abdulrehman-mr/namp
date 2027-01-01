# Runs the end-to-end self-test against fresh copies of the staged stack,
# once per PHP version, side by side (each run has its own folder and ports).
#   -Php 8.5          test only these versions
param([string[]]$Php = @('8.5', '8.6', '8.3'))
$ErrorActionPreference = 'Stop'
$Build = $PSScriptRoot
$runs = @()
$offset = 0
foreach ($v in $Php) {
    $t = Join-Path $Build "testenv\$v"
    if (Test-Path $t) { cmd /c rd /s /q "\\?\$t" }
    robocopy (Join-Path $Build 'stage') $t /E /MT:8 /NFL /NDL /NJH /NJS /NP /XF vc_redist.x64.exe | Out-Null
    $log = Join-Path $Build "selftest-$v.log"
    $p = Start-Process (Join-Path $Build 'NAMP-SelfTest.exe') -ArgumentList '--selftest', "`"$t`"", $offset, $v -PassThru -WindowStyle Hidden -RedirectStandardOutput $log
    $null = $p.Handle # keeps ExitCode readable
    $runs += @{ Php = $v; Process = $p; Log = $log }
    $offset += 100
}
$failed = 0
foreach ($r in $runs) {
    $r.Process.WaitForExit()
    Write-Host "== PHP $($r.Php): exit $($r.Process.ExitCode)"
    Select-String -Path $r.Log -Pattern '^(PASS|FAIL)|^      |TESTS' | ForEach-Object { $_.Line }
    if ($r.Process.ExitCode -ne 0) { $failed++ }
}
exit $failed
