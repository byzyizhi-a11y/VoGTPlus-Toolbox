# VoGT+ Toolbox 使用说明（V1.0）

适用设备：DJI Cellular Dongle 2（IG831T / Fibocom NL668T-GL / Qualcomm MDM9607 / 9x07）
运行环境：Windows 10 / 11（64 位）+ .NET Framework 4.x
程序：`VoGT+ Toolbox.exe`（驱动安装程序：`VoGT+ Driver Installer.exe`，两者放在同一目录）

界面：顶部工具条 + 左侧导航 + 底部实时日志
左侧导航：**设备 / SIM / 连接 / 语音 / 网络诊断 / AT 指令 / 串口**

---

## 连接

- 顶部“AT 串口”会自动检测 AT 口（`USB\VID_2CA3&PID_4009&MI_02`，例如 COM30）。
- 点“连接”后自动发送 **ATI → AT → ATE0**（本模块需要先 ATI 再 AT 才会响应 AT 命令），返回 OK 才继续。
- 连接后自动读取：型号 / 版本 / IMEI / ICCID / SIM / 信号 / 注册 / 运营商 / USB 模式 / ADB / 数据 / PDP。
- 顶部状态栏：`SIM | 信号 | 注册 | 数据(GTRNDIS=) | USB | ADB | 运营商`；“自动刷新(20s)”会定时刷新这些状态。
- 注意：如果 BaiwangPhone、串口助手等占用了 COM 口，需要先关闭它们。

## 设备

- 显示设备信息（可滚动）。
- 按钮：刷新信息 / 打开 ADB（`AT+ADBEN=1`）/ 关闭 ADB（`AT+ADBEN=0`）/
  USB ECM 模式 31 / USB 私有模式 30 / 重启模块（`AT+CFUN=1,1`）/
  启用声卡（`AT+SYSCMD=/etc/init.d/bw_soundcard`）/ 刷新串口 / **安装驱动 (AT/ADB/网卡)**。
- 切换 ADB / USB 模式 / 重启 / 启用声卡 会导致 USB 重新枚举，工具会自动重连（最长约 75 秒）。

## SIM（卡槽切换）

- 映射（本模块实测）：
  - `AT+GTSWITCHSIM=0` → **物理 SIM**（自己插的实体卡，SUB1）
  - `AT+GTSWITCHSIM=1` → **内置 SIM**（模块自带，SUB2）
- 按钮：切到物理 SIM (0) / 切到内置 SIM (1) / 刷新 SIM 信息。
- 显示：当前槽位；`AT+GTDUALSIM?`（sim_app, sub_app, sys_mode）；`AT+GTDUALSIM`（全部可用 SIM）；
  `AT$QCSIMAPP?`；`AT$QCSIMSTAT?`；`AT+CPIN?`；`AT+CCID`；`AT+COPS?`；`AT+CEREG?`。
- 切换后会重新搜网/注册、短暂断网。工具每 2 秒轮询 `AT+CPIN?`，READY 后自动刷新 SIM / 设备信息（最长约 30 秒）。
- 实体卡切回后若显示 `SIM ERROR`：确认卡已插好，可稍等、拔插模块（断电重插）后再切一次。

## 连接（上网）

- **ECM 模式（USB 模式 31）**：`AT+CGDCONT=1,"IP","<APN>"` → `AT+CGACT=1,1` → `AT+GTRNDIS=0,1` → `AT+GTRNDIS=1,1`
  → Windows 网卡由模块 DHCP 获取 IP（默认 APN `cmnet`）。
- **私有/QMI 模式（USB 模式 30）**：驱动安装后出现 `Baiwang Wireless Ethernet Adapter`，自动可用（无需 GTRNDIS）。
- 按钮：设置APN / 激活/去激活PDP / 启动/断开上网 / 查询状态 / 刷新网卡 / 打开网络连接 /
  刷新IP（`ipconfig /renew`）/ 测试连通性（Ping 223.5.5.5）。
- 网卡区优先显示描述含 Baiwang/NDIS/ECM/USB 的适配器及 IPv4；IP 为 169.254.* 时点“刷新IP”。

## 语音

