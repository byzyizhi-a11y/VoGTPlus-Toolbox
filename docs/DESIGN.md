> 注：文档中的 C:\VoGTPlus\... 等本机路径为作者环境；在本仓库中对应 `src/`（源码）与 `dist/`（构建输出），
> 设备相关的实测/AT 备注见 [MODULE_AT_NOTES.md](MODULE_AT_NOTES.md)。

# VoGT+ Toolbox 设计方案（Windows 优先版）

> 重新设计自 `VoGTPlus_Toolbox.txt`（原 15 模块 + 跨平台 + Tauri/React/Rust 规划）
> 目标设备：DJI Cellular Dongle 2（IG831T，Fibocom NL668T-GL，Qualcomm MDM9607 / 9x07）
> 决策：**先做 Windows（.NET WinForms，单 exe），跨平台以后再说。**

---

## 1. 定位与原则

1. **Windows 先行**：V1.x 只做 Windows，使用现有的 .NET 4.x WinForms + `csc` 单文件工具链（无需 Node/Rust/WebView2），把功能做扎实。
2. **以本机实测为准**：这台 NL668T-GL 固件裁掉了大量东西（音频栈、部分 AT 指令），规划中的功能要按“这台机器实际支持”来裁剪，不能照搬通用 4G 模块手册。
3. **能力探测驱动**：AT 指令支持情况以运行时探测结果为准，写入本地“能力矩阵”，UI 按能力显示/隐藏，不写死。
4. **不做危险自动化**：固件刷写/EDL 救砖只提供资源包、检查单和备份，不在应用里自动刷机。
5. **协议/能力数据与 UI 分离**：指令表、能力矩阵、APN 配置、脚本用 JSON 存，将来换跨平台 UI 时可直接复用。

---

## 2. 本机实测现状（2027-01-01 探测）

### 2.1 设备状态

| 项 | 实测值 |
|---|---|
| 型号/版本 | Fibocom NL668T-GL，Revision `19906.5090.00.02.00.23` |
| USB 模式 | `AT+GTUSBMODE?` → **30**（当前不是 ECM；需要时切 31） |
| ADB | `AT+ADBEN?` → **1** |
| SIM | `AT+CPIN?` → READY；ICCID `898600F5…`（已脱敏） |
| 运营商/注册 | CHINA MOBILE；`AT+CREG?` 0,1；`AT+CEREG?` 0,1 |
| 信号 | `AT+CSQ` → 30,99（RSSI ≈ -53 dBm） |
| PDP | CID 1 已激活（IPv4 10.222.56.233 + IPv6 地址），CID 5 已激活；CID 2/6/7 预设 APN `ctnet`，CID 5 为 IMS |
| ECM 数据 | `AT+GTRNDIS?` → `+GTRNDIS: 0`（未启动） |
| 短信 | `AT+CPMS?` → ME 28/90；`AT+CMGF?` → 0（PDU） |
| 呼叫设置 | `AT+CNMI?` → 0,0,0,0,0；`AT+CLIP?` → 0,2；`AT+COLP?` → 0,2 |

### 2.2 指令支持（实测）

**支持：**
- 设备/信息：`ATI`、`AT+CGMR`、`AT+CGSN`、`AT+CCID` / `AT+QCCID` / `AT+ICCID`、`AT+CPIN?`
- 网络：`AT+CSQ`、`AT+CREG?`、`AT+CGREG?`、`AT+CEREG?`、`AT+COPS?`、`AT+GTRAT?`（→ `+GTRAT: 3,3`）
- 小区信息：**`AT+GTCCINFO?`**（LTE 服务小区 14 字段 + 邻区 12 字段；含 MCC/MNC/TAC/CellID/EARFCN/PCI/band/bandwidth/RSSNR/RXLEV/RSRP/RSRQ）
- PDP/数据：`AT+CGDCONT?`、`AT+CGACT?`、`AT+CGPADDR`、`AT+GTRNDIS`、`AT+CGACT=`
- USB：`AT+GTUSBMODE?`、`AT+GTUSBMODE=30/31`、`AT+ADBEN?`、`AT+ADBEN=0/1`
- 语音：`ATD<号码>;`、`ATA`、`ATH`、`AT+CLCC`（来电 `RING`/`+CLIP`）
- 短信：`AT+CMGF?`、`AT+CPMS?`（需先 `AT+CMGF=1` 才能用文本模式 `AT+CMGL`/`AT+CMGS`）

