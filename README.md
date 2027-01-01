<p align="center"><img src="assets/logo.png" width="240" alt="VoGT+ Toolbox"></p>

# VoGT+ Toolbox

Windows 端的 4G 模块管理与诊断工具，主要面向 **DJI Cellular Dongle 2（IG831T，Fibocom NL668T-GL，Qualcomm MDM9607 / 9x07）**，也适用于同系列 NL668 / 9x07 模组的日常调试。

> 当前版本：**V1.0**（Windows 优先版）。跨平台规划在后续版本。

![VoGT+ Toolbox](assets/screenshots/ui_device.png)

## ✨ 功能

| 模块 | 说明 |
|---|---|
| **设备** | 自动识别 AT 口、连接唤醒（`ATI → AT → ATE0`）、型号/固件/IMEI/ICCID/SIM/信号/注册/运营商、USB 模式 30/31、ADB 开关、模块重启、USB 重枚举自动重连、**安装驱动** |
| **SIM** | SIM 卡槽切换：`AT+GTSWITCHSIM=0` 物理 SIM / `=1` 内置 SIM；显示 `AT+GTDUALSIM?`、`AT$QCSIMSTAT?`、`CPIN`、`CCID`、`COPS`、`CEREG`；切换后自动等待 READY |
| **连接** | APN / `CGDCONT` / `CGACT` / `GTRNDIS` 启停（ECM 模式 31）；Windows 网卡（Baiwang/NDIS/ECM）IP 显示、`ipconfig /renew`、Ping 测试 |
| **语音** | `ATD<号码>;` 拨号、`ATH` 挂断、`ATA` 接听、`AT+CLCC` 状态；`RING` / `+CLIP` 来电弹窗 |
| **网络诊断** | `AT+GTCCINFO?` 解析 LTE 服务小区 + 邻区（MCC/MNC、TAC、CellID、EARFCN、PCI、Band、带宽、RSSNR、RXLEV、RSRP、RSRQ），附原始返回 |
| **AT 指令** | 任意 AT（超时可调）、常用指令快按钮、收藏 / 历史、**能力探测**（逐条试安全查询指令）、`AT+SYSCMD` 模块 shell |
| **串口** | 所有 COM 端口 + 模块 USB 接口分类（MI_00 DIAG / MI_02 AT / MI_05 ADB / MI_06 UAC2 等） |
| **日志** | 统一日志（AT / DEV / NET / VOICE / SYS），按来源筛选、清空、导出 txt（可脱敏）、自动滚动 |
| **驱动安装** | 独立安装程序：一键装好 **Qualcomm AT 串口（MI_02/MI_03）+ ADB（MI_05）+ Baiwang NDIS 网卡（MI_04）** 驱动，全新电脑免折腾 |

## 🚀 快速开始

1. 在本仓库的 **Releases** 页面下载 `VoGTPlus-Toolbox-v1.0.0-win-x64.zip` 并解压（内含 `VoGT+ Toolbox.exe`、`VoGT+ Driver Installer.exe` 和使用说明），放在**同一目录**。也可以单独下载 `VoGTPlus_Toolbox.exe` / `VoGTPlus_Driver_Installer.exe`（下好后改名回 `VoGT+ Toolbox.exe` / `VoGT+ Driver Installer.exe` 即可）。
2. 插入模块（USB `VID_2CA3 PID_4009`）。
3. 运行 **`VoGT+ Driver Installer.exe`**，UAC 点“是”。完成后如果设备没立即生效，拔插模块或重启后再运行一次。
   - 安装后“设备管理器 → 端口”应出现 `Qualcomm HS-USB AT Port 9003 (COMx)`（甚至两个：MI_02 与 MI_03）。
4. 运行 **`VoGT+ Toolbox.exe`**，顶部串口自动识别 → 点“连接”。
5. 上网：
   - **USB 模式 30（大疆私有 / QMI）**：驱动安装后会出现 `Baiwang Wireless Ethernet Adapter`，自动可用；
   - **USB 模式 31（标准 CDC-ECM）**：设备页切到 31，连接页设置 APN 后“启动上网（GTRNDIS=1,1）”。
