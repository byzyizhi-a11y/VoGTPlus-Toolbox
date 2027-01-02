# Changelog

## Windows v1.2.0 (unreleased)

- **新增“关于”页**（左侧导航）：应用图标、开发者头像与信息（iC1aude / @byzyizhi-a11y）、GitHub 主页 / 项目仓库 / Releases / Issues / 使用说明链接、MIT 许可与免责声明；头像取自 `avatar.jpg`，图标使用现有 VoGT+ logo。**Android CE 与 classic 同步新增 About 页**。
- **新增“通话后自动重启并切回物理SIM”选项**（语音页）：每通电话结束（挂断或对方结束）自动发送 `AT+CFUN=1,1`，等待 AT/ADB 重连后自动切回物理 SIM0，并等待注册；约 40~60 秒后下一通就是重启后首通。默认关闭，设置会保存。实测：10086 通话后自动重启、串口自动重连、SIM 自动从槽1切回槽0、ADB 仍为 1、语音桥不预启动。
- 该选项只是自动执行原先的“单通后重启模块”，没有取消语音桥首通限制。

- **修复语音慢放（像 0.25x）**：Windows 播放循环原先每写一个 20 ms waveOut buffer 就等它播完再写下一个；实测 2 秒音频耗时 3.291 秒。现改为最多同时排队 8 个 buffer，同样的 2 秒音频耗时 2.024 秒（≈1x）。全 TCP 原始 8k 通路保持不变。
- 清理语音页误导文案：分组改为“ADB TCP 双向；UAC 声卡已停用”，模块麦克风/扬声器下拉标注“未使用”，并移除了对模块 UAC 声卡存在性的强制要求；现在只需要电脑麦克风/扬声器与 ADB。
- **语音页新增 Windows 通话音频（全 ADB/TCP，UAC 不再使用）：**
  - 上下行全部使用 ADB 端口转发 TCP：下行 9124（模块 CVP 原始 8k→电脑扬声器）、上行 9123（电脑麦克风→模块）。实测模块 UAC2 的播放（下行）即使单独打开也会引入噪声；CVP 原始 8k 下行 capture 正常（平坦度≈0.15），因此彻底绕开 UAC。自动识别设备并支持静音、测试、刷新。
  - 通话自动模式：检测到带号码的已接通电话后，先打开电脑 UAC2 音频，再启动模块语音桥并接通音频；通话结束上行停止、下行音频通路保留。**已知限制：语音桥只绑定启动它的那一通电话；下一通需重启模块。**
  - 手动控制：启动语音桥、接通/停止音频、测试音频、静音上行。
  - 新增 **安装语音桥**：通过随包 `platform-tools/adb.exe` 将 `voice/vogt_voice` 与启动脚本推送到模块 `/data`。
- 通话接通时自动刷新音频设备列表，修复模块重启后 UAC2 输出端点延迟枚举导致“未选择/无声”的问题。
- **定位并绕开模块 UAC2 固件噪声**：UAC 下行固定 48000 Hz、上行固定 44100 Hz，同时打开会在模块麦克风输出约 640 Hz 的强噪声（录音 RMS≈16000，平坦度≈0.37）。现只让 UAC 走下行；上行走 ADB/TCP。首通静音录音为干净语音（平坦度≈0.19）。旧版“软件静音保留 UAC 上行流”会继续触发该噪声，已废弃。
- **静音**现在只把 TCP 上行样本清零（保留连接）。**已知上行回声问题**：取消静音、TCP 上行有声音时，电脑麦克风/环境声仍会被回送到电脑（首通实测取消静音 RMS≈11406、平坦度≈0.37）；模块/CVP 回声路径尚未解决。当前建议静音单听；要测试双向先用耳机/耳麦并把“我的麦克风”选为耳麦麦克风。
- 修复通话中误判结束：模块接通后 `+CLCC` 号码可能变成空字符串，旧逻辑会误认为通话结束并停止上行；现在已有真实通话时，空号码连接状态也保持通话。
- 修复“电话中途停止上行”导致对方听不到：`HasActiveVoiceCall` 保留已接通状态，挂断按钮会显式停止 TCP 上行。
- 音频路由改为**每次启动时按设备名实时解析**（不再使用旧的 waveOut 索引）；修复 Windows 设备顺序在 UAC2 重新枚举后变化、旧索引把“模块扬声器”打开成电脑扬声器，导致电脑一直回放本机麦克风的问题。
- 修复“电话接通但没有对方声音”：**先打开 Windows UAC2 音频通路，再启动模块语音桥**（自动与手动“启动语音桥”均已调整）；若桥启动时 UAC 播放流未打开，IVPCM RX 下行不工作，需重启模块才能重置。干净启动实测先开音频再起桥时 16s 录音 RMS≈5898，反序时录音为静音。
- **模块侧语音桥（`vogt_voice`）：** 用户态 AFE SEC_AUXPCM + CVP/IVPCM + UAC2 下行 + TCP 上行；在 CMCC 实体卡 10086 通话中实测下行音频到 Windows，模块重启后第一通自动启动/下行已验证。**跨通话只有前 1~2 秒残留，随后静音；之前的“跨通话复用”结论为误判，当前多通支持未完成。**
- 发布包新增 `voice/`、`platform-tools/`（含 ADB 与 NOTICE）；构建脚本自动复制。
- 已知限制：语音桥需在通话接通后首次启动，重启模块会重置；无号码来电不会自动触发，需要手动启动/接通；当前不提供通话中停止语音桥（避免留下孤立语音会话）；未做长通话/多设备并发压测。

## Windows v1.1.0 - 2027-01-01

- New **短信** page in VoGT+ Toolbox: inbox list (index / status / sender / date / preview, newest first), full message view, refresh (manual + optional 10s auto), delete selected, send (PDU / UCS2, 70-char single segment), own number + storage/read counters.
- Reading uses `AT+CMGF=1` + `AT+CMGL="ALL"` (UCS2 hex auto-decode), sending uses `AT+CMGF=0` + `AT+CMGS` with `>` prompt + Ctrl-Z.
- Verified on a CMCC physical SIM: read 30 stored messages, send + receive to the SIM's own number.
- New `AtLink.SendPrompt` helper for commands that wait for the `>` prompt.
- `_chkSmsAuto` is off by default; reading marks messages as read (module behavior).

## VoGT+ CE v2.1.0 / VoGT+ classic v1.1.0 - 2027-01-01

- **Android 两款同步新增 About 页**：VoGT+ CE 新增底部“关于”标签；VoGT+ classic 新增“关于”按钮与 AboutActivity。均包含应用图标、开发者头像、iC1aude / @byzyizhi-a11y 信息、GitHub 链接、版本与 MIT/免责声明；头像打包为应用资源。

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