**不支持（实测返回 ERROR）：**
- `AT+QENG="servingcell"`、`AT+QCSQ`、`AT+QCAINFO`（Quectel 风格信号/小区）
- `AT+GTCAINFO?`、`AT+CIREG?`、`AT+QIMS?`（载波聚合/IMS 状态）
- 结论：**IMS/VoLTE 注册状态没有 AT 接口**；信号诊断必须用 `AT+GTCCINFO?`。

### 2.3 关键行为/坑

- AT 口：`USB\VID_2CA3&PID_4009&MI_02`（本机 `Qualcomm HS-USB AT Port 9003 (COM30)`）；**某些情况下需先发 `ATI` 再发 `AT` 才会响应后续 AT 命令**（已内置为连接唤醒序列 `ATI → AT → ATE0`）。
- 切换 ADB/USB 模式会重新枚举 USB，COM 口可能消失/换号 → 需按 VID/PID/MI_02 自动重连。
- USB 模式 30 = 大疆私有组合（无标准 ECM 网卡）；**上网需要 31**。
- 模块上读取 `mtd` 原始字符设备曾导致模块挂起（需拔插）；备份/救砖相关操作必须用安全方式（`/dev/mtdblockN` + 限长读取），且放在独立确认流程里。
- 语音音频：AP 侧 QDSP6 音频栈被裁（内核无 q6voice/q6afe/q6adm/q6asm、无 voice ALSA 卡），但已通过**用户态语音桥**打通：模块侧 AFE SEC_AUXPCM 0x100C/0x100D → CVP → IVPCM（8k 单声道）↔ UAC2（`libtinyalsa`，48k/44.1k 2ch）；Windows 侧在工具箱内用 WinMM 将 UAC2 声卡与电脑麦/扬声器双向桥接。语音桥在通话接通后复用**通话实际使用的 MVM 句柄**，常驻进程跨通话复用；重启模块可重置。当前不做通话中重启语音桥。

---

## 3. 对原 15 模块的重新设计

| # | 原模块 | 重新设计 | 版本 |
|---|---|---|---|
| 1 | 设备管理 | **保留，合并“串口管理”**：自动识别 AT 口（VID 2CA3/PID 4009/MI_02）、型号/固件/SIM/IMEI/ICCID/信号/模式/ADB、连接唤醒、重枚举自动重连、模块重启（`AT+CFUN=1,1`） | V1.0 |
| 2 | AT 指令中心 | **保留**：AT 终端、历史、收藏、自定义、超时、响应高亮、`AT+SYSCMD` shell、能力探测（自动试指令并记录支持矩阵） | V1.0 |
| 3 | 网络诊断 | **保留但换数据源**：`AT+GTCCINFO?` 解析服务/邻区（RAT/MCC/MNC/TAC/CellID/EARFCN/PCI/band/带宽/RSSNR/RXLEV/RSRP/RSRQ），加 CSQ/COPS/CEREG、RAT；不做 QENG/QCSQ/QCAINFO；可加历史曲线（自绘） | V1.0 |
| 4 | 网络连接 | **只做 ECM（模式 31）**：APN 配置集、CGDCONT/CGACT、GTRNDIS 启停、状态（GTRNDIS?/CGPADDR/CGACT?）、Windows 网卡 IP/DHCP、自动重拨看门狗、IPv4/IPv6 显示；**不做 PPP/MBIM/QMI** | V1.1（基本启停 V1.0 保留） |
| 5 | Voice & IMS Lab | **缩小**：通话控制（ATD/ATA/ATH/CLCC）、来电弹窗（RING/+CLIP）、通话记录；短信（CMGF=1、CMGL/CMGS、到达通知、收发记录）；**IMS/VoLTE 状态显示为“不支持/未知”**（无 AT 接口）；**UAC2 双向通话音频已集成到语音页**（模块语音桥 + 电脑麦/扬声器桥接、自动启动、ADB 安装） | V1.2 |
| 6 | 日志中心 | **保留**：统一日志（AT 收发、设备事件、网络、脚本、UI 操作），来源/级别过滤、搜索、自动滚动、导出 txt、脱敏开关 | V1.0 |
| 7 | 固件管理 | **改为“固件与救砖（只读+资源）”**：固件信息、型号/版本校验、EDL 资源包（`prog_nand_firehose_9x07.mbn`、分区表、本地镜像 SHA256）、EFS/NV 备份（ADB + `/dev/mtdblock` 限长读取，需确认）；**应用内不自动刷机**、无 OTA | V1.3 |
| 8 | 脚本中心 | **保留**：步骤脚本（发送 AT、等待响应、期望匹配、延时、变量、循环）、导入导出 JSON、执行记录 | V1.3 |
| 9 | 兼容性数据库 | **改为本地能力矩阵**：按“型号+固件版本”缓存各 AT 指令支持结果，JSON 存储；不做在线 DB | V1.3（基础能力探测 V1.0） |
| 10 | 诊断报告 | **保留**：一键收集设备/SIM/网络/PDP/AT 能力/网卡/系统，脱敏 IMEI/ICCID/号码，导出 Markdown/HTML | V1.3 |
| 11 | 更新中心 | **暂缓到 V2**（可做“检查新版本”链接，不做自动更新） | V2 |
| 12 | 流量监控 | **保留（主机侧）**：Windows 网卡计数采样（速率/累计/会话时长），网卡选 Baiwang/NDIS/ECM；模块侧无流量 AT 接口 | V1.1 |
| 13 | 网络测试 | **保留**：Ping（延迟/丢包/次数）、DNS 解析、IPv4/IPv6 连通性 | V1.1 |
| 14 | 串口管理 | **合并进设备管理**：端口扫描、按 USB MI 分类（MI_00 DIAG / MI_02 AT / MI_06 ADB）、波特率、打开/关闭、状态；另留“串口”页做原始终端 | V1.0 |
| 15 | 系统信息 | **合并进诊断报告/设备页**：OS、驱动/网卡、USB 设备、.NET 环境 | V1.3 |