6. SIM 卡槽：SIM 页“切到物理 SIM (0)” / “切到内置 SIM (1)”。

> 详细按键与命令说明见 [docs/USER_GUIDE.md](docs/USER_GUIDE.md)。

## ⚠️ 使用注意

- **AT 口唤醒**：本模块的 AT 口有时需要先发 `ATI` 再发 `AT` 才会响应后续 AT 命令；工具箱在连接时已自动执行 `ATI → AT → ATE0`。
- **AT 口识别**：`USB\VID_2CA3&PID_4009&MI_02`（部分模式下 `MI_03` 也是 AT 口）。工具箱默认连接 MI_02。
- **驱动为什么必须装**：`qcser.inf` 里没有 `VID_2CA3&PID_4009` 的硬件 ID，全新 Windows 不会自动给 AT 口匹配驱动，所以驱动安装程序使用 SetupAPI“从列表选取”方式强制安装（与设备管理器手动更新驱动等效）。
- **SIM 切换后的实体卡**：若切回 `0` 后显示 `SIM ERROR`，先确认卡插好；必要时拔插模块（断电重插）后再切一次。
- **USB 模式 31（ECM）下**驱动安装程序会自动跳过 NDIS（MI_04 此时是 ECM 接口），避免冲突；切回 30 后重跑一次即可装回 NDIS。
- `AT+QENG`、`AT+QCSQ`、`AT+QCAINFO`、`AT+GTCAINFO?`、`AT+CIREG?`、`AT+QIMS?` 在该模块上返回 `ERROR`，网络诊断改用 `AT+GTCCINFO?`。
- MI_00 / MI_01（diag 等接口）未绑定驱动，设备管理器里会显示为 “Baiwang” 黄叹号，不影响 AT/ADB/上网。
- 模块上**不要直接读取 `/dev/mtd` 原始字符设备**（可能导致模块挂起，需要拔插恢复）。

更多模块/AT 备注见 [docs/MODULE_AT_NOTES.md](docs/MODULE_AT_NOTES.md)。

## 🗂️ 仓库结构

```
VoGTPlus-Toolbox/
├─ src/
│  ├─ VoGTPlusToolbox.cs                    # 工具箱源码（C# WinForms，单文件 ~2300 行）
│  └─ driver_installer/
│     ├─ VoGTDriverInstaller.cs             # 驱动安装程序源码
│     ├─ app.manifest                       # requireAdministrator
│     └─ drv/                               # 驱动文件（不提交，脚本提取）
├─ scripts/
│  ├─ extract-drivers.ps1                   # 从本机 DriverStore 提取驱动包
│  └─ build.ps1                             # 编译工具箱 + 驱动安装程序 → dist/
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

## 🗺️ 路线图

- **V1.0（当前）**：设备 / SIM / 连接 / 语音 / 网络诊断 / AT 指令 / 串口 / 日志 + 驱动安装程序
- **V1.1**：连接管理增强（自动重拨、IPv6、APN 配置集）、流量监控、网络测试（Ping / DNS / 丢包）
- **V1.2**：短信（收发 / 列表）、通话记录
- **V1.3**：脚本中心、诊断报告（脱敏）、固件/救砖资源（只读）、能力矩阵持久化
- **V2.0**：跨平台（UI 重做）+ 更新中心 + 更多模组适配

详见 [docs/DESIGN.md](docs/DESIGN.md)。

## 📄 许可与声明

- 本仓库的**代码与文档**采用 MIT License（见 [LICENSE](LICENSE)）。
- **第三方驱动文件**（Qualcomm / BAIWANG / vivo 等）版权归各自厂商所有，**不随本仓库分发**；`scripts/extract-drivers.ps1` 仅从本机已安装的驱动库中提取供本机构建使用。Releases 中提供的已构建驱动安装程序包含这些驱动，仅供适配该硬件的个人使用；商用/再分发请自行评估并遵守厂商许可。
- 本项目与 DJI、Fibocom、Qualcomm、BAIWANG 等厂商无隶属关系；使用本工具及改造硬件产生的任何后果由使用者自行承担，请遵守当地法律法规与运营商条款。
