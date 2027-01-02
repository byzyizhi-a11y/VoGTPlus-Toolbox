<p align="center"><img src="assets/logo.png" width="240" alt="VoGT+ Toolbox"></p>

# VoGT+ Toolbox

Windows 与 Android 端的 4G 模块管理与诊断工具，主要面向 **DJI Cellular Dongle 2（IG831T，Fibocom NL668T-GL，Qualcomm MDM9607 / 9x07）**，也适用于同系列 NL668 / 9x07 模组的日常调试。

> 当前已发布：**Windows v1.1.0（短信）** + **VoGT+ classic v1.1.0（Android 4.0+，短信）** + **VoGT+ CE v2.1.0（Android 5.0+，Compose 现代 UI，短信）**。详见 [android/README.md](android/README.md) / [android-modern/README.md](android-modern/README.md)。
> **Windows 语音音频桥（v1.2.0）已集成到源码与本地构建，待发布；** 支持 UAC 下行 + ADB/TCP 双向通话音频与一键安装模块语音桥。

![VoGT+ Toolbox](assets/screenshots/ui_device.png)

## ✨ 功能

| 模块 | 说明 |
|---|---|
| **设备** | 自动识别 AT 口、连接唤醒（`ATI → AT → ATE0`）、型号/固件/IMEI/ICCID/SIM/信号/注册/运营商、USB 模式 30/31、ADB 开关、模块重启、USB 重枚举自动重连、**安装驱动** |
| **SIM** | SIM 卡槽切换：`AT+GTSWITCHSIM=0` 物理 SIM / `=1` 内置 SIM；显示 `AT+GTDUALSIM?`、`AT$QCSIMSTAT?`、`CPIN`、`CCID`、`COPS`、`CEREG`；切换后自动等待 READY |
| **连接** | APN / `CGDCONT` / `CGACT` / `GTRNDIS` 启停（ECM 模式 31）；Windows 网卡（Baiwang/NDIS/ECM）IP 显示、`ipconfig /renew`、Ping 测试 |
| **语音** | `ATD<号码>;` 拨号、`ATH` 挂断、`ATA` 接听、`AT+CLCC` 状态；`RING` / `+CLIP` 来电弹窗；**通话音频**：ADB/TCP 双向原始 8k（下行 9124：模块 CVP→电脑扬声器；上行 9123：电脑麦克风→模块），UAC2 声卡已不作为语音通路；通话接通自动启用；**已知：取消静音时仍可能有电脑麦克风回声/回送，静音只收听干净；语音桥只绑定启动它的那一通电话，下一通需重启模块**；“安装语音桥”可通过 ADB 一键部署 |
| **网络诊断** | `AT+GTCCINFO?` 解析 LTE 服务小区 + 邻区（MCC/MNC、TAC、CellID、EARFCN、PCI、Band、带宽、RSSNR、RXLEV、RSRP、RSRQ），附原始返回 |
| **AT 指令** | 任意 AT（超时可调）、常用指令快按钮、收藏 / 历史、**能力探测**（逐条试安全查询指令）、`AT+SYSCMD` 模块 shell |
| **串口** | 所有 COM 端口 + 模块 USB 接口分类（MI_00 DIAG / MI_02 AT / MI_05 ADB / MI_06 UAC2 等） |
| **日志** | 统一日志（AT / DEV / NET / VOICE / SYS），按来源筛选、清空、导出 txt（可脱敏）、自动滚动 |
| **关于** | 应用图标、开发者头像/信息（iC1aude / @byzyizhi-a11y）、GitHub / Releases / Issues / 使用说明链接、MIT 许可与免责声明 |
| **驱动安装** | 独立安装程序：一键装好 **Qualcomm AT 串口（MI_02/MI_03）+ ADB（MI_05）+ Baiwang NDIS 网卡（MI_04）** 驱动，全新电脑免折腾 |
| **短信** | 短信页：读取/列表、删除、发送（PDU/UCS2，单条最多 70 字）；中文 UCS2 解码；**CMCC 实体卡实测收发正常** |
| **Android** | **VoGT+ CE（Android 5.0+，Compose Material 3 现代 UI，推荐）** 与 **VoGT+ classic（Android 4.0+，旧版 UI）**：设备 / SIM / 上网 / 诊断 / AT / 热点 / **短信**（PDU 发送、UCS2 解码、删除） |

