# Changelog

## Windows v1.1.0 - 2027-01-01

- New **短信** page in VoGT+ Toolbox: inbox list (index / status / sender / date / preview, newest first), full message view, refresh (manual + optional 10s auto), delete selected, send (PDU / UCS2, 70-char single segment), own number + storage/read counters.
- Reading uses `AT+CMGF=1` + `AT+CMGL="ALL"` (UCS2 hex auto-decode), sending uses `AT+CMGF=0` + `AT+CMGS` with `>` prompt + Ctrl-Z.
- Verified on a CMCC physical SIM: read 30 stored messages, send + receive to the SIM's own number.
- New `AtLink.SendPrompt` helper for commands that wait for the `>` prompt.
- `_chkSmsAuto` is off by default; reading marks messages as read (module behavior).

## VoGT+ CE v2.1.0 / VoGT+ classic v1.1.0 - 2027-01-01

- Renamed Android editions: **VoGT+ CE** (modern Compose UI, Android 5.0+) and **VoGT+ classic** (legacy UI, Android 4.0+). Same package (`com.vogtplus.toolbox`) and signing key, so they replace each other and cannot be installed side by side.
- SMS on both Android editions:
  - CE: new **短信** bottom tab (now 6 tabs: 设备/上网/短信/诊断/AT/日志); message cards, refresh/auto-refresh, reply, delete, send.
  - classic: new SMS section (inbox list, refresh, delete by index, send).
  - Shared Java `SmsUtil` / `SmsMsg` (PDU encoding, CMGL parsing, UCS2 decoding, CNUM/CPMS parsing) and desktop JVM unit test `SmsUtilTest`.
  - Notes: reading marks messages read; single-segment ≤70 chars; no background new-SMS notification yet; sending depends on SIM SMSC (CMCC verified; built-in eSIM SMSC is foreign).
- Versions / APKs: CE 2.1.0 (versionCode 3) → `VoGTPlus-CE-v2.1.0.apk`; classic 1.1.0 (versionCode 2) → `VoGTPlus-classic-v1.1.0.apk`.

## Android v2.0.0 (modern UI) - 2027-01-01

- New Android 5.0+ (minSdk 21) app with **Kotlin + Jetpack Compose + Material 3** (`android-modern/`):
  - Bottom navigation (设备 / 上网 / 诊断 / AT / 日志), card layout, status pills, dark/light theme, dynamic color on Android 12+.
  - Reuses AT/USB, FrameUtil, EcmVpnService, HotspotHelper from v1; ECM now uses `UsbDeviceConnection.setInterface()` on API 21+ with raw SET_INTERFACE fallback.
  - Same applicationId + signing key as v1; versionCode 2 so it upgrades the legacy app on Android 5.0+.
  - Gradle 8.7 wrapper (Tencent mirror + SHA-256), AGP 8.5.2, Kotlin 2.0.21, Compose BOM 2024.09.03.
  - Signing keystore (`android/vogtplus.keystore`) is now included in the repository so both APKs can be updated in place.
- Legacy Android 4.0+ app (`android/`) remains available as v1.0.0 for Android 4.x devices.
- APK release asset: `VoGTPlus-Android-v2.0.0.apk` (tag `android-v2.0.0`).

## Android v1.0.0 - 2027-01-01

