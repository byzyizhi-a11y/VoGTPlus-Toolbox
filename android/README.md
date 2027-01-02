# VoGT+ classic — Android 4.0+ 版（v1.1.0）

旧版 UI（Java + 原生 Views，单页滚动），**Android 4.0+（API 14）** 可用。手机通过 OTG 直接驱动 **DJI Cellular Dongle 2 / Fibocom NL668T-GL**（USB `VID_2CA3 PID_4009`），不需要 root，也不需要内核 `cdc_ether`（ECM 由 App 在用户态实现）。

> 新设备（Android 5.0+）推荐使用 **[VoGT+ CE](../android-modern/README.md)**（现代 UI，Compose Material 3）。
> classic 与 CE **同包名 `com.vogtplus.toolbox`、同签名**，不能同时安装；Android 4.x 只能用 classic。

![VoGT+ classic](../assets/screenshots/android_main.png)

## 功能

| 功能 | 说明 |
|---|---|
| 连接 / 设备信息 | USB Host API 打开 AT 接口（MI_02/MI_03），`ATI → AT → ATE0` 唤醒；显示 USB 模式、卡槽、SIM、信号、注册、运营商、GTRNDIS、ADB |
| AT 终端 | 发送任意 AT 命令 |
| USB 模式 | 一键切 30（私有/QMI）或 31（CDC-ECM），自动等待重新枚举并重连 |
| SIM 卡槽 | 切到物理 SIM（`AT+GTSWITCHSIM=0`）/ 内置 SIM（`=1`），轮询 `AT+CPIN?` 至 READY 并刷新 |
| 网络诊断 | 解析 `AT+GTCCINFO?` 的 LTE 服务小区/邻区（TAC/CellID/EARFCN/PCI/Band/带宽/RSRP/RSRQ 等） |
| 拨号 | APN + `CGDCONT` / `CGACT` / `GTRNDIS=1,1` |
| ECM 上网 | 用户态 CDC-ECM：comm/data 接口 + `SET_INTERFACE`（alt 1）+ 用户态 DHCP/ARP + `VpnService` TUN 转发（IPv4） |
| **短信（v1.1.0 新增）** | 列表（序号/状态/号码/时间/内容）、刷新、删除、发送（PDU/UCS2，单条最多 70 字）；中文自动解码 |
| 热点 | 开启/关闭 Wi-Fi 热点（4.x 反射；Android 5.0+ 打开系统热点设置） |
| 关于 | 应用图标、开发者头像/信息（iC1aude / @byzyizhi-a11y）、GitHub 链接、版本与许可声明 |

## 短信说明

- 读取：`AT+CNUM` / `AT+CPMS?` 取本机号码与存储，`AT+CMGF=1` + `AT+CMGL="ALL"` 读取列表，读完恢复 PDU 模式；中文 UCS2 hex 自动解码。
- 发送：`AT+CMGF=0` + `AT+CMGS=<len>`，收到 `>` 后发送 PDU + Ctrl-Z；UCS2 单条，内容最多 70 字（不支持长短信拼接）。
- 删除：`AT+CMGD=<index>`。
- **读取会让模块把未读标记为已读**（模块行为）；新短信用“刷新短信”显示，无后台弹窗通知。
- 发送依赖 SIM 的短信中心；作者实测 **CMCC 实体卡** 可正常发送/接收，内置 eSIM 的 SMSC 为境外号码，发送不保证可用。

## 安装与使用

1. Releases 下载 `VoGTPlus-classic-v1.1.0.apk` 并安装（允许“未知来源”）。
2. 用 **OTG** 把模块接到设备 → 打开 App →「连接模块」→ 允许 USB 设备访问。
3. 若当前不是 ECM 模式：点「ECM 模式 31」，等自动重枚举后重连（可能需再允许一次 USB 权限）。
4. 上网页：填 APN →「开始 ECM 上网」→ 首次弹 VPN 授权，点确定。
5. 短信：向下滚动到“短信”区 →「刷新短信」；填号码/内容 →「发送短信」；删除先填序号再点「删除选中」。
6. 热点：**Android 4.x** 可直接一键开关；**Android 5.0+** 会打开系统热点设置（系统限制）；**Android 12+** 在系统热点设置里打开「允许客户端使用 VPN」后，热点客户端可共享本 App 的 VPN/ECM 联网。

## Android 4.0+（API 14）兼容性要点

- 只使用 API 12 的 USB Host API 与 API 14 的 `VpnService`。
- `UsbInterface.getAlternateSetting()` 与 `UsbDeviceConnection.setInterface()` 在 API 21 才公开；因此用 `UsbDeviceConnection.controlTransfer()`（API 12）发送标准 `SET_INTERFACE`（`wValue=1`）切换 ECM 数据接口到 alt 1。
- `VpnService.Builder.setBlocking()`、通知渠道（API 26）等新 API 均做了版本判断 / 独立类。
- Java 源码按 Java 8 编译，经 d8 生成 dex（minSdk 14）。

## 已知限制

- 用户态 ECM **仅 IPv4**；占用一个 `VpnService`（同时只能有一个 VPN）；需要 **USB Host（OTG）**；模块只支持 USB 模式 30/31（无 RNDIS）。
- 若手机内核已经绑定 `cdc_ether`，ECM 接口会被内核占用，本 App 无法 claim。
- Android 4.x 的热点反射在部分厂商 ROM 上可能被限制；App 会自动改为打开系统设置。
- SMS 暂不支持长短信（>70 字）与后台通知；建议使用实体 SIM 卡发送。
- 验证状态：v1.0 的 UI/连接/日志在 Android 13 / Android 9 上验证过；**v1.1.0 新增的短信区为编译通过 + 共用 SmsUtil 通过桌面 JVM 单测（PDU 编码/CMGL 解析），尚未在 Android 实机验证**。

## 构建

需要 JDK 17 + Android SDK（`platforms;android-34`、`build-tools;34.0.0`）：

```powershell
powershell -ExecutionPolicy Bypass -File android\build.ps1
```

输出：`android\dist\VoGTPlus-classic-v1.1.0.apk`。

短信编解码单元测试（桌面 JVM）：
```powershell
javac -d build\test android\src\com\vogtplus\toolbox\SmsMsg.java android\src\com\vogtplus\toolbox\SmsUtil.java android\test\SmsUtilTest.java
java -cp build\test SmsUtilTest
```

## 源码结构

```
android/
├─ AndroidManifest.xml            # minSdk 14 / targetSdk 28，versionCode 2 / 1.1.0
├─ res/                           # 布局（含短信区）、字符串、USB 过滤器、图标
├─ src/com/vogtplus/toolbox/
│  ├─ MainActivity.java           # 界面与 AT/SMS 操作
│  ├─ AtUsb.java                  # USB Host API 上的 AT 收发（含 CMGS 提示符）
│  ├─ SmsUtil.java / SmsMsg.java  # 短信 PDU 编码、CMGL 解析、UCS2 解码
│  ├─ EcmVpnService.java          # 用户态 CDC-ECM + DHCP/ARP + VpnService
│  ├─ FrameUtil.java              # 以太网/ARP/IPv4/UDP/DHCP 帧工具
│  ├─ HotspotHelper.java          # 热点反射/打开设置
│  ├─ Notif26.java / AppLog.java
├─ test/  (FrameTest.java, SmsUtilTest.java)
└─ build.ps1
```

