# Build VoGT+ Toolbox — Android modern UI (minSdk 21 / Android 5.0+)
# Requires: JDK 17 + Android SDK (platforms;android-34, build-tools;34.0.0)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path

foreach ($jdk in @($env:JAVA_HOME, 'C:\Android\jdk17')) {
    if ($jdk -and (Test-Path (Join-Path $jdk 'bin\javac.exe'))) {
        $env:JAVA_HOME = $jdk
        $env:Path = (Join-Path $jdk 'bin') + ';' + $env:Path
        break
    }
}
if (-not $env:JAVA_HOME) { throw 'JDK 17 not found. Install it or set JAVA_HOME.' }

if (-not $env:ANDROID_HOME) {
    foreach ($sdk in @('C:\Android\Sdk', (Join-Path $env:LOCALAPPDATA 'Android\Sdk'))) {
        if (Test-Path $sdk) {
            $env:ANDROID_HOME = $sdk
            $env:ANDROID_SDK_ROOT = $sdk
            break
        }
    }
}
if (-not $env:ANDROID_HOME) { throw 'Android SDK not found. Set ANDROID_HOME or create local.properties.' }

& (Join-Path $root 'gradlew.bat') --console=plain :app:assembleRelease
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }

$out = Join-Path $root 'dist'
New-Item -ItemType Directory -Force $out | Out-Null
$apk = Join-Path $root 'app\build\outputs\apk\release\app-release.apk'
$dest = Join-Path $out 'VoGTPlus-Android-v2.0.0.apk'
Copy-Item $apk $dest -Force
Write-Host "APK: $dest"
