<#
Extract the third-party driver packages used by VoGT+ Driver Installer
from a working Windows PC (DriverStore / Baiwang driver package).

Output layout (under src\driver_installer\drv by default):
  qcser\qcser.inf, qcser\qcser.cat, qcser\serial\amd64\qcusbser.sys
  android\android_winusb.inf, android\androidwinusba64.cat, android\amd64\*.dll
  baiwang\qcwwan.inf, baiwang\qcwwan.cat, baiwang\ndis\6.2\amd64\qcusbwwan.sys
  baiwang\qcfilter.inf, baiwang\qcfilter.cat, baiwang\filter\amd64\qcusbfilter.sys

The files are NOT part of this repository (see .gitignore). They remain the
property of their respective vendors (Qualcomm, BAIWANG/Fibocom, vivo/Google).
#>
param(
    [string]$OutDir = (Join-Path $PSScriptRoot '..\src\driver_installer\drv'),
    [string]$BaiwangPackageDir = ''
)

$ErrorActionPreference = 'Stop'
$base = Join-Path $env:WINDIR 'System32\DriverStore\FileRepository'
if (-not (Test-Path $base)) { throw "DriverStore not found: $base" }
New-Item -ItemType Directory -Force $OutDir | Out-Null

function Get-InfDriverVer([string]$inf) {
    try {
        $m = Select-String -LiteralPath $inf -Pattern 'DriverVer\s*=\s*([0-9/]+)\s*,\s*([0-9.]+)' -ErrorAction SilentlyContinue | Select-Object -First 1
        if ($m) { return [version]$m.Matches[0].Groups[2].Value }
    } catch { }
    return [version]'0.0'
}

function Pick-DriverStoreDir([string[]]$patterns, [string]$infName, [string]$mustContain, [string]$requiredFile) {
    $cands = @(Get-ChildItem $base -Directory -ErrorAction SilentlyContinue | Where-Object {
        $n = $_.Name
        $ok = $false
        foreach ($p in $patterns) { if ($n -like $p) { $ok = $true; break } }
        $ok
    })
    $cands = $cands | Where-Object {
        $inf = Join-Path $_.FullName $infName
        if (-not (Test-Path $inf)) { return $false }
        if ($requiredFile -and -not (Test-Path (Join-Path $_.FullName $requiredFile))) { return $false }
        if ($mustContain -and -not (Select-String -LiteralPath $inf -SimpleMatch -Pattern $mustContain -Quiet)) { return $false }
        return $true
    }
    $cands = @($cands)
    if ($cands.Count -eq 0) { return $null }
    return ($cands | Sort-Object { Get-InfDriverVer (Join-Path $_.FullName $infName) } -Descending | Select-Object -First 1)
}

$failed = @()

# ---------- 1. Qualcomm serial (AT port) ----------
$q = Pick-DriverStoreDir @('qcser.inf_*') 'qcser.inf' 'QportInstall00' 'serial\amd64\qcusbser.sys'
if ($q) {
    $dst = Join-Path $OutDir 'qcser'
    New-Item -ItemType Directory -Force (Join-Path $dst 'serial\amd64') | Out-Null
    Copy-Item (Join-Path $q.FullName 'qcser.inf') $dst -Force
    Copy-Item (Join-Path $q.FullName 'qcser.cat') $dst -Force
    Copy-Item (Join-Path $q.FullName 'serial\amd64\qcusbser.sys') (Join-Path $dst 'serial\amd64') -Force
    Write-Host ("qcser    <- " + $q.Name)
} else {
    $failed += 'qcser.inf (Qualcomm HS-USB AT Port driver)'
}

