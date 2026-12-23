# Build script for NIN9

[CmdletBinding()]
param(
    [string]$Configuration = 'Release',
    # display/build stamp, defaults to now e.g. 20261105-141530
    [string]$Stamp = (Get-Date -Format 'yyyyMMdd-HHmmss')
)

$ErrorActionPreference = 'Stop'

Write-Host "Building NIN9..." -ForegroundColor Cyan

$appPath    = Split-Path -Parent $PSCommandPath
$proj       = Join-Path $appPath 'NIN9.csproj'
$manifest   = Join-Path $appPath 'app.manifest'
$publishDir = Join-Path $appPath 'publish'

# assembly Version is a numeric quad, every part <= 65535
$d = [datetime]::ParseExact($Stamp, 'yyyyMMdd-HHmmss', $null)
$asmVersion = '{0}.{1}{2:D2}.{3:D2}{4:D2}.{5:D2}' -f $d.Year, $d.Month, $d.Day, $d.Hour, $d.Minute, $d.Second

Write-Host "`nVersion: $Stamp  (assembly $asmVersion)" -ForegroundColor Yellow

# keep the manifest identity in step
$manifestXml = Get-Content $manifest -Raw
$patched     = [regex]::Replace($manifestXml, '(<assemblyIdentity\s+version=")[^"]+(")', "`${1}$asmVersion`${2}")
if ($patched -ne $manifestXml) {
    Set-Content -Path $manifest -Value $patched -Encoding UTF8 -NoNewline
    Write-Host "  Patched app.manifest" -ForegroundColor Gray
}

# exe icon, only rebuilt when its missing
$icoPath = Join-Path $appPath 'nin9.ico'
if (-not (Test-Path $icoPath)) {
    Write-Host "`nBuilding the app icon..." -ForegroundColor Yellow
    & (Join-Path $appPath 'New-Icon.ps1')
}

# msvc + windows sdk for the AOT linker. .net 9's own probe doesnt know about VS 18
Write-Host "`nLocating native toolchain..." -ForegroundColor Yellow
$vcRoot  = 'C:\Program Files (x86)\Microsoft Visual Studio\18\BuildTools\VC\Tools\MSVC'
$sdkRoot = 'C:\Program Files (x86)\Windows Kits\10'

if (-not (Test-Path $vcRoot)) {
    Write-Host "MSVC build tools not found under $vcRoot" -ForegroundColor Red
    Write-Host "Install the VS Build Tools 'Desktop development with C++' workload." -ForegroundColor Yellow
    exit 1
}

$vc     = Get-ChildItem $vcRoot -Directory | Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty FullName
$sdkVer = Get-ChildItem (Join-Path $sdkRoot 'Include') -Directory | Sort-Object Name -Descending | Select-Object -First 1 -ExpandProperty Name
$sdkInc = Join-Path $sdkRoot "Include\$sdkVer"
$sdkLib = Join-Path $sdkRoot "Lib\$sdkVer"

if (-not (Test-Path $sdkInc)) {
    Write-Host "Windows SDK not found at $sdkInc" -ForegroundColor Red
    exit 1
}

$env:INCLUDE = "$vc\include;$sdkInc\ucrt;$sdkInc\um;$sdkInc\shared;$sdkInc\winrt"
$env:LIB     = "$vc\lib\x64;$sdkLib\ucrt\x64;$sdkLib\um\x64"
$env:PATH    = "$vc\bin\Hostx64\x64;$env:PATH"

Write-Host "  MSVC $(Split-Path $vc -Leaf), SDK $sdkVer" -ForegroundColor Gray
Write-Host "OK - toolchain ready" -ForegroundColor Green

# a running tray holds the exe in publish. leave an installed one alone
$running = Get-Process -Name 'NIN9' -ErrorAction SilentlyContinue | Where-Object Path -like "$publishDir\*"
if ($running) {
    Write-Host "`nStopping running NIN9..." -ForegroundColor Yellow
    $running | ForEach-Object {
        Write-Host "  PID $($_.Id)" -ForegroundColor Gray
        try { $_ | Stop-Process -Force -ErrorAction Stop }
        catch { Write-Host "    couldn't stop it - carrying on" -ForegroundColor Yellow }
    }
    Start-Sleep -Milliseconds 500
}

Write-Host "`nRestoring dependencies..." -ForegroundColor Yellow
dotnet restore $proj

if ($LASTEXITCODE -ne 0) {
    Write-Host "Failed to restore dependencies" -ForegroundColor Red
    exit 1
}

# native aot, one exe, no runtime needed on the box
Write-Host "`nPublishing NIN9 (Native AOT)..." -ForegroundColor Yellow
$pubArgs = @(
    'publish', $proj,
    '--configuration', $Configuration,
    '-p:IlcUseEnvironmentalTools=true',
    "-p:Version=$asmVersion",
    "-p:FileVersion=$asmVersion",
    "-p:AssemblyVersion=$asmVersion",
    "-p:InformationalVersion=$Stamp"
)
dotnet @pubArgs

if ($LASTEXITCODE -ne 0) {
    Write-Host "Publish failed" -ForegroundColor Red
    exit 1
}

$builtExe = Join-Path $appPath "bin\$Configuration\net9.0-windows\win-x64\publish\NIN9.exe"
if (-not (Test-Path $builtExe)) {
    Write-Host "NIN9.exe not found at $builtExe" -ForegroundColor Red
    exit 1
}

if (Test-Path $publishDir) { Remove-Item $publishDir -Recurse -Force }
New-Item -ItemType Directory -Path $publishDir | Out-Null
Copy-Item $builtExe $publishDir
Copy-Item (Join-Path $appPath 'RawAccel') $publishDir -Recurse

$out = Get-Item (Join-Path $publishDir 'NIN9.exe')
Write-Host "OK - published $([math]::Round($out.Length / 1MB, 1)) MB" -ForegroundColor Green

Write-Host "`nBuild completed successfully!" -ForegroundColor Green
Write-Host "  Tray app: $($out.FullName)" -ForegroundColor White
Write-Host "  Version:  $($out.VersionInfo.ProductVersion)" -ForegroundColor White
Write-Host "`nNext steps:" -ForegroundColor Cyan
Write-Host "  .\Create-Installer.ps1 to build the installer, or just launch publish\NIN9.exe" -ForegroundColor White
