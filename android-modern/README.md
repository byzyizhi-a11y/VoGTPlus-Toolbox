# VoGT+ CE — Android 5.0+ 现代 UI 版（v2.1.0）

**Android 5.0+（API 21）** 的现代界面版本：**Kotlin + Jetpack Compose + Material 3**。
与旧版 **[VoGT+ classic](../android/README.md)**（Android 4.0+，Java/Views）**同包名 `com.vogtplus.toolbox`、同签名**；
Android 5.0+ 上安装 CE 会自动升级 classic，Android 4.x 继续用 classic。两者不能同时安装。

## 特点

- **底部导航（7 项）**：设备 / 上网 / **短信** / 诊断 / AT / 日志 / 关于；卡片式布局、状态胶囊、深色/浅色跟随系统，Android 12+ 自动启用 Material You 动态取色。
- **设备**：USB 授权与连接、IMEI / ICCID / 运营商 / 注册 / SIM / 信号、SIM 卡槽切换（物理/内置）、USB 模式 30/31、ADB、重启（二次确认）。
- **上网**：APN 拨号（`CGDCONT` / `CGACT` / `GTRNDIS`）、ECM 状态卡（用户态 CDC-ECM + `VpnService`）、热点入口。
- **短信（v2.1.0 新增）**：消息卡片列表（未读 ● / 状态 / 号码 / 时间 / 内容，点击展开）、刷新、自动刷新(10s)、回复、删除、发送（PDU / UCS2 单条，最多 70 字）。
- **诊断**：`AT+GTCCINFO?` 结构化展示：RSRP / RSRQ / RSSNR / 带宽指标块、TAC / CellID / EARFCN / PCI、邻区、CSQ/COPS/CEREG 与原始返回。
- **AT**：快捷指令横向列表、等宽输出区、输入发送。
- **日志**：时间戳日志实时滚动、清空。
- **关于**：应用图标、开发者头像/信息（iC1aude / @byzyizhi-a11y）、GitHub 主页/仓库/Releases/Issues、版本与许可声明。
- 复用 classic 的 `AtUsb`、`FrameUtil`、`EcmVpnService`、`HotspotHelper`、`AppLog`（Java）与 `SmsUtil` / `SmsMsg`（Java）；ECM 在 API 21+ 优先使用 `UsbDeviceConnection.setInterface()`，失败再回退到原始 `SET_INTERFACE` 控制传输。

## 短信说明

- 读取：`AT+CNUM` / `AT+CPMS?` 取本机号码与存储，`AT+CMGF=1` + `AT+CMGL="ALL"` 读取列表（中文 UCS2 hex 自动解码），读完恢复 PDU 模式。
- 发送：`AT+CMGF=0` + `AT+CMGS=<len>`，收到 `>` 后发送 PDU + Ctrl-Z；UCS2 单条，内容最多 70 字（不支持长短信拼接）。
- 删除：`AT+CMGD=<index>`。
- **读取会让模块把未读标记为已读**（模块行为）；新短信用“刷新”/自动刷新显示，无后台弹窗通知。
- 发送依赖 SIM 的短信中心；作者实测 **CMCC 实体卡** 可正常发送/接收，内置 eSIM 的 SMSC 为境外号码，发送不保证可用。

## 构建

需要 **JDK 17** 和 **Android SDK**（`platforms;android-34`、`build-tools;34.0.0`）。Gradle 8.7（wrapper 已带，`distributionUrl` 指向腾讯镜像并带 SHA-256 校验）。

```powershell
powershell -ExecutionPolicy Bypass -File android-modern\build.ps1
# 或者：
cd android-modern
.\gradlew.bat :app:assembleRelease
```

输出：`android-modern\dist\VoGTPlus-CE-v2.1.0.apk`（`build.ps1` 会自动复制）。

- 签名：`../android/vogtplus.keystore`（仓库自带，密码在 `app/build.gradle.kts`），与 classic 相同；缺失时会退回 debug 签名（无法覆盖旧版）。
- `local.properties` 不入库；请设置 `ANDROID_HOME` 或自建 `local.properties`。
- 依赖：Compose BOM 2024.09.03、Kotlin 2.0.21、AGP 8.5.2、activity-compose 1.9.2、lifecycle-viewmodel-compose 2.8.6、core-ktx 1.13.1。
- `minSdk 21` / `targetSdk 28` / `compileSdk 34`；版本号 2.1.0（versionCode 3）。

## 说明 / 限制

- 最低 **Android 5.0（API 21）**；Android 9 平板支持。Android 4.x 请用 classic。
- 热点：Android 5.0+ 无法由第三方 App 直接开关热点（App 会提示并打开系统热点设置）；热点客户端走本 App 的 VPN 需要 **Android 12+** 系统热点设置里的“允许客户端使用 VPN”。Android 9 的热点客户端默认走平板自身网络。
- 用户态 ECM 仅 IPv4、占用一个 VPN、需要 OTG；模块需处于 USB 模式 31；手机内核若绑定 `cdc_ether` 会占用 ECM 接口。
- SMS 暂不支持长短信（>70 字）与后台通知；读取会把未读置为已读。
- 验证状态：v2.0 UI 已在 Android 13 实机验证（启动/导航/卡片/无模块状态）；**v2.1.0 新增短信页为编译通过 + SmsUtil 桌面 JVM 单测（PDU 编码/CMGL 解析），短信页 UI 尚未在实机验证**。

## 源码结构

```
android-modern/
├─ settings.gradle.kts / build.gradle.kts / gradle.properties
├─ gradlew / gradlew.bat / gradle/wrapper/*
├─ build.ps1
└─ app/
   ├─ build.gradle.kts
   └─ src/main/
      ├─ AndroidManifest.xml
      ├─ res/                      # 图标、主题、USB 设备过滤器（label = VoGT+ CE）
      └─ java/com/vogtplus/toolbox/
         ├─ MainActivity.kt        # Compose 入口 + VPN 授权
         ├─ ToolboxViewModel.kt    # 状态与 AT/ECM/热点/SMS 操作
         ├─ Models.kt              # DeviceInfo / CellInfo / GTCCINFO 解析
         ├─ SmsUtil.java / SmsMsg.java   # 短信 PDU/CMGL/UCS2（与 classic 共用）
         ├─ AtUsb.java / FrameUtil.java / EcmVpnService.java ...
         └─ ui/
            ├─ Theme.kt            # Material 3 主题（深/浅色、动态色）
            ├─ Components.kt       # 卡片 / 指标块 / 状态胶囊等
            ├─ AppScaffold.kt      # 顶部状态条 + 底部导航（6 项）
            └─ Screens.kt          # 设备 / 上网 / 短信 / 诊断 / AT / 日志
```