## 🚀 快速开始

1. 在本仓库的 **Releases** 页面下载 `VoGTPlus-Toolbox-v1.1.0-win-x64.zip` 并解压（内含 `VoGT+ Toolbox.exe`、`VoGT+ Driver Installer.exe` 和使用说明），放在**同一目录**。也可以单独下载 `VoGTPlus_Toolbox.exe` / `VoGTPlus_Driver_Installer.exe`（下好后改名回 `VoGT+ Toolbox.exe` / `VoGT+ Driver Installer.exe` 即可）。
2. 插入模块（USB `VID_2CA3 PID_4009`）。
3. 运行 **`VoGT+ Driver Installer.exe`**，UAC 点“是”。完成后如果设备没立即生效，拔插模块或重启后再运行一次。
   - 安装后“设备管理器 → 端口”应出现 `Qualcomm HS-USB AT Port 9003 (COMx)`（甚至两个：MI_02 与 MI_03）。
4. 运行 **`VoGT+ Toolbox.exe`**，顶部串口自动识别 → 点“连接”。
5. 上网：
   - **USB 模式 30（大疆私有 / QMI）**：驱动安装后会出现 `Baiwang Wireless Ethernet Adapter`，自动可用；
   - **USB 模式 31（标准 CDC-ECM）**：设备页切到 31，连接页设置 APN 后“启动上网（GTRNDIS=1,1）”。
6. SIM 卡槽：SIM 页“切到物理 SIM (0)” / “切到内置 SIM (1)”。**拨打电话/收发短信需使用 CMCC 实体 SIM（0）；内置 eSIM 不能拨号。**

### 🎧 Windows 通话音频（ADB/TCP 双向，UAC 不再使用）

1. 设备页确认 **启用声卡 (UAC2)** 已生效；Windows 应出现 `麦克风 (Source/Sink)` / `扬声器 (Source/Sink)`。
2. 首次使用：设备页点 **打开 ADB**（保持 ADB 开启），等系统识别 ADB；语音页点 **安装语音桥**（源码构建的 `dist/voice` 与 `dist/platform-tools` 已包含所需文件）。
3. 语音页确认“播放到的扬声器”选中耳机/扬声器、“我的麦克风”选中电脑麦克风；旧的模块 UAC 下拉不再使用。勾选 **通话时自动启用**。若下拉不完整，点一次“刷新音频设备”。
4. 拨打或接听。Toolbox 会启动模块语音桥，并通过 `adb forward tcp:9123` 和 `tcp:9124` 建立 8k 原始双向音频：下行由模块 CVP 经 TCP 送到电脑扬声器，上行由电脑麦克风经 TCP 送到模块。**UAC2 声卡已完全绕开**（其播放端单独打开时也会引入噪声；原始 CVP 下行实测正常）。
   - **重要限制（当前版本）**：模块语音桥只绑定启动它的那一通电话。第一通（尤其是重启模块后的第一通）可正常通话；**第二通起对方声音会消失，需先重启模块**。之前的“跨通话复用”结论是误判。
5. 手动可用：**启动语音桥**（必须已接通电话）、**接通/停止上行**、**刷新音频设备**、**测试音频**、**静音**（把 TCP 上行样本清零，只收听）。实测首通静音时 10086 下行录音是正常语音，不再有 640 Hz 噪声。
   - **通话后自动重启并切回物理SIM**：语音页勾选后，每一通结束会自动发送 `AT+CFUN=1,1`、等待重连、自动切回物理 SIM0，等待约 40~60 秒并注册 46000 后即可拨下一通（下一通仍是重启后首通）。这是把当前的“单通限制”自动化，不改变语音桥本身只绑定首通的限制。默认关闭，勾选状态会保存。
