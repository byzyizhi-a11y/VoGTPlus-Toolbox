# VoGT+ Toolbox for Android

**Android 4.0+（API 14）** 版：手机通过 OTG 直接驱动 **DJI Cellular Dongle 2 / Fibocom NL668T-GL**（USB `VID_2CA3 PID_4009`）。
不需要 root，也不需要手机内核带 `cdc_ether` 驱动 —— ECM 网卡由 App 在**用户态**实现，并通过 `VpnService` 提供网络。

![Android](../assets/screenshots/android_main.png)

## 功能

| 功能 | 说明 |
|---|---|
| 连接 / 设备信息 | USB Host API 打开 AT 接口（MI_02/MI_03），`ATI → AT → ATE0` 唤醒；显示 USB 模式、卡槽、SIM、信号、注册、运营商、GTRNDIS、ADB |
| AT 终端 | 发送任意 AT 命令（含 `AT+GTCCINFO?` 等） |
| USB 模式 | 一键切 30（私有/QMI）或 31（CDC-ECM），自动等待重新枚举并重连 |
| SIM 卡槽 | 切到物理 SIM（`AT+GTSWITCHSIM=0`）/ 内置 SIM（`=1`），轮询 `AT+CPIN?` 至 READY & 自动刷新 |
| 网络诊断 | 解析 `AT+GTCCINFO?` 的 LTE 服务小区/邻区（TAC/CellID/EARFCN/PCI/Band/带宽/RSRP/RSRQ 等），附 CSQ/COPS/CEREG/CREG/GTRAT |
| 拨号 | APN + `CGDCONT` / `CGACT` / `GTRNDIS=1,1`，断开 `GTRNDIS=1,0` |
| **ECM 上网** | 用户态 CDC-ECM：comm/data 接口 + 原始 `SET_INTERFACE`（alt 1）+ 用户态 DHCP/ARP + `VpnService` TUN 转发（IPv4） |
| **热点** | 开启/关闭 Wi-Fi 热点（4.x 反射方式；Android 5.0+ 打开系统热点设置），并提供“热点设置”入口 |
| 日志 | 界面内实时日志；同时输出到 logcat（tag `VoGTPlus`） |

## 安装与使用

1. 在 Releases 下载 `VoGTPlus-Android-v1.0.0.apk` 并安装（设置里允许“未知来源”）。
2. 用 OTG 转接头把模块接到手机（先拔掉手机与电脑之间的 USB 线）。
3. 打开 App →「连接模块」→ 允许 USB 设备访问。
4. 如果当前不是 ECM 模式：点「ECM 模式 31」，等待自动重新枚举/重连（可能还要再点一次“允许”）。
5. 填好 APN（默认 `cmnet`，移动/联通/电信按卡填写）→ 点「开始 ECM 上网」→ 首次会弹出 VPN 授权，点确定。
6. 日志出现 `DHCP: IP=...`、`ARP: 网关 MAC=...`、`ECM: 已连接 ...` 后，手机即可通过模块上网。
7. 热点：
   - **Android 4.x**：点「开启热点」/「关闭热点」直接通过 `WifiManager.setWifiApEnabled`（反射）控制。
   - **Android 5.0+**：系统限制第三方 App 直接开关热点，App 会弹出提示并打开系统热点设置，请手动打开/关闭。
   - **Android 12+**：系统热点设置里有「允许客户端使用 VPN」；打开后热点客户端可以使用本 App 的 VPN（ECM）连接。更老的 Android 上，热点客户端默认走手机自身网络，不会走 VPN。

## Android 4.0+（API 14）兼容性要点

- 只使用 API 12 的 USB Host API 与 API 14 的 `VpnService`。
- `UsbInterface.getAlternateSetting()` 和 `UsbDeviceConnection.setInterface()` **在 API 21 才公开**；因此 App 用 `UsbDeviceConnection.controlTransfer()`（API 12）发送标准 `SET_INTERFACE`（`wValue=1`）把 ECM 数据接口切到 alt 1，不依赖这两个新 API。
- `VpnService.Builder.setBlocking()`、通知渠道（API 26）等新 API 都做了版本判断 / 独立类，Android 4.x 不会加载。
- 首次请求 USB 权限、切换 USB 模式导致重新枚举后权限可能失效，App 会再次请求。
- Java 源码按 Java 8 编译，经 d8 生成 dex（minSdk 14）。

## 已知限制

- 用户态 ECM **仅 IPv4**；不处理 IPv6（IPv6 会被忽略）。
- 使用一个 `VpnService`，同一时间只能有一个 VPN 生效。
- 手机必须支持 **USB Host（OTG）**；模块功耗较高，建议用带供电的 OTG 线/集线器。
- 模块只支持 USB 模式 30 / 31（实测 `AT+GTUSBMODE=?` → `(30-31)`），**没有 RNDIS 模式**。
- 若手机内核已经绑定 `cdc_ether` 驱动，ECM 接口会被内核占用，本 App 无法 claim（此时可直接用内核网卡；或者换一台没有该驱动的机器测试）。
- Android 4.x 的热点反射在部分厂商 ROM 上可能被限制；App 会自动改为打开系统设置。
- **验证状态**：已在 Android 13（TrebleDroid vanilla，API 33）实机验证安装、启动、界面与连接/日志路径；**AT/ECM 上网与热点反射尚未在插入模块的实机上验证**，Android 4.x 实机也尚未测试。欢迎反馈 logcat（tag `VoGTPlus`）。

## 构建

需要：
- JDK 17（推荐；JDK 25 编译出的 class 会让 build-tools 34 的 d8 报 NPE）
- Android SDK：`platforms;android-34`、`build-tools;34.0.0`

```powershell
# SDK 默认找 C:\Android\Sdk 或 %LOCALAPPDATA%\Android\Sdk；JDK 默认找 C:\Android\jdk17
powershell -ExecutionPolicy Bypass -File android\build.ps1
```

脚本用 `aapt2` 编译/链接资源、`javac` 编译、`d8` 生成 dex、`zipalign` 对齐、`apksigner`（v1+v2，minSdk 14）签名。
首次构建会用 `keytool` 生成 `android\vogtplus.keystore`（未纳入 git；不要丢失，否则后续版本无法覆盖安装）。

输出：`android\dist\VoGTPlus-Android-v1.0.0.apk`

### 帧工具自测（桌面 JVM，不需要手机）

```powershell
# 用 JDK 17 的 javac/java
javac -d build\test android\src\com\vogtplus\toolbox\FrameUtil.java android\test\FrameTest.java
java -cp build\test FrameTest
```

覆盖 ARP 构造/解析、IP/UDP 校验和、DHCP 请求构造、DHCP 应答解析（IP/掩码/网关/DNS/租期）。

## 源码结构

```
android/
├─ AndroidManifest.xml            # minSdk 14 / targetSdk 28
├─ res/                           # 布局、字符串、USB 设备过滤器、图标
├─ src/com/vogtplus/toolbox/
│  ├─ MainActivity.java           # 界面与 AT 操作
│  ├─ AtUsb.java                  # USB Host API 上的 AT 收发
│  ├─ EcmVpnService.java          # 用户态 CDC-ECM + DHCP/ARP + VpnService
│  ├─ FrameUtil.java              # 以太网/ARP/IPv4/UDP/DHCP 帧工具
│  ├─ HotspotHelper.java          # 热点反射/打开设置
│  ├─ Notif26.java                # Android 8+ 通知渠道
│  └─ AppLog.java                 # 日志（界面 + logcat）
├─ test/FrameTest.java            # 帧工具 JVM 单元自测
└─ build.ps1                      # 一键构建 APK
```
