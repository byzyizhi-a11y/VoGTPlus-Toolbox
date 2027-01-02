# Build VoGT+ Toolbox for Android (minSdk 14 / Android 4.0+)
# Needs: JDK 8+ (javac/keytool), Android SDK (platform + build-tools).
param(
    [switch]$Install,
    [string]$Adb = 'C:\Users\iC1aude\adb.exe',
    [string]$Device = ''
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

# Prefer a locally extracted JDK 17 (d8 in build-tools 34 does not like JDK 25 class files)
foreach ($jdk in @('C:\Android\jdk17', $env:JAVA_HOME)) {
    if ($jdk -and (Test-Path (Join-Path $jdk 'bin\javac.exe'))) {
        $env:JAVA_HOME = $jdk
        $env:Path = (Join-Path $jdk 'bin') + ';' + $env:Path
        break
    }
}
if (-not (Get-Command javac -ErrorAction SilentlyContinue)) { throw 'JDK (javac) not found. Install JDK 17 or set JAVA_HOME.' }

$sdk = $env:ANDROID_SDK_ROOT
if (-not $sdk -or -not (Test-Path $sdk)) {
    foreach ($c in @('C:\Android\Sdk', (Join-Path $env:LOCALAPPDATA 'Android\Sdk'))) {
        if (Test-Path $c) { $sdk = $c; break }
    }
}
if (-not $sdk -or -not (Test-Path $sdk)) { throw 'Android SDK not found. Set ANDROID_SDK_ROOT.' }

$btDir = Get-ChildItem (Join-Path $sdk 'build-tools') -Directory | Sort-Object Name -Descending | Select-Object -First 1
if (-not $btDir) { throw 'Android build-tools not installed (sdkmanager "build-tools;34.0.0")' }
$bt = $btDir.FullName
$platform = Join-Path $sdk 'platforms\android-34\android.jar'
if (-not (Test-Path $platform)) {
    $platform = Get-ChildItem (Join-Path $sdk 'platforms') -Directory | Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName 'android.jar' } | Where-Object { Test-Path $_ } | Select-Object -First 1
}
if (-not $platform) { throw 'Android platform (android.jar) not installed' }

$build = Join-Path $root 'build'
if (Test-Path $build) { Remove-Item $build -Recurse -Force }
New-Item -ItemType Directory -Force $build, (Join-Path $build 'gen'), (Join-Path $build 'classes'), (Join-Path $build 'dex') | Out-Null

Write-Host '--- aapt2 compile ---'
& "$bt\aapt2.exe" compile --dir (Join-Path $root 'res') -o (Join-Path $build 'res.zip')
if ($LASTEXITCODE -ne 0) { throw 'aapt2 compile failed' }

Write-Host '--- aapt2 link ---'
& "$bt\aapt2.exe" link -o (Join-Path $build 'base.apk') -I $platform --manifest (Join-Path $root 'AndroidManifest.xml') --java (Join-Path $build 'gen') --auto-add-overlay (Join-Path $build 'res.zip')
if ($LASTEXITCODE -ne 0) { throw 'aapt2 link failed' }

Write-Host '--- javac ---'
$javaFiles = @()
$javaFiles += Get-ChildItem (Join-Path $root 'src') -Recurse -Filter *.java | ForEach-Object { $_.FullName }
$javaFiles += Get-ChildItem (Join-Path $build 'gen') -Recurse -Filter *.java | ForEach-Object { $_.FullName }
$javacArgs = @('-encoding', 'UTF-8', '-source', '8', '-target', '8',
    '-bootclasspath', $platform, '-classpath', $platform,
    '-d', (Join-Path $build 'classes')) + $javaFiles
& javac @javacArgs
if ($LASTEXITCODE -ne 0) { throw 'javac failed' }

Write-Host '--- d8 ---'
# Passing every .class on the command line can exceed Windows' command-line
# limit after adding pages; package them into a jar and let d8 read that.
$classesJar = Join-Path $build 'classes.jar'
& jar cf $classesJar -C (Join-Path $build 'classes') .
if ($LASTEXITCODE -ne 0) { throw 'jar of classes failed' }
& "$bt\d8.bat" --min-api 14 --lib $platform --output (Join-Path $build 'dex') $classesJar
if ($LASTEXITCODE -ne 0) { throw 'd8 failed' }

Write-Host '--- add classes.dex ---'
Add-Type -AssemblyName System.IO.Compression.FileSystem
$apk = Join-Path $build 'base.apk'
$zip = [System.IO.Compression.ZipFile]::Open($apk, 'Update')
$dex = Join-Path $build 'dex\classes.dex'
$entry = $zip.GetEntry('classes.dex')
if ($entry -ne $null) { $entry.Delete() }
[System.IO.Compression.ZipFileExtensions]::CreateEntryFromFile($zip, $dex, 'classes.dex', [System.IO.Compression.CompressionLevel]::Optimal) | Out-Null
$zip.Dispose()

Write-Host '--- zipalign ---'
& "$bt\zipalign.exe" -f -p 4 $apk (Join-Path $build 'aligned.apk')
if ($LASTEXITCODE -ne 0) { throw 'zipalign failed' }

$ks = Join-Path $root 'vogtplus.keystore'
if (-not (Test-Path $ks)) {
    Write-Host '--- generating signing key ---'
    & keytool -genkeypair -keystore $ks -alias vogtplus -keyalg RSA -keysize 2048 -validity 10000 `
        -storepass vogtplus123 -keypass vogtplus123 `
        -dname 'CN=VoGTPlus Toolbox, O=VoGTPlus, C=CN' -noprompt
    if ($LASTEXITCODE -ne 0) { throw 'keytool failed' }
}

$dist = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $dist | Out-Null
$out = Join-Path $dist 'VoGTPlus-classic-v1.1.0.apk'

Write-Host '--- apksigner ---'
& "$bt\apksigner.bat" sign --ks $ks --ks-pass pass:vogtplus123 --key-pass pass:vogtplus123 `
    --v1-signing-enabled true --v2-signing-enabled true --min-sdk-version 14 `
    --out $out (Join-Path $build 'aligned.apk')
if ($LASTEXITCODE -ne 0) { throw 'apksigner failed' }

& "$bt\apksigner.bat" verify --verbose --min-sdk-version 14 $out
if ($LASTEXITCODE -ne 0) { throw 'apksigner verify failed' }

& "$bt\aapt2.exe" dump badging $out | Select-String -Pattern 'package:|sdkVersion|targetSdkVersion|application-label|launchable-activity' | ForEach-Object { $_.Line }

Write-Host ''
Write-Host "APK: $out"

if ($Install) {
    $adbArgs = @()
    if ($Device) { $adbArgs += @('-s', $Device) }
    & $Adb @adbArgs install -r $out
    if ($LASTEXITCODE -ne 0) { throw 'adb install failed' }
}