- New **Android 4.0+ (minSdk 14)** app (`android/`), Java + raw USB Host API, no root and no kernel `cdc_ether` required:
  - AT control over the module's vendor serial interfaces (MI_02 / MI_03): wake sequence, device info, AT terminal.
  - USB mode 30/31 switch with reconnect, SIM slot switch (0 physical / 1 built-in), `AT+GTCCINFO?` diagnostics, APN / `GTRNDIS` dial.
  - **User-space CDC-ECM bridge**: claims the ECM comm/data interfaces, selects the data alt setting with a raw `SET_INTERFACE` control transfer (API 14 compatible; `setInterface` itself is API 21+), runs a small DHCP client + ARP, and forwards IPv4 between the ECM bulk endpoints and a `VpnService` TUN.
  - **Wi-Fi hotspot helper**: reflection `WifiManager.setWifiApEnabled` on Android 4.x; opens the system hotspot settings on Android 5.0+ where the platform forbids direct toggling. Hints about Android 12+ "Allow clients to use VPN".
  - Foreground notification (notification channel on Android 8+), log to UI + logcat tag `VoGTPlus`.
  - Desktop JVM self-test for the frame helpers (`android/test/FrameTest.java`).
  - Build script: `android/build.ps1` (aapt2 + javac + d8 + zipalign + apksigner).
- APK release asset: `VoGTPlus-Android-v1.0.0.apk` (tag `android-v1.0.0`).

## v1.0.0 - 2027-01-01

Initial public release (Windows-first).

### VoGT+ Toolbox
- New layout: top connection/status bar, left navigation, bottom live log.
- **设备**: auto-detect AT port, `ATI -> AT -> ATE0` wake sequence, device info
  (model / firmware / IMEI / ICCID / SIM / signal / registration / operator),
  USB mode 30/31 switch, ADB on/off, module reboot (`AT+CFUN=1,1`), UAC2 soundcard
  helper (`/etc/init.d/bw_soundcard`), auto-reconnect after USB re-enumeration.
- **SIM**: slot switch (`AT+GTSWITCHSIM=0` physical SIM / `=1` built-in SIM),
  shows `AT+GTDUALSIM?`, `AT$QCSIMSTAT?`, `AT$QCSIMAPP?`, `CPIN`, `CCID`, `COPS`, `CEREG`;
  polls `AT+CPIN?` after switching and refreshes automatically.
- **连接**: APN / `CGDCONT` / `CGACT` / `GTRNDIS` (ECM mode 31), Windows adapter
  discovery (Baiwang/NDIS/ECM), `ipconfig /renew`, ping test.
- **语音**: `ATD<number>;`, `ATA`, `ATH`, `AT+CLCC`; incoming-call popup on
  `RING` / `+CLIP`.
- **网络诊断**: `AT+GTCCINFO?` parser for LTE serving cell + neighbours
  (MCC/MNC, TAC, CellID, EARFCN, PCI, band, bandwidth, RSSNR, RXLEV, RSRP, RSRQ).
- **AT 指令**: arbitrary AT with timeout, quick command buttons, favourites and
  history, capability probe, `AT+SYSCMD` shell.
- **串口**: COM port list plus module USB interface classification.
- **日志**: unified source-tagged log (AT/DEV/NET/VOICE/SYS), filter, export
  (with redaction option), auto-scroll.
- `--selftest <file>` headless mode for quick verification.
- New app icon and toolbar logo.

### VoGT+ Driver Installer
- One-click installer for:
  - Qualcomm USB serial driver -> "Qualcomm HS-USB AT Port 9003" (MI_02 / MI_03)
  - Android WinUSB ADB driver -> "Android Composite ADB Interface" (MI_05)
  - Baiwang NDIS driver -> "Baiwang Wireless Ethernet Adapter" (MI_04, QMI/RNDIS mode only)
- Uses SetupAPI force-install (same as "Update driver -> Let me pick from a list")
  because the signed INFs do not list `VID_2CA3&PID_4009`.
- Embedded drivers extracted to `%ProgramData%\VoGTPlus\driver`, log to
  `%ProgramData%\VoGTPlus\driver_install.log`; `/silent`, `/reinstall`, `/log:<file>`.
- Toolbox "安装驱动 (AT/ADB/网卡)" button launches it with UAC.

### Docs
- `docs/USER_GUIDE.md`, `docs/DRIVER_INSTALL.md`, `docs/MODULE_AT_NOTES.md`, `docs/DESIGN.md`.