# ---------- 2. Android ADB (WinUSB, generic class ff/42/01) ----------
$a = Pick-DriverStoreDir @('android_winusb.inf_*','android_usb.inf_*') 'android_winusb.inf' 'USB\Class_FF&SubClass_42&Prot_01' ''
if ($a) {
    $dst = Join-Path $OutDir 'android'
    New-Item -ItemType Directory -Force (Join-Path $dst 'amd64') | Out-Null
    Copy-Item (Join-Path $a.FullName 'android_winusb.inf') $dst -Force
    $cat = Get-ChildItem $a.FullName -Filter 'androidwinusb*.cat' | Select-Object -First 1
    if ($cat) { Copy-Item $cat.FullName $dst -Force } else { $failed += 'androidwinusba64.cat' }
    $dir64 = Join-Path $a.FullName 'amd64'
    if (Test-Path $dir64) { Copy-Item (Join-Path $dir64 '*.dll') (Join-Path $dst 'amd64') -Force }
    Write-Host ("android  <- " + $a.Name)
} else {
    $failed += 'android_winusb.inf (Android ADB / WinUSB driver)'
}

# ---------- 3. Baiwang NDIS (QMI/RMNET network adapter) ----------
$bw = $null
if ($BaiwangPackageDir -and (Test-Path (Join-Path $BaiwangPackageDir 'qcwwan.inf'))) { $bw = $BaiwangPackageDir }
if (-not $bw) {
    foreach ($c in @('C:\Baiwang_Windows_USB_Driver(Q)_NDIS\DriverInstaller\windows10', 'C:\Baiwang_Windows_USB_Driver(Q)_NDIS\windows10')) {
        if (Test-Path (Join-Path $c 'qcwwan.inf')) { $bw = $c; break }
    }
}
$dstB = Join-Path $OutDir 'baiwang'
New-Item -ItemType Directory -Force (Join-Path $dstB 'ndis\6.2\amd64'), (Join-Path $dstB 'filter\amd64') | Out-Null
if ($bw) {
    Copy-Item (Join-Path $bw 'qcwwan.inf') $dstB -Force
    Copy-Item (Join-Path $bw 'qcwwan.cat') $dstB -Force
    Copy-Item (Join-Path $bw 'ndis\6.2\amd64\qcusbwwan.sys') (Join-Path $dstB 'ndis\6.2\amd64') -Force
    Copy-Item (Join-Path $bw 'qcfilter.inf') $dstB -Force
    Copy-Item (Join-Path $bw 'qcfilter.cat') $dstB -Force
    Copy-Item (Join-Path $bw 'filter\amd64\qcusbfilter.sys') (Join-Path $dstB 'filter\amd64') -Force
    Write-Host ("baiwang  <- " + $bw)
} else {
    $qw = Pick-DriverStoreDir @('qcwwan.inf_*') 'qcwwan.inf' 'VID_2CA3&PID_4006&MI_04' 'ndis\6.2\amd64\qcusbwwan.sys'
    $qf = Pick-DriverStoreDir @('qcfilter.inf_*') 'qcfilter.inf' 'VID_2CA3&PID_4006' 'filter\amd64\qcusbfilter.sys'
    if ($qw) {
        Copy-Item (Join-Path $qw.FullName 'qcwwan.inf') $dstB -Force
        Copy-Item (Join-Path $qw.FullName 'qcwwan.cat') $dstB -Force
        Copy-Item (Join-Path $qw.FullName 'ndis\6.2\amd64\qcusbwwan.sys') (Join-Path $dstB 'ndis\6.2\amd64') -Force
        Write-Host ("qcwwan   <- " + $qw.Name)
    } else { $failed += 'qcwwan.inf (Baiwang NDIS)' }
    if ($qf) {
        Copy-Item (Join-Path $qf.FullName 'qcfilter.inf') $dstB -Force
        Copy-Item (Join-Path $qf.FullName 'qcfilter.cat') $dstB -Force
        Copy-Item (Join-Path $qf.FullName 'filter\amd64\qcusbfilter.sys') (Join-Path $dstB 'filter\amd64') -Force
        Write-Host ("qcfilter <- " + $qf.Name)
    } else { $failed += 'qcfilter.inf (Baiwang USB filter)' }
}

if ($failed.Count -gt 0) {
    Write-Warning ("Missing driver sources: " + ($failed -join '; '))
    Write-Warning 'For the Baiwang NDIS package, pass -BaiwangPackageDir <path to Baiwang_Windows_USB_Driver(Q)_NDIS\DriverInstaller\windows10> if it is not at the default location.'
    exit 1
}
Write-Host ''
Write-Host "Done. Driver files extracted to: $OutDir"