6. **已知问题**：取消静音后，电脑麦克风/环境声仍会被回送到电脑（自己/嘈杂）；上行回声尚未解决。建议当前保持静音收听；若要测试双向，先用耳机/耳麦并把“我的麦克风”选为耳麦麦克风，排除电脑扬声器被内置麦克风收进去的声学回声。
7. 注意：调制解调器返回的 `+CLCC` 在接通后可能丢失号码；现在已有真实通话时空号码状态也会保持通话，避免通话中误停上行。语音桥需要对启动它的这一通有效，无号码来电不会自动识别，请手动启动语音桥/接通音频。模块重启后 SIM 会回到内置 eSIM，需要先切回物理 SIM 才能拨号。

> 详细按键与命令说明见 [docs/USER_GUIDE.md](docs/USER_GUIDE.md)。

### 📱 Android 版

现在有两个 Android 安装包（**同包名 `com.vogtplus.toolbox`、同签名**，不能同时安装；Android 5.0+ 安装 CE 会自动升级 classic）：

| 版本 | 最低 Android | UI / 技术 | Release |
|---|---|---|---|
| **VoGT+ CE v2.1.0（推荐）** | Android 5.0+（API 21） | Kotlin + Jetpack Compose + Material 3；6 个底部标签（设备/上网/短信/诊断/AT/日志）、卡片、状态胶囊、深色/浅色、Android 12+ 动态取色 | `ce-v2.1.0` → `VoGTPlus-CE-v2.1.0.apk` |
| **VoGT+ classic v1.1.0** | Android 4.0+（API 14） | Java + Views 单页滚动（含短信区） | `classic-v1.1.0` → `VoGTPlus-classic-v1.1.0.apk` |

**VoGT+ CE（Android 5.0+）快速开始：**

1. Releases 下载 `VoGTPlus-CE-v2.1.0.apk` 安装（允许“未知来源”；已装 classic 会直接升级）。
2. 用 **OTG** 把模块接到设备 → 右上角「连接」→ 允许 USB 权限。
3. 设备页：切换 USB 模式 30/31、ADB、SIM 卡槽（0 物理 / 1 内置）；切换模式会重新枚举，等待自动重连。
4. 上网页：填 APN →「开始 ECM 上网」→ 允许 VPN；日志出现 `DHCP: IP=...`、`ECM: 已连接 ...` 即成功。
5. 短信页：点「刷新」读列表；输入号码/内容 →「发送短信」；卡片上可回复/删除。读取会让模块把未读标为已读；发送为 UCS2 单条（≤70 字），CMCC 实体卡实测可收发。
6. 热点：Android 5.0+ 无直接 API，点「尝试开启」失败后会打开系统热点设置；**Android 12+** 在系统热点设置里打开「允许客户端使用 VPN」后，热点客户端可共享本 App 的 VPN/ECM。
7. 用户态 ECM 仅 IPv4、占用一个 VPN、需要 OTG；详见 [android-modern/README.md](android-modern/README.md)。

**VoGT+ classic（Android 4.0+）**：安装 `VoGTPlus-classic-v1.1.0.apk`；向下滚动到“短信”区使用短信；其余步骤同上（「连接模块」「ECM 模式 31」「开始 ECM 上网」）。说明见 [android/README.md](android/README.md)。

<p align="center"><img src="assets/screenshots/android_main.png" width="260" alt="VoGT+ classic Android"></p>

## ⚠️ 使用注意

