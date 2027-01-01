# 驱动安装程序（VoGT+ Driver Installer）

## 为什么需要它

本模块（DJI Cellular Dongle 2 / Fibocom NL668T-GL，USB `VID_2CA3 PID_4009`）的 AT 口是
`USB\VID_2CA3&PID_4009&MI_02`。Windows 上能用的 AT 串口驱动是 Qualcomm 的
`qcser.inf` / `qcusbser.sys`（设备名 “Qualcomm HS-USB AT Port 9003”），但**该 INF 里没有
`VID_2CA3&PID_4009` 的硬件 ID**（它只列了大量 `VID_05C6` 和其他厂商的 VID/PID）。
因此全新 Windows 插上模块后，AT 口不会自动装驱动 → 工具箱找不到 COM 口，什么 AT 功能都用不了。

安装程序采用与“设备管理器 → 更新驱动程序 → 从列表中选择驱动”等价的 SetupAPI 强制安装
（`SetupDiSetSelectedDriver` + `DIF_INSTALLDEVICE`，失败时回退 `DiInstallDevice`），
把已签名的驱动包绑定到本模块的接口上。

## 它会安装什么

| 接口 | 驱动（来源） | 装好后的设备 | 说明 |
|---|---|---|---|
| MI_02 | Qualcomm `qcser.inf` + `qcusbser.sys`（2023-08-24，2.1.5.2） | Qualcomm HS-USB AT Port 9003 (COMx) | 主 AT 口（工具箱默认连它） |
| MI_03 | 同上 | Qualcomm HS-USB AT Port 9003 (COMx) | 第二 AT 口（部分 USB 模式下也有） |
| MI_05 | `android_winusb.inf`（WinUSB，vivo 签名的通用 ADB 类） | Android Composite ADB Interface | ADB 调试/文件 |
| MI_04 | Baiwang `qcwwan.inf` + `qcwwan.cat` + `qcusbwwan.sys` + `qcfilter.inf`/`.sys` | Baiwang Wireless Ethernet Adapter | 只在 MI_04 是私有/QMI 接口（compatible ID 含 `Class_ff&SubClass_ff`）时安装；ECM 模式自动跳过 |

> 未安装：MI_00 / MI_01（diag 等接口，设备管理器里会显示 “Baiwang” 黄叹号，不影响 AT/ADB/上网）。
> 未包含：32 位驱动（仅 amd64）。

## 使用

1. 插入模块。
2. 运行 `VoGT+ Driver Installer.exe`（需管理员，UAC 点“是”）。
3. 看日志/提示：`AT / MI_02`、`AT2 / MI_03`、`ADB / MI_05`、`NDIS / MI_04`。
4. 如果设备没立即生效：拔插模块或重启电脑后再运行一次。
5. 检查：“设备管理器 → 端口”里有 `Qualcomm HS-USB AT Port 9003 (COMx)`。

命令行参数：

| 参数 | 作用 |
|---|---|
| `/silent` | 无窗口静默运行（返回码 0 成功，30 有失败） |
| `/reinstall` | 已装好也强制重装（修复） |
| `/log:<file>` | 指定日志文件 |

- 驱动文件会释放到：`%ProgramData%\VoGTPlus\driver\`
- 日志：`%ProgramData%\VoGTPlus\driver_install.log`
- 工具箱“设备”页的 **安装驱动 (AT/ADB/网卡)** 按钮会以 UAC 方式启动它（两个 exe 需在同一目录）。

## 实机验证记录（作者环境）

- USB 模式 30：MI_02 已是 AT（COM30，跳过），MI_03 新装为 AT（COM31），MI_04 装成
  Baiwang Wireless Ethernet Adapter（网络连接里显示“蜂窝网络”，拿到 IPv4/IPv6，可上网），
  ADB 已是 vivo android_winusb（跳过）。COM30 / COM31 均能用 AT/ATI 正常响应。
- 非管理员运行时导入步骤可能显示成功，但强制安装返回 0x5（拒绝访问）——所以必须管理员。

## 构建（需要驱动文件）

驱动文件**不提交到仓库**（第三方版权，见 `NOTICE.md`）。在已装好模块驱动的 Windows 电脑上：

```powershell
powershell -ExecutionPolicy Bypass -File scripts\extract-drivers.ps1
# Optional, if the Baiwang package is not at the default path:
#   -BaiwangPackageDir "D:\Baiwang_Windows_USB_Driver(Q)_NDIS\DriverInstaller\windows10"
powershell -ExecutionPolicy Bypass -File scripts\build.ps1
```

`extract-drivers.ps1` 会从本机 `%WINDIR%\System32\DriverStore\FileRepository` 自动选择最新版本的：

- `qcser.inf_*`（Qualcomm 串口，含 `serial\amd64\qcusbser.sys`）
- `android_winusb.inf_*`（含通用 `USB\Class_FF&SubClass_42&Prot_01` 条目，含 `amd64\*.dll`）
- Baiwang 包（默认 `C:\Baiwang_Windows_USB_Driver(Q)_NDIS\DriverInstaller\windows10`，或从 DriverStore 中
  含 `VID_2CA3&PID_4006` 的 `qcwwan.inf_*` / `qcfilter.inf_*` 取）

然后 `build.ps1` 用 `csc.exe` 把源码 + 驱动作为资源编译成单个 `dist\VoGT+ Driver Installer.exe`
（约 4.3 MB，自解压到 `%ProgramData%\VoGTPlus\driver`）。

## 法律提醒

这些驱动包（Qualcomm / BAIWANG / vivo）属于各自厂商，仓库不包含它们；
Releases 中的已构建安装程序包含这些驱动，仅供适配该硬件的个人使用，商用/再分发请自行确认并遵守厂商许可。
