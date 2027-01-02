# Build VoGT+ Toolbox and VoGT+ Driver Installer into .\dist
# Requires: Windows + .NET Framework 4.x (csc.exe, ships with Windows)
param(
    [switch]$SkipDriverInstaller
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null

$csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework64\v4.0.30319\csc.exe'
if (-not (Test-Path $csc)) { $csc = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe' }
if (-not (Test-Path $csc)) { throw 'csc.exe (.NET Framework 4.x) not found' }
Write-Host "Using $csc"

# ---------- Toolbox ----------
$boxOut = Join-Path $dist 'VoGT+ Toolbox.exe'
$a = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/codepage:65001', '/optimize+',
    "/win32icon:$root\assets\icon.ico",
    "/resource:$root\assets\logo.png,VoGTPlus.logo.png",
    "/resource:$root\assets\about\avatar.jpg,VoGTPlus.avatar.jpg",
    "/out:$boxOut",
    '/r:System.dll', '/r:System.Core.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll',
    '/r:System.Management.dll', '/r:System.Web.Extensions.dll',
    "$root\src\VoGTPlusToolbox.cs"
)
& $csc @a
if ($LASTEXITCODE -ne 0) { throw 'VoGT+ Toolbox build failed' }
Write-Host "Built: $boxOut"

# ---------- voice bridge assets (stage next to the toolbox) ----------
$voiceSrc = Join-Path $root 'assets\voice'
if (Test-Path $voiceSrc) {
    $voiceDst = Join-Path $dist 'voice'
    New-Item -ItemType Directory -Force $voiceDst | Out-Null
    Copy-Item (Join-Path $voiceSrc '*') $voiceDst -Force
}
$ptSrc = Join-Path $root 'assets\platform-tools'
if (Test-Path $ptSrc) {
    $ptDst = Join-Path $dist 'platform-tools'
    New-Item -ItemType Directory -Force $ptDst | Out-Null
    Copy-Item (Join-Path $ptSrc '*') $ptDst -Force
}

if ($SkipDriverInstaller) { return }

# ---------- Driver installer ----------
$drv = Join-Path $root 'src\driver_installer\drv'
$map = @(
    @('qcser\qcser.inf', 'VoGTDriver.qcser.inf'),
    @('qcser\qcser.cat', 'VoGTDriver.qcser.cat'),
    @('qcser\serial\amd64\qcusbser.sys', 'VoGTDriver.qcusbser.sys'),
    @('baiwang\qcwwan.inf', 'VoGTDriver.qcwwan.inf'),
    @('baiwang\qcwwan.cat', 'VoGTDriver.qcwwan.cat'),
    @('baiwang\ndis\6.2\amd64\qcusbwwan.sys', 'VoGTDriver.qcusbwwan.sys'),
    @('baiwang\qcfilter.inf', 'VoGTDriver.qcfilter.inf'),
    @('baiwang\qcfilter.cat', 'VoGTDriver.qcfilter.cat'),
    @('baiwang\filter\amd64\qcusbfilter.sys', 'VoGTDriver.qcusbfilter.sys'),
    @('android\android_winusb.inf', 'VoGTDriver.android_winusb.inf'),
    @('android\androidwinusba64.cat', 'VoGTDriver.androidwinusba64.cat'),
    @('android\amd64\WdfCoInstaller01009.dll', 'VoGTDriver.WdfCoInstaller01009.dll'),
    @('android\amd64\WinUSBCoInstaller2.dll', 'VoGTDriver.WinUSBCoInstaller2.dll')
)
$missing = @()
foreach ($m in $map) { if (-not (Test-Path (Join-Path $drv $m[0]))) { $missing += $m[0] } }
if ($missing.Count -gt 0) {
    Write-Warning ("Driver files missing under src\driver_installer\drv: " + ($missing -join ', '))
    Write-Warning 'Run scripts\extract-drivers.ps1 on a PC where the module drivers are installed, then re-run this script. Skipping driver installer.'
    return
}
$drvOut = Join-Path $dist 'VoGT+ Driver Installer.exe'
$b = @(
    '/nologo', '/target:winexe', '/platform:anycpu', '/codepage:65001', '/optimize+',
    "/win32icon:$root\assets\icon.ico",
    "/win32manifest:$root\src\driver_installer\app.manifest",
    "/out:$drvOut",
    '/r:System.dll', '/r:System.Drawing.dll', '/r:System.Windows.Forms.dll'
)
foreach ($m in $map) { $b += "/resource:$(Join-Path $drv $m[0]),$($m[1])" }
$b += "$root\src\driver_installer\VoGTDriverInstaller.cs"
& $csc @b
if ($LASTEXITCODE -ne 0) { throw 'VoGT+ Driver Installer build failed' }
Write-Host "Built: $drvOut"
Write-Host ''
Write-Host 'Done. Output in .\dist'