> 原“跨平台（macOS/Linux）+ Tauri/Rust/React”整体移到 **V2.0**：等 Windows 版功能稳定后，再决定是否用 Tauri 重做 UI（协议层/数据格式已按 JSON 解耦，迁移成本可控）。

---

## 4. 版本计划（Windows）

| 版本 | 内容 |
|---|---|
| **V1.0** | 核心框架（串口/AT/日志/能力探测）＋ 设备管理（含串口）＋ AT 指令中心 ＋ 网络诊断（GTCCINFO 解析）＋ 现有拨号/上网/ADB 功能保留（不回归） |
| **V1.1** | 连接管理增强（APN 配置集、自动重拨看门狗、IPv6、网卡/IP 状态刷新）＋ 流量监控 ＋ 网络测试（Ping/DNS/丢包） |
| **V1.2** | 语音/短信：来电提醒、通话记录、短信收发/列表；**语音音频已集成**（UAC2 双向、模块语音桥自动启动/常驻、ADB 安装） |
| **V1.3** | 脚本中心 ＋ 诊断报告（脱敏）＋ 固件与救砖资源（只读、EDL 资源、EFS/NV 备份）＋ 能力矩阵持久化 |
| **V2.0** | 跨平台重构（Tauri 或等价）、更新中心、更多模块（Quectel 等）适配 |

---

## 5. 技术架构（Windows，单 exe）

```
┌───────────────────────────── UI (WinForms) ─────────────────────────────┐
│ 顶部栏：串口 / 连接 / 型号 / SIM / 信号 / 数据状态                       │
│ 左侧导航：设备 AT 网络诊断 连接 语音 短信 串口 日志 脚本 报告 固件       │
│ 主内容区（UserControl 切换）  ＋ 底部日志（过滤/导出/自动滚动）           │
└─────────────────────────────────────────────────────────────────────────┘
        │ 事件/命令
┌───────┴──────────────────────── 核心层 ─────────────────────────────────┐
│ AtLink        串口打开/唤醒(ATI→AT→ATE0)/命令队列/超时/未请求行事件      │
│               USB 重枚举后按 VID/PID/MI_02 自动重连（WMI）                │
│ AtCatalog     指令定义 + 能力探测（支持/不支持/错误码）+ 能力矩阵缓存     │
│ DeviceSession ATI/CGMR/CGSN/CCID/CPIN/CSQ/CEREG/COPS/GTUSBMODE/ADBEN...  │
│ NetDiag        GTCCINFO 解析（服务/邻区）、CSQ/COPS、信号历史             │
│ NetConn        APN 配置集、CGDCONT/CGACT、GTRNDIS 启停、网卡状态          │
│ VoiceSms       CLCC/RING/CLIP/通话记录、CMGF/CMGL/CMGS                    │
│ TrafficSampler 网卡计数采样（速率/累计）                                   │
│ NetProbe       Ping/DNS/丢包/IPv4/IPv6                                    │
│ ScriptEngine   脚本解析/执行/取消/结果记录                                 │
│ ReportBuilder  设备+能力+网络+系统 → 脱敏报告                               │
│ LogHub         统一日志环形缓冲（来源/级别/时间）+ 导出                     │
│ Store          JSON：settings / history / favorites / apn_profiles /       │
│                capabilities / logs / scripts                              │
└───────────────────────────────────────────────────────────────────────────┘
```

