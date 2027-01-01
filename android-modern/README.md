# VoGT+ Toolbox — Android 现代 UI 版（v2.0.0）

Android 5.0+（API 21）的现代界面版本：**Kotlin + Jetpack Compose + Material 3**。
与旧版（[`android/`](../android/README.md)，Android 4.0+，Java/Views）**同包名 `com.vogtplus.toolbox`、同签名**；
Android 5.0+ 上安装 v2 会自动升级旧版，Android 4.x 用户继续用 v1。

## 特点

- **底部导航**：设备 / 上网 / 诊断 / AT / 日志；卡片式布局、状态胶囊、深色/浅色跟随系统，Android 12+ 自动启用 Material You 动态取色。
- **设备**：USB 授权与连接、IMEI / ICCID / 运营商 / 注册 / SIM / 信号、SIM 卡槽切换（物理/内置）、USB 模式 30/31、ADB、重启（二次确认）、连接状态胶囊。
- **上网**：APN 拨号（`CGDCONT` / `CGACT` / `GTRNDIS`）、ECM 状态卡（用户态 CDC-ECM + `VpnService`）、热点入口。
- **诊断**：`AT+GTCCINFO?` 结构化展示：RSRP / RSRQ / RSSNR / 带宽指标块、TAC / CellID / EARFCN / PCI、邻区、CSQ/COPS/CEREG 与原始返回。
- **AT**：快捷指令横向列表、等宽输出区、输入发送。
- **日志**：时间戳日志实时滚动、清空。
- 复用 v1 的 `AtUsb`、`FrameUtil`、`EcmVpnService`、`HotspotHelper`、`AppLog`（Java）；ECM 在 API 21+ 优先使用 `UsbDeviceConnection.setInterface()`，失败再回退到原始 `SET_INTERFACE` 控制传输。

## 构建

需要 **JDK 17** 和 **Android SDK**（`platforms;android-34`、`build-tools;34.0.0`）。Gradle 8.7（wrapper 已带，`distributionUrl` 指向腾讯镜像并带 SHA-256 校验）。

```powershell
powershell -ExecutionPolicy Bypass -File android-modern\build.ps1
# 或者：
cd android-modern
.\gradlew.bat :app:assembleRelease
```

输出：`android-modern\dist\VoGTPlus-Android-v2.0.0.apk`（`build.ps1` 会自动复制）。

- 签名：`../android/vogtplus.keystore`（仓库自带，密码在 `app/build.gradle.kts`），与 v1 相同；缺失时会退回 debug 签名（那样无法覆盖旧版）。
- `local.properties` 不入库；请设置 `ANDROID_HOME` 或自建 `local.properties`（`sdk.dir=...`）。
- 依赖：Compose BOM 2024.09.03、Kotlin 2.0.21、AGP 8.5.2、activity-compose 1.9.2、lifecycle-viewmodel-compose 2.8.6、core-ktx 1.13.1。
- `minSdk 21` / `targetSdk 28` / `compileSdk 34`；版本号 2.0.0（versionCode 2）。

## 说明 / 限制

- 最低 **Android 5.0（API 21）**；Android 9 平板支持。Android 4.x 请用旧版 `android/`。
- 热点：Android 5.0+ 无法由第三方 App 直接开关热点（App 会提示并打开系统热点设置）；热点客户端走本 App 的 VPN 需要 **Android 12+** 系统热点设置里的“允许客户端使用 VPN”。Android 9 的热点客户端默认走平板自身网络。
- 用户态 ECM 仅 IPv4、占用一个 VPN、需要 OTG；模块需处于 USB 模式 31。
- 如果手机内核绑定了 `cdc_ether`，会占用 ECM 接口，本 App 无法 claim。
- 验证状态：Gradle 构建通过、APK 签名与 v1 证书一致；UI 需在实机（Android 9 平板 / Android 13 手机）上确认。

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
      ├─ res/                      # 图标、主题、USB 设备过滤器
      └─ java/com/vogtplus/toolbox/
         ├─ MainActivity.kt        # Compose 入口 + VPN 授权
         ├─ ToolboxViewModel.kt    # 状态与 AT/ECM/热点操作
         ├─ Models.kt              # DeviceInfo / CellInfo / GTCCINFO 解析
         ├─ AtUsb.java / FrameUtil.java / EcmVpnService.java ...
         └─ ui/
            ├─ Theme.kt            # Material 3 主题（深/浅色、动态色）
            ├─ Components.kt       # 卡片 / 指标块 / 状态胶囊等
            ├─ AppScaffold.kt      # 顶部状态条 + 底部导航
            └─ Screens.kt          # 设备 / 上网 / 诊断 / AT / 日志
```
