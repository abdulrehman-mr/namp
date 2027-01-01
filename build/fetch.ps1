# Downloads and stages Apache, PHP, MariaDB, phpMyAdmin and the VC++ runtime
# into build\stage\ so the installer can bundle them.
$ErrorActionPreference = 'Stop'
$ProgressPreference = 'SilentlyContinue'
[Net.ServicePointManager]::SecurityProtocol = [Net.SecurityProtocolType]::Tls12

$Root  = Split-Path -Parent $PSScriptRoot
$Dl    = Join-Path $PSScriptRoot 'downloads'
$Stage = Join-Path $PSScriptRoot 'stage'
$Tmp   = Join-Path $PSScriptRoot 'extract'
New-Item -ItemType Directory -Force $Dl, $Stage | Out-Null
$UA = 'Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0 Safari/537.36'

$Versions = @{
    Apache     = '2.4.71-261112'
    Php83      = '8.3.38'
    Php85      = '8.5.14'
    Php86      = '8.6.1'
    MariaDB    = '11.8.10'
    PhpMyAdmin = '5.2.3'
}

$Items = @(
    @{ Name='apache.zip';     Url="https://www.apachelounge.com/download/VS18/binaries/httpd-$($Versions.Apache)-Win64-VS18.zip"; Sha=$null },
    @{ Name="php-$($Versions.Php83).zip"; Url="https://downloads.php.net/~windows/releases/php-$($Versions.Php83)-Win32-vs16-x64.zip"; Sha='302f54e27d56df546f88ed684263d0197a5c2aa091fa09499125058a06d047a7' },
    @{ Name="php-$($Versions.Php85).zip"; Url="https://downloads.php.net/~windows/releases/php-$($Versions.Php85)-Win32-vs17-x64.zip"; Sha='4240f63b893efe5c1096a943ad15f2086423e6a72337d8087d33255b8fcc00c3' },
    @{ Name="php-$($Versions.Php86).zip"; Url="https://downloads.php.net/~windows/releases/php-$($Versions.Php86)-Win32-vs18-x64.zip"; Sha='b58fccc4c81ef0e147a8e25f737a37911febdb8ace76408d3f0c867d849256a6' },
    @{ Name='mariadb.zip';    Url="https://archive.mariadb.org/mariadb-$($Versions.MariaDB)/winx64-packages/mariadb-$($Versions.MariaDB)-winx64.zip"; Sha='05d04b46763ea3dc9111bfc82dc061e0a158c682a73d31ba34b13f2653c88d17' },
    @{ Name='phpmyadmin.zip'; Url="https://files.phpmyadmin.net/phpMyAdmin/$($Versions.PhpMyAdmin)/phpMyAdmin-$($Versions.PhpMyAdmin)-all-languages.zip"; Sha='pma' },
    @{ Name='vc_redist.x64.exe'; Url='https://aka.ms/vc14/vc_redist.x64.exe'; Sha=$null },
    @{ Name='cacert.pem'; Url='https://curl.se/ca/cacert.pem'; Sha=$null }
)

foreach ($it in $Items) {
    $dest = Join-Path $Dl $it.Name
    if (-not (Test-Path $dest)) {
        Write-Host "Downloading $($it.Url)"
        Invoke-WebRequest -Uri $it.Url -OutFile "$dest.part" -UserAgent $UA -UseBasicParsing
        Move-Item "$dest.part" $dest -Force
    }
    $expected = $it.Sha
    if ($expected -eq 'pma') {
        $c = (Invoke-WebRequest -Uri ($it.Url + '.sha256') -UseBasicParsing -UserAgent $UA).Content
        if ($c -is [byte[]]) { $c = [Text.Encoding]::ASCII.GetString($c) }
        $expected = ($c.Trim() -split '\s+')[0]
    }
    if ($expected) {
        $actual = (Get-FileHash $dest -Algorithm SHA256).Hash.ToLower()
        if ($actual -ne $expected.ToLower()) { Remove-Item $dest; throw "Checksum mismatch for $($it.Name)" }
        Write-Host "  sha256 OK  $($it.Name)"
    }
}

