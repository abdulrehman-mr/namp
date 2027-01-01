# Compiles NAMP.exe (the window, runs as a normal user) and NAMP-SelfTest.exe (console, for automated tests)
# using the C# compiler that ships with Windows (.NET Framework 4.x) - no SDK needed.
$ErrorActionPreference = 'Stop'
$Root = Split-Path -Parent $PSScriptRoot
$Csc  = "$env:WINDIR\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
$Src  = Join-Path $Root 'src'
$Out  = Join-Path $Root 'build'

$refs = @('System.dll','System.Core.dll','System.Windows.Forms.dll','System.Drawing.dll',
          'System.ServiceProcess.dll','System.Web.Extensions.dll') | ForEach-Object { "/r:$_" }
$refs += "/resource:$Root\assets\namp-logo.png,Namp.logo.png"
$refs += "/resource:$Src\welcome.php,Namp.welcome.php"
$refs += "/win32icon:$Root\assets\namp.ico"
$core = @('Native.cs','Core.cs','Configs.cs','MariaDb.cs','Stack.cs','Program.cs','SelfTest.cs','Ssl.cs','Helper.cs') | ForEach-Object { Join-Path $Src $_ }
$ui   = @('Ui.cs','Layer.cs','Fields.cs','Table.cs','LogView.cs','MainForm.cs') | ForEach-Object { Join-Path $Src $_ }

function Invoke-Csc($argsList) {
    $output = & $Csc @argsList 2>&1 | Where-Object { $_ -match 'error|warning CS' }
    if ($LASTEXITCODE -ne 0) { $output; throw 'Compilation failed' }
    $output | Where-Object { $_ -match 'error' }
}

Invoke-Csc (@('/nologo','/target:exe','/platform:x64','/optimize+',"/out:$Out\NAMP-SelfTest.exe",
    "/win32manifest:$Out\selftest.manifest") + $refs + $core + $ui)
Invoke-Csc (@('/nologo','/target:winexe','/platform:x64','/optimize+',"/out:$Out\NAMP.exe",
    "/win32manifest:$Src\app.manifest") + $refs + $core + $ui)
Write-Host 'Built NAMP.exe and NAMP-SelfTest.exe'

