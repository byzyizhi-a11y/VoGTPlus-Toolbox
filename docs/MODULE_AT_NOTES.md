# 模块 / AT 备注（实测）

设备：DJI Cellular Dongle 2（IG831T），模组 Fibocom NL668T-GL，SoC Qualcomm MDM9607（9x07，MDM9207/9607 同系列）。
一个例子固件版本：`19906.5090.00.02.00.23`。以下行为来自在该模组上的实测。

## 接口 / 驱动

| 接口 | 兼容类 | 用途 | 我们的驱动 |
|---|---|---|---|
| MI_00 | ff/ff/ff | diag 等 | 未绑定（显示 “Baiwang” 黄叹号） |
| MI_01 | ff/00/00 | serial 其它接口 | 未绑定 |
| MI_02 | ff/00/00 | **AT（COM30 等）** | Qualcomm qcser “HS-USB AT Port 9003” |
| MI_03 | ff/00/00 | AT（第二口）/ 其它 | 同上（装驱动后为第二个 AT COM） |
| MI_04 | ff/ff/ff（私有模式） | QMI/RMNET 数据 | Baiwang NDIS “Baiwang Wireless Ethernet Adapter” |
| MI_05 | ff/42/01 | ADB | android_winusb “Android Composite ADB Interface” |
| MI_06/07 | 01/00/20 | UAC2 声卡（Source/Sink） | Windows 自带 usbaudio2 |

- USB 组合由 `AT+GTUSBMODE` 控制：**30 = 大疆私有**（有 NDIS 网卡，没有标准 ECM）；**31 = 标准 CDC-ECM**（保留 AT 口，用 GTRNDIS 拨号）。
  切换模式会导致 USB 重新枚举、COM 口可能消失/换号。
- 插拔/重枚举后，Windows 上 AT 口可能换 COM 号；工具按 `USB\VID_2CA3&PID_4009&MI_02` 自动找。

## AT 口唤醒

打开串口后先发 `ATI` 再发 `AT`，之后 AT 命令才稳定响应；工具连接时固定执行：

```
ATE0?  -> (仅用于关闭回显，会在 ATI/AT 之后)
ATI    -> ...
AT     -> OK   (若没有 OK 重试一次)
ATE0   -> OK
```

## 支持的常用命令（实测）

- 设备/信息：`ATI`、`AT+CGMR`、`AT+CGSN`、`AT+CCID` / `AT+QCCID` / `AT+ICCID`、`AT+CPIN?`
- 网络：`AT+CSQ`、`AT+CREG?`、`AT+CGREG?`、`AT+CEREG?`、`AT+COPS?`、`AT+GTRAT?`（例：`+GTRAT: 3,3`）
- PDP/数据：`AT+CGDCONT?`、`AT+CGACT?`、`AT+CGPADDR`、`AT+CGACT=`、`AT+GTRNDIS`（`?` 返回 `+GTRNDIS: 0` 或 `+GTRNDIS: 1,1,"<ip>",...`）
- USB/ADB：`AT+GTUSBMODE?` / `=30` / `=31`、`AT+ADBEN?` / `=0` / `=1`
- SIM/双卡：`AT+GTSWITCHSIM?`、`AT+GTSWITCHSIM=0|1`、`AT+GTDUALSIM?`、`AT+GTDUALSIM`、`AT$QCSIMAPP?`、`AT$QCSIMSTAT?`
- 语音：`ATD<号码>;`、`ATA`、`ATH`、`AT+CLCC`；来电 `RING` / `+CLIP`
- 短信：`AT+CMGF?`、`AT+CPMS?`；默认 PDU 模式（`CMGF=0`），列/发短信前先 `AT+CMGF=1`；`AT+CLIP?`/`AT+COLP?`/`AT+CNMI?` 可读写
- 小区信息：`AT+GTCCINFO?`（见下）

## 不支持（返回 ERROR）

`AT+QENG="servingcell"`、`AT+QCSQ`、`AT+QCAINFO`、`AT+GTCAINFO?`、`AT+CIREG?`、`AT+QIMS?`。
→ 网络诊断不要用 Quectel 风格命令；IMS/VoLTE 注册状态没有 AT 接口。