- **AT 口唤醒**：本模块的 AT 口有时需要先发 `ATI` 再发 `AT` 才会响应后续 AT 命令；工具箱在连接时已自动执行 `ATI → AT → ATE0`。
- **AT 口识别**：`USB\VID_2CA3&PID_4009&MI_02`（部分模式下 `MI_03` 也是 AT 口）。工具箱默认连接 MI_02。
- **驱动为什么必须装**：`qcser.inf` 里没有 `VID_2CA3&PID_4009` 的硬件 ID，全新 Windows 不会自动给 AT 口匹配驱动，所以驱动安装程序使用 SetupAPI“从列表选取”方式强制安装（与设备管理器手动更新驱动等效）。
- **SIM 切换后的实体卡**：若切回 `0` 后显示 `SIM ERROR`，先确认卡插好；必要时拔插模块（断电重插）后再切一次。
- **USB 模式 31（ECM）下**驱动安装程序会自动跳过 NDIS（MI_04 此时是 ECM 接口），避免冲突；切回 30 后重跑一次即可装回 NDIS。
- `AT+QENG`、`AT+QCSQ`、`AT+QCAINFO`、`AT+GTCAINFO?`、`AT+CIREG?`、`AT+QIMS?` 在该模块上返回 `ERROR`，网络诊断改用 `AT+GTCCINFO?`。
- MI_00 / MI_01（diag 等接口）未绑定驱动，设备管理器里会显示为 “Baiwang” 黄叹号，不影响 AT/ADB/上网。
- 模块上**不要直接读取 `/dev/mtd` 原始字符设备**（可能导致模块挂起，需要拔插恢复）。
- **Android 版**：`Android 5.0+` 第三方 App 无法直接开关热点（App 会提示并打开系统设置）；热点客户端走本 App 的 VPN 需 Android 12+ 的“允许客户端使用 VPN”。ECM 上网由 App 在用户态实现（VpnService），不是内核网卡；详见 [android/README.md](android/README.md) / [android-modern/README.md](android-modern/README.md)。
- **短信**：暂不支持长短信（>70 字）和后台新短信弹窗；读取列表会使模块把未读标记为已读。发送依赖 SIM 的短信中心（CMCC 实体卡实测正常）；内置 eSIM 的 SMSC 为境外号码，发送不保证。

更多模块/AT 备注见 [docs/MODULE_AT_NOTES.md](docs/MODULE_AT_NOTES.md)。

## 🗂️ 仓库结构

```
VoGTPlus-Toolbox/
├─ src/
│  ├─ VoGTPlusToolbox.cs                    # 工具箱源码（C# WinForms，单文件，含短信页）
│  └─ driver_installer/
│     ├─ VoGTDriverInstaller.cs             # 驱动安装程序源码
│     ├─ app.manifest                       # requireAdministrator
│     └─ drv/                               # 驱动文件（不提交，脚本提取）
├─ scripts/
│  ├─ extract-drivers.ps1                   # 从本机 DriverStore 提取驱动包
│  └─ build.ps1                             # 编译工具箱 + 驱动安装程序 → dist/
├─ android/                                  # VoGT+ classic（Android 4.0+，Java，minSdk 14）
│  ├─ AndroidManifest.xml
│  ├─ res/  src/  test/
│  ├─ build.ps1                             # aapt2 + javac + d8 + apksigner → dist/
│  └─ README.md
├─ android-modern/                           # VoGT+ CE（Android 5.0+，Kotlin + Compose，minSdk 21）
│  ├─ app/  build.gradle.kts  settings.gradle.kts
│  ├─ gradlew / gradlew.bat / gradle/
│  ├─ build.ps1
│  └─ README.md
├─ assets/
│  ├─ icon.ico / logo.png
│  └─ screenshots/
├─ docs/
│  ├─ USER_GUIDE.md
│  ├─ DRIVER_INSTALL.md
│  ├─ MODULE_AT_NOTES.md
│  └─ DESIGN.md                             # Windows 优先版设计方案 / 路线图
├─ build.cmd
├─ LICENSE
├─ NOTICE.md
└─ CHANGELOG.md
```

## 🔧 从源码构建

环境：Windows + .NET Framework 4.x（`csc.exe` 随系统自带，**无需 Visual Studio / Node / Rust**）。