要点：
- **AT 收发统一入口** `AtLink.Send(cmd, timeout)`；UI 不直接碰 `SerialPort`；后台线程收行、`RING/+CLIP`、短信到达等以事件分发。
- **唤醒序列**：打开串口后固定 `ATI` → `AT` → `ATE0`，见第 2.3 节。
- **能力探测**：连接后（或手动点“探测”）对已知指令表逐一发送一次，结果写入 `capabilities.json`，UI 据此启用/禁用按钮。
- **重连**：ADB/USB 模式/重启/声卡脚本后 USB 重枚举 → 用 WMI 找 `VID_2CA3&PID_4009&MI_02` 的 COM 号并自动打开。
- **安全**：重启、切换 USB 模式、清空短信、导出设备标识等操作弹确认；报告中默认脱敏。
- **存储位置**：`%AppData%\VoGTPlus\`（设置、历史、能力矩阵、日志文件）；可“打开数据目录”。

---

## 6. 界面（Windows）草案

- **顶部工具条**：AT 串口下拉 + 刷新 + 连接/断开；状态灯（连接/SIM/注册/信号/数据）；当前型号/版本。
- **左侧导航**（列表）：
  1. 设备（设备信息、重启、USB 模式、ADB、串口/端口列表）
  2. AT 指令中心
  3. 网络诊断（GTCCINFO + 信号）
  4. 连接（APN / GTRNDIS / 网卡）
  5. 语音 / 短信
  6. 串口（原始终端 + 端口管理）
  7. 日志
  8. 脚本
  9. 诊断报告
  10. 固件 / 救砖
- **底部日志面板**：来源过滤（全部/AT/设备/网络/语音/脚本）、清空、导出、脱敏、自动滚动。

---

## 7. 与现有工具箱的关系

现有 `C:\VoGTPlus\VoGT+ toolbox.exe`（5 个 Tab：拨号 / 上网 / ADB·USB / 模块信息 / 高级）是 **V1.0 原型**，已经覆盖：AT 串口、AT 唤醒、拨号/来电提醒、APN/CGACT/GTRNDIS、ADB/GTUSBMODE、模块信息、自定义 AT/AT+SYSCMD。
重构时保留这些代码逻辑（尤其 AT 收发、重连、GTRNDIS、GTUSBMODE、ADB），按本方案扩展为左侧导航 + 新模块。

---

## 8. V1.0 验收点

1. 打开程序自动找到 `AT Port (COM30)`；连接后自动 `ATI → AT → ATE0` 成功。
2. 设备页正确显示型号/固件/IMEI(可遮)/ICCID(可遮)/SIM/注册/CSQ/运营商/USB 模式/ADB。
3. AT 中心可发任意 AT，历史可回看，常用指令收藏；能力探测能识别支持/不支持。
4. 网络诊断能解析 `AT+GTCCINFO?`（服务小区 + 邻区）并显示 RSRP/RSRQ/SINR(原始+换算)/PCI/CellID/TAC/band/EARFCN。
5. 日志按时间统一记录、可过滤、可导出（默认可脱敏）。
6. 原拨号/来电/上网/ADB/USB 模式功能不回归。
7. 切换 ADB/USB 模式后能自动重连；USB 模式 30/31 状态正确显示。

---

## 9. 需要你确认/注意的点

1. **USB 模式当前是 30**（`+GTUSBMODE: 30`）：如果要 Windows ECM 上网，需要切回 31；切模式会重枚举 USB。
2. 目前 `AT+GTRNDIS?` 为 0（ECM 数据桥未启动），PDP CID1 已激活；上网点“启动上网”即可（APN 默认 `cmnet`，你的卡是中国移动）。
3. `AT+GTCCINFO?` 的字段换算（尤其 RSRP/RSRQ/RSSNR 与 band 编码）我会按 Fibocom 手册 + 实测校准；如果你手上有 NL668 手册里该指令的定义页，发我一份可以省点时间。
4. 短信建议默认不自动读取（`AT+CMGL` 涉及隐私）；只在用户点开短信页时读取，并支持 PDU/文本两种模式。

