# Third-party notice

This repository contains only our own source code, documentation, icons and screenshots.
The following third-party components are **not included** in the source tree:

| Component | Used for | Owner |
|---|---|---|
| Qualcomm USB serial driver (`qcser.inf`, `qcusbser.sys`) | AT serial ports (MI_02 / MI_03) | Qualcomm Incorporated |
| Android WinUSB driver (`android_winusb.inf`, `WdfCoInstaller01009.dll`, `WinUSBCoInstaller2.dll`) | ADB interface (MI_05) | Google / vivo, Inc. (as signed) |
| BAIWANG NDIS + filter driver (`qcwwan.inf`, `qcfilter.inf`, `qcusbwwan.sys`, `qcusbfilter.sys`) | Ethernet adapter (MI_04, QMI/RNDIS) | BAIWANG / Fibocom |

`scripts/extract-drivers.ps1` copies these files from the local Windows DriverStore
(or a local Baiwang driver package) into `src/driver_installer/drv/` for building the
driver installer on your own machine. They stay on your machine and are ignored by git.

Pre-built `VoGT+ Driver Installer.exe` release assets embed these driver packages for
the convenience of users with the matching hardware. They remain subject to the
respective vendors' license terms; do not redistribute them commercially without
permission. `VoGT+ Toolbox` is an independent project and is not affiliated with,
endorsed by, or sponsored by DJI, Fibocom, Qualcomm, BAIWANG, Google or vivo.

The Android v2 app uses open-source libraries: Kotlin (Apache-2.0), AndroidX /
Jetpack Compose / Material Components (Apache-2.0), Gradle (Apache-2.0) and the
Android Gradle Plugin (Apache-2.0). The self-signed Android signing key
(`android/vogtplus.keystore`, password documented in the build scripts) is provided
only so that v1/v2 APKs can be updated in place; only install releases from this
repository.

Device names and trademarks mentioned in this project belong to their respective owners.