```powershell
# 1)（可选，仅驱动安装程序需要）在一台已装好模块驱动的电脑上提取驱动包
powershell -ExecutionPolicy Bypass -File scripts\extract-drivers.ps1
#    如 Baiwang 驱动包不在默认位置：
#    powershell -ExecutionPolicy Bypass -File scripts\extract-drivers.ps1 -BaiwangPackageDir "D:\path\DriverInstaller\windows10"

# 2) 编译
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
# 或双击 build.cmd
```

输出在 `dist\`：
- `VoGT+ Toolbox.exe`
- `VoGT+ Driver Installer.exe`（若 `src\driver_installer\drv\` 里的驱动文件齐全）

### VoGT+ classic（Android 4.0+，Java/Views）

需要 JDK 17（推荐，JDK 25 会让 build-tools 34 的 d8 报错）+ Android SDK（`platforms;android-34`、`build-tools;34.0.0`）：

```powershell
powershell -ExecutionPolicy Bypass -File android\build.ps1
```

输出 `android\dist\VoGTPlus-classic-v1.1.0.apk`。桌面 JVM 自测：
```powershell
javac -d build\test android\src\com\vogtplus\toolbox\FrameUtil.java android\test\FrameTest.java
java -cp build\test FrameTest
javac -d build\test android\src\com\vogtplus\toolbox\SmsMsg.java android\src\com\vogtplus\toolbox\SmsUtil.java android\test\SmsUtilTest.java
java -cp build\test SmsUtilTest
```
详见 [android/README.md](android/README.md)。

### VoGT+ CE（Android 5.0+，Jetpack Compose）

需要 JDK 17 + Android SDK（`platforms;android-34`、`build-tools;34.0.0`），Gradle 8.7（wrapper 已带，腾讯镜像 + SHA-256 校验）：

```powershell
powershell -ExecutionPolicy Bypass -File android-modern\build.ps1
```

输出 `android-modern\dist\VoGTPlus-CE-v2.1.0.apk`。详见 [android-modern/README.md](android-modern/README.md)。

## 🗺️ 路线图

- **Windows v1.2.0（待发布）**：**UAC2 双向通话音频**（模块语音桥 + 电脑麦/扬声器 + 自动启用 + ADB 一键安装/更新）
- **Windows v1.1.0（已发布）**：在 v1.0 基础上新增**短信页**（读取/列表/删除/PDU 发送）
- **VoGT+ classic v1.1.0（已发布）**：Android 4.0+：在 v1.0 基础上新增短信区
- **VoGT+ CE v2.1.0（已发布）**：Android 5.0+ 现代 UI（Kotlin + Compose Material 3），6 个底部标签（设备/上网/短信/诊断/AT/日志），支持短信
- **下一步**：通话记录、长短信（>70 字）与多段拼接、新短信后台通知（CNMI/URC）、连接管理增强（自动重拨、IPv6）
- **后续**：脚本中心、诊断报告（脱敏）、固件/救砖资源（只读）、能力矩阵持久化、更多模组适配 + 更新中心

详见 [docs/DESIGN.md](docs/DESIGN.md)。

## 📄 许可与声明

- 本仓库的**代码与文档**采用 MIT License（见 [LICENSE](LICENSE)）。
- **第三方驱动文件**（Qualcomm / BAIWANG / vivo 等）版权归各自厂商所有，**不随本仓库分发**；`scripts/extract-drivers.ps1` 仅从本机已安装的驱动库中提取供本机构建使用。Releases 中提供的已构建驱动安装程序包含这些驱动，仅供适配该硬件的个人使用；商用/再分发请自行评估并遵守厂商许可。
- `assets/platform-tools/` 内的 **ADB** 文件来自 Android SDK Platform-Tools，遵循其 Apache License 2.0（随附 `NOTICE.txt` 与 `source.properties`），用于将语音桥部署到模块。
- `assets/voice/vogt_voice` 为本项目的模块端语音桥程序；由工具箱的“安装语音桥”通过 ADB 部署到模块 `/data`。
- 本项目与 DJI、Fibocom、Qualcomm、BAIWANG 等厂商无隶属关系；使用本工具及改造硬件产生的任何后果由使用者自行承担，请遵守当地法律法规与运营商条款。