- 拨打（`ATD<号码>;`，自动补英文分号）/ 挂断（`ATH`）/ 接听（`ATA`）/ 查询状态（`AT+CLCC`）。
- 自动刷新通话状态（2s）；来电弹窗（`RING`/`+CLIP`：是=接听，否=挂断，取消=忽略）。
- **Windows 通话音频（UAC2 双向）**：
  - 设备页先确认“启用声卡 (UAC2)”；Windows 应出现 `麦克风 (Source/Sink)`、`扬声器 (Source/Sink)`。
  - 首次使用：设备页“打开 ADB” → 语音页“安装语音桥”（程序目录需有 `voice/` 和 `platform-tools/`；源码构建的 `dist` 或后续发布包已包含）。
  - 语音页四个下拉自动识别：模块麦克风（对方）→ 电脑扬声器；电脑麦克风 → 模块扬声器。若未发现或模块重启后模块扬声器端点稍晚出现，可点“刷新音频设备”；通话接通时新版也会自动刷新一次。
  - 每次打开通话音频时按**设备名称**实时解析 Windows waveOut/waveIn 设备（而不是复用旧索引），避免模块 UAC2 重新枚举后设备顺序变化，把“模块扬声器”错开到电脑扬声器而出现本机麦克风回声。
  - 勾选“通话时自动启用”：拨号/接听后由自动检测在通话接通时**先打开电脑 UAC2 音频，再启动模块语音桥**（顺序不能反：桥启动时 UAC 播放流未打开会导致接通后没有对方声音）；通话结束上行停止，下行音频通路保留。
  - **重要限制（当前版本）**：语音桥只绑定启动它的那一通电话。重启模块后的第一通可以正常通话；**第二通起没有对方声音，需重启模块**后重新在第一通中启动语音桥。模块重启后 SIM 会回到内置 eSIM，拨号前先切物理 SIM。
  - 手动按钮：启动语音桥（需已接通电话；会先确保电脑音频已打开）、接通音频、停止上行、刷新音频设备、测试音频（4 秒）、静音。
  - **静音现在是软件静音**：保留模块 UAC 上行流、只把电脑麦克风样本清零；旧版直接关闭上行流会导致对方声音也消失。当前实测首通 10086 静音收听正常。
  - **已知问题**：取消静音后，电脑麦克风/环境声会被回送到电脑（听到自己/嘈杂）；此上行回送尚未解决。在修复前建议保持静音，只收听对方声音。
  - 语音桥需要在**通话接通后首次启动**；重启模块会重置语音桥，重启后的第一通电话会自动启动。模块重启后 SIM 回到 eSIM，拨号前先切物理 SIM。
  - 自动检测基于带号码的 `AT+CLCC` 通话条目（模块的空调“幽灵呼叫”会排除）；无号码来电请手动启动语音桥并接通音频。
  - 本模块没有 IMS/VoLTE 状态的 AT 指令。

## 网络诊断

- 一次读取：`AT+GTCCINFO?` + `AT+CSQ` + `AT+COPS?` + `AT+CEREG?` + `AT+CREG?` + `AT+GTRAT?`。
- 解析 LTE 服务小区（RAT/MCC/MNC/TAC/CellID/EARFCN/PCI/Band/带宽/RSSNR/RXLEV/RSRP/RSRQ）和 LTE 邻区；
  TAC/CellID/EARFCN/PCI 按 16 进制解析；底部附带原始返回。

## AT 指令

- 发送任意 AT（超时可调）；常用快捷键；收藏 / 历史（保存在 `%AppData%\VoGTPlus\config.json`）。
- 模块 shell：`AT+SYSCMD=<命令>`（不要加引号；部分命令输出可能异步/不回显）。
- “探测指令支持”：逐条发送安全查询指令，结果写在下方文本框（当前会话）。

## 短信

- 导航栏“短信”页（需模块已连接）：
  - **刷新短信**：`AT+CNUM` / `AT+CPMS?` 读取本机号码与存储；`AT+CMGF=1` + `AT+CMGL="ALL"` 读取列表（中文按 UCS2 hex 解码），读完恢复 PDU 模式；
  - 列表显示 序号/状态/号码/时间/摘要（新短信在最上面），点选查看全文；未读数显示在信息栏。注意：读取会让模块把未读标记为已读；
  - **删除选中**：`AT+CMGD=<序号>`（有二次确认）；
  - **发送短信**：号码（可带开头 `+`）与内容（最多 70 字），PDU 模式（UCS2 单条），自动处理 CMGS 的 `>` 提示符与 Ctrl-Z；
  - 暂不支持长短信（>70 字）与短信后台弹窗通知；新短信通过“刷新短信”/自动刷新(10s) 显示。
- 发送依赖 SIM 的短信中心（CMCC 卡实测可发）；内置 eSIM 的 SMSC 可能不适用于国内短信。

## 串口

- 列出所有 COM 端口及类型（MI_00=DIAG、MI_02=AT、MI_05=ADB、MI_06=UAC2、其它），并列出模块 USB 接口。

## 日志

- 底部日志按来源标记（AT/DEV/NET/VOICE/SYS），支持筛选、清空、导出 txt（可勾选“导出时脱敏”）、自动滚动。
- “数据目录”按钮：打开 `%AppData%\VoGTPlus`。

## 驱动安装

- 全新电脑先运行 `VoGT+ Driver Installer.exe`（或工具箱“设备”页“安装驱动”按钮），UAC 点“是”。
- 安装：Qualcomm AT 串口驱动（MI_02/MI_03）、ADB（MI_05）、Baiwang NDIS（MI_04，仅私有/QMI 模式）。
- 详见 [DRIVER_INSTALL.md](DRIVER_INSTALL.md)。

## 自测（命令行）

```bat
"VoGT+ Toolbox.exe" --selftest C:\temp\selftest.txt
```

无界面连接 AT 口，输出设备信息 + 网络诊断 + AT 日志，便于快速验证。

## 注意

- 程序未签名，首次运行可能弹 SmartScreen。
- 当前 USB 模式若是 30（大疆私有），要切到 31 才是标准 ECM；切换会重新枚举 USB。
- 读取模块 `/dev/mtd` 原始设备曾导致模块挂起，救砖/备份相关操作请谨慎。