## `AT+GTCCINFO?` 解析

示例（LTE）：

```
+GTCCINFO:
LTE service cell:
1,4,460,00,5791,71013C8,514,2,103,100,8,57,57,20
LTE neighbor cell:
2,4,,,,,514,157,,55,55,16
2,4,,,,,514,0,,52,52,16
2,4,,,,,8DB3,B3,,32,32,30
```

**服务小区（14 字段）**

```
IsServiceCell, rat, mcc, mnc, tac, cellid, earfcn, physicalcellId, band, bandwidth, rssnr_value, rxlev, rsrp, rsrq
```

**邻区（12 字段，无 band / rssnr）**

```
IsServiceCell, rat, mcc, mnc, tac, cellid, earfcn, physicalcellId, bandwidth, rxlev, rsrp, rsrq
```

实测解析规则（工具里使用）：

| 字段 | 规则 |
|---|---|
| `rat` | 1 GSM, 2 WCDMA, 3 TDSCDMA, 4 LTE, 5 eMTC, 6 NB-IoT, 7 CDMA, 8 EVDO |
| `tac` / `cellid` / `earfcn` / `physicalcellId` | 按 **16 进制** 解析（示例：`514` → 0x514 = 1300；`8DB3` → 0x8DB3 = 36275；`157` → 0x157 = 343；`B3` → 179） |
| `band` | 1xx → B(xx−100)：示例 `103` → B3 |
| `bandwidth` | 值 × 100 kHz：示例 `100` → 10 MHz |
| `rssnr_value` | 值 × 0.5 dB：示例 `8` → 4.0 dB |
| `rxlev` | LTE 下为 RSRP 索引（0..97） |
| `rsrp` | 0 = < -140 dBm；索引 idx → idx − 140 dBm（示例 `57` → -83 dBm） |
| `rsrq` | 0..34：-19.5 + 0.5 × idx dB（示例 `20` → -9.5 dB） |

> 规则来自 Fibocom NL668 AT 手册（+GTCCINFO 定义）+ 实机验证；不同固件版本可能略有差异。

## SIM 卡槽切换（实测）

```
AT+GTSWITCHSIM?   -> +GTSWITCHSIM: 0
AT+GTSWITCHSIM=0  -> OK   切换到物理 SIM（SUB1，用户自插卡）
AT+GTSWITCHSIM=1  -> OK   切换到内置 SIM（SUB2，模块自带）
AT+GTDUALSIM?     -> +GTDUALSIM: 0,"SUB1","No Service"   或   +GTDUALSIM: 0,"SUB2","L"
AT+GTDUALSIM      -> 列出全部可用 SIM（单卡模式只返回一行）
AT$QCSIMAPP?      -> $QCSIMAPP: 0,"SUB1","No Service"
AT$QCSIMSTAT?     -> $QCSIMSTAT: 0,SIM Init Completed / SIM ERROR
```

- 切换后模组重新搜网/注册，短暂断网。
- 切到物理卡（0）后，如果读不到卡，`AT+CPIN?` / `AT+CCID` 返回 `ERROR`、`$QCSIMSTAT?` 为
  `SIM ERROR`：确认卡插好，可能需要拔插模块（断电重插）或重插卡后再切一次。
- 内置卡（1）一般几秒内就绪。
- 工具会在切换后轮询 `AT+CPIN?`，READY 后刷新 SIM 页与设备信息。

## 其它注意

- `AT+CFUN=1,1` 会复位 modem，并导致 AP 重启（模块的 `restart_level` 为 SYSTEM）——USB 会重枚举，工具会自动重连。
- 短信默认是 PDU 模式；`AT+CMGL="REC UNREAD"` 在 PDU 模式下会报错，需先 `AT+CMGF=1`。
- 不要在模块上直接读 `/dev/mtd` 字符设备（曾导致模块挂起，需要拔插恢复）；备份/救砖请用安全方式（如 `/dev/mtdblockN` + 限长读取，并自行评估风险）。
- 以上命令/字段可能随固件版本变化；以实测为准。