function Expand-Fresh($zip, $name) {
    $out = Join-Path $Tmp $name
    if (Test-Path $out) { Remove-Item $out -Recurse -Force }
    New-Item -ItemType Directory -Force $out | Out-Null
    & 'C:\Program Files\7-Zip\7z.exe' x -y -bso0 -bsp0 "-o$out" (Join-Path $Dl $zip)
    if ($LASTEXITCODE -ne 0) { throw "extract failed: $zip" }
    return $out
}

if (Test-Path $Stage) { Remove-Item $Stage -Recurse -Force }
New-Item -ItemType Directory -Force $Stage | Out-Null

# Apache: zip contains Apache24\
$a = Expand-Fresh 'apache.zip' 'apache'
Move-Item (Join-Path $a 'Apache24') (Join-Path $Stage 'apache')
Remove-Item (Join-Path $Stage 'apache\htdocs\*') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $Stage 'apache\manual') -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item (Join-Path $Stage 'apache\logs\*') -Recurse -Force -ErrorAction SilentlyContinue

# PHP: zip contents are flat. All versions ship; the user picks one in Settings.
New-Item -ItemType Directory -Force (Join-Path $Stage 'php') | Out-Null
foreach ($b in '8.3','8.5','8.6') {
    $p = Expand-Fresh "php-$($Versions["Php$($b.Replace('.',''))"]).zip" "php$b"
    Move-Item $p (Join-Path $Stage "php\$b")
}

# MariaDB: zip contains mariadb-x.y.z-winx64\
$m = Expand-Fresh 'mariadb.zip' 'mariadb'
$mdir = Get-ChildItem $m -Directory | Select-Object -First 1
Move-Item $mdir.FullName (Join-Path $Stage 'mariadb')
# Trim things a local dev server never needs (tests, debug symbols, headers, static libs)
foreach ($junk in 'mysql-test','sql-bench','include','lib\*.lib','data') {
    Remove-Item (Join-Path $Stage "mariadb\$junk") -Recurse -Force -ErrorAction SilentlyContinue
}
Get-ChildItem (Join-Path $Stage 'mariadb') -Recurse -Include *.pdb | Remove-Item -Force

# phpMyAdmin: zip contains phpMyAdmin-x-all-languages\
$q = Expand-Fresh 'phpmyadmin.zip' 'phpmyadmin'
$qdir = Get-ChildItem $q -Directory | Select-Object -First 1
Move-Item $qdir.FullName (Join-Path $Stage 'phpmyadmin')

Copy-Item (Join-Path $Dl 'vc_redist.x64.exe') (Join-Path $Stage 'vc_redist.x64.exe')

# CA bundle so PHP (curl/openssl/composer) can make HTTPS requests out of the box
foreach ($pv in '8.3','8.5','8.6') {
    New-Item -ItemType Directory -Force (Join-Path $Stage "php\$pv\extras\ssl") | Out-Null
    Copy-Item (Join-Path $Dl 'cacert.pem') (Join-Path $Stage "php\$pv\extras\ssl\cacert.pem")
}

# Never ship a stock httpd.conf: NAMP generates its own on first start and an
# upgrade must not overwrite the user's edited copy.
Remove-Item (Join-Path $Stage 'apache\conf\httpd.conf') -Force -ErrorAction SilentlyContinue
Remove-Item $Tmp -Recurse -Force

$Versions | ConvertTo-Json | Set-Content (Join-Path $Stage 'versions.json') -Encoding ASCII
$size = (Get-ChildItem $Stage -Recurse -File | Measure-Object Length -Sum).Sum / 1MB
Write-Host ("Stage ready: {0:N0} MB" -f $size)
