package com.vogtplus.toolbox

import android.app.Application
import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.IntentFilter
import android.hardware.usb.UsbDevice
import android.hardware.usb.UsbManager
import android.os.Handler
import android.os.Looper
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import androidx.lifecycle.AndroidViewModel
import java.util.Locale
import java.util.concurrent.Executors

class ToolboxViewModel(application: Application) : AndroidViewModel(application) {
    private val app = application
    private val usb = application.getSystemService(Context.USB_SERVICE) as UsbManager
    private val exec = Executors.newSingleThreadExecutor()
    private val ui = Handler(Looper.getMainLooper())

    @Volatile
    private var at: AtUsb? = null

    @Volatile
    private var device: UsbDevice? = null

    private var reconnectTries = 0
    private val reconnectRunnable = Runnable { reconnectStep() }

    var connected by mutableStateOf(false)
        private set
    var status by mutableStateOf("未连接")
        private set
    var usbPresent by mutableStateOf(false)
        private set
    var devInfo by mutableStateOf(DeviceInfo())
        private set
    var diag by mutableStateOf<DiagUi?>(null)
        private set
    var ecmState by mutableStateOf("未启动")
        private set
    var atOutput by mutableStateOf("")
        private set
    var message by mutableStateOf<String?>(null)
    var apn by mutableStateOf("cmnet")
    var sms by mutableStateOf<List<SmsMsg>>(emptyList())
        private set
    var smsInfo by mutableStateOf("")
        private set
    var smsTo by mutableStateOf("")
    var smsBody by mutableStateOf("")
    var smsAuto by mutableStateOf(false)
    val logs = mutableStateListOf<String>()

    private val receiver = object : BroadcastReceiver() {
        override fun onReceive(context: Context, intent: Intent) {
            when (intent.action) {
                ACTION_USB_PERM -> {
                    val granted = intent.getBooleanExtra(UsbManager.EXTRA_PERMISSION_GRANTED, false)
                    logLine("USB 权限: " + if (granted) "已授予" else "被拒绝")
                    if (granted) connectNow() else refreshPresence()
                }
                UsbManager.ACTION_USB_DEVICE_ATTACHED -> {
                    logLine("检测到 USB 设备插入")
                    refreshPresence()
                }
                UsbManager.ACTION_USB_DEVICE_DETACHED -> {
                    logLine("USB 设备已拔出")
                    closeModule()
                }
                EcmVpnService.ACTION_STATE -> {
                    ecmState = intent.getStringExtra("state") ?: ""
                }
            }
        }
    }

    init {
        AppLog.setSink { line ->
            ui.post {
                logs.add(line)
                if (logs.size > 600) logs.removeAt(0)
            }
        }
        val f = IntentFilter().apply {
            addAction(ACTION_USB_PERM)
            addAction(UsbManager.ACTION_USB_DEVICE_ATTACHED)
            addAction(UsbManager.ACTION_USB_DEVICE_DETACHED)
            addAction(EcmVpnService.ACTION_STATE)
        }
        app.registerReceiver(receiver, f)
        refreshPresence()
    }

    override fun onCleared() {
        AppLog.setSink(null)
        try {
            app.unregisterReceiver(receiver)
        } catch (_: Throwable) {
        }
        ui.removeCallbacks(reconnectRunnable)
        val a = at
        at = null
        a?.close()
        exec.shutdownNow()
        super.onCleared()
    }

    // ------------------------------------------------------------ helpers
    private fun runBg(block: () -> Unit) {
        try {
            exec.execute {
                try {
                    block()
                } catch (t: Throwable) {
                    logLine("任务错误: $t")
                }
            }
        } catch (t: Throwable) {
            logLine("提交任务失败: $t")
        }
    }

    private fun logLine(msg: String) {
        AppLog.d(msg)
    }

    fun toast(msg: String) {
        if (Looper.myLooper() == Looper.getMainLooper()) message = msg else ui.post { message = msg }
    }

    fun consumeMessage() {
        message = null
    }

    fun clearLogs() {
        logs.clear()
    }

    fun clearAtOutput() {
        atOutput = ""
    }

    // ------------------------------------------------------------ USB
    fun refreshPresence() {
        val d = AtUsb.findDevice(usb)
        device = d
        usbPresent = d != null
        if (!connected) {
            status = when {
                d == null -> "未发现模块（VID_2CA3 PID_4009）"
                !usb.hasPermission(d) -> "发现模块：需要 USB 授权"
                else -> "发现模块：点“连接”"
            }
        }
    }

    fun connect() {
        val d = AtUsb.findDevice(usb)
        if (d == null) {
            refreshPresence()
            toast("未发现模块（VID_2CA3 PID_4009）")
            return
        }
        device = d
        if (!usb.hasPermission(d)) requestPermission(d) else connectNow()
    }

    private fun requestPermission(d: UsbDevice) {
        try {
            val pi = PendingIntent.getBroadcast(
                app, 0,
                Intent(ACTION_USB_PERM).setPackage(app.packageName),
                PendingIntent.FLAG_UPDATE_CURRENT
            )
            usb.requestPermission(d, pi)
            logLine("已请求 USB 设备权限（请在弹窗中允许）")
        } catch (t: Throwable) {
            logLine("请求 USB 权限失败: $t")
        }
    }

    private fun connectNow() {
        runBg {
            val d = device ?: AtUsb.findDevice(usb)
            if (d == null) {
                ui.post { refreshPresence() }
                return@runBg
            }
            val a = AtUsb()
            if (!a.open(usb, d)) {
                logLine("打开 AT 接口失败")
                ui.post {
                    connected = false
                    status = "打开 AT 接口失败"
                }
                return@runBg
            }
            val wk = a.wake()
            logLine("AT 唤醒: " + if (wk) "OK" else "未收到 OK")
            at = a
            ui.post {
                connected = true
                status = "已连接 AT"
            }
            readAllBlocking()
        }
    }

    fun disconnect() {
        closeModule()
    }

    private fun closeModule() {
        runBg {
            val a = at
            at = null
            a?.close()
            ui.post {
                connected = false
                refreshPresence()
            }
        }
    }

    fun refresh() {
        if (!connected) {
            refreshPresence()
        } else {
            runBg { readAllBlocking() }
        }
    }

    private fun readAllBlocking() {
        val a = at ?: return
        val ati = a.send("ATI", 1500)
        val mode = AtParse.rx(a.send("AT+GTUSBMODE?", 1000), "\\+GTUSBMODE:\\s*(\\d+)")
        val cpin = AtParse.rx(a.send("AT+CPIN?", 1000), "\\+CPIN:\\s*([^\\r\\n]+)")
        val slot = AtParse.rx(a.send("AT+GTSWITCHSIM?", 1000), "\\+GTSWITCHSIM:\\s*(\\d+)")
        val csqIdx = AtParse.rx(a.send("AT+CSQ", 800), "\\+CSQ:\\s*(\\d+)")
        val cops = AtParse.rx(a.send("AT+COPS?", 1000), "\\+COPS:\\s*([^\\r\\n]+)")
        val cereg = AtParse.rx(a.send("AT+CEREG?", 1000), "\\+CEREG:\\s*([^\\r\\n]+)")
        val rndis = AtParse.rx(a.send("AT+GTRNDIS?", 1000), "\\+GTRNDIS:\\s*([^\\r\\n]+)")
        val adb = AtParse.rx(a.send("AT+ADBEN?", 800), "\\+ADBEN:\\s*(\\d)")
        val ccidResp = a.send("AT+CCID", 1000)
        val ccid = AtParse.rx(ccidResp, "\\+CCID:\\s*([^\\r\\n]+)").ifEmpty { AtParse.rx(ccidResp, "(\\d{15,22})") }
        val cgpaddr = AtParse.rx(a.send("AT+CGPADDR", 1000), "\\+CGPADDR:\\s*([^\\r\\n]+)")
        val info = DeviceInfo(
            model = AtParse.rx(ati, "Model:\\s*([^\\r\\n]+)"),
            revision = AtParse.rx(ati, "Revision:\\s*([^\\r\\n]+)"),
            imei = AtParse.rx(ati, "IMEI:\\s*(\\d+)"),
            iccid = ccid,
            sim = cpin,
            slot = slot,
            signal = signalText(csqIdx),
            operator = cops,
            reg = cereg,
            usbMode = mode,
            adb = adb,
            gtrndis = rndis,
            cgpaddr = cgpaddr
        )
        ui.post { devInfo = info }
        logLine("设备信息已刷新: 模式=$mode 卡槽=$slot SIM=$cpin 信号=${info.signal}")
    }

    private fun signalText(idx: String): String {
        val n = idx.toIntOrNull() ?: return "—"
        return if (n == 99 || n == 0) "未知" else "${-113 + 2 * n} dBm ($n)"
    }

    // ------------------------------------------------------------ actions
    fun switchMode(mode: Int) {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val r = a.send("AT+GTUSBMODE=$mode", 1500)
            logLine("AT+GTUSBMODE=$mode -> " + AtParse.firstLine(r))
            at = null
            a.close()
            ui.post {
                stopEcmInternal()
                connected = false
                scheduleReconnect()
            }
        }
    }

    private fun scheduleReconnect() {
        ui.removeCallbacks(reconnectRunnable)
        reconnectTries = 0
        ui.postDelayed(reconnectRunnable, 2800)
    }

    private fun reconnectStep() {
        reconnectTries++
        val d = AtUsb.findDevice(usb)
        if (d == null) {
            if (reconnectTries < 25) ui.postDelayed(reconnectRunnable, 1000) else {
                logLine("等待模块重新枚举超时")
                refreshPresence()
            }
            return
        }
        device = d
        if (!usb.hasPermission(d)) {
            requestPermission(d)
            refreshPresence()
            return
        }
        connectNow()
    }

    fun switchSim(slot: Int) {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val r = a.send("AT+GTSWITCHSIM=$slot", 1500)
            logLine("AT+GTSWITCHSIM=$slot -> " + AtParse.firstLine(r))
            for (i in 0 until 15) {
                Thread.sleep(2000)
                val s = AtParse.rx(a.send("AT+CPIN?", 1000), "\\+CPIN:\\s*([^\\r\\n]+)")
                if (s.isNotEmpty()) {
                    logLine("SIM: $s")
                    if (s.uppercase(Locale.US).contains("READY")) {
                        readAllBlocking()
                        break
                    }
                }
            }
        }
    }

    fun setAdb(enable: Boolean) {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val r = a.send("AT+ADBEN=" + if (enable) "1" else "0", 1500)
            logLine("AT+ADBEN=" + (if (enable) "1" else "0") + " -> " + AtParse.firstLine(r))
            readAllBlocking()
        }
    }

    fun reboot() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val r = a.send("AT+CFUN=1,1", 1500)
            logLine("AT+CFUN=1,1 -> " + AtParse.firstLine(r))
            at = null
            a.close()
            ui.post {
                stopEcmInternal()
                connected = false
                scheduleReconnect()
            }
        }
    }

    fun refreshDiag() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val g = a.send("AT+GTCCINFO?", 1500)
            val csq = AtParse.rx(a.send("AT+CSQ", 800), "\\+CSQ:\\s*([^\\r\\n]+)")
            val cops = AtParse.rx(a.send("AT+COPS?", 1000), "\\+COPS:\\s*([^\\r\\n]+)")
            val cereg = AtParse.rx(a.send("AT+CEREG?", 1000), "\\+CEREG:\\s*([^\\r\\n]+)")
            val creg = AtParse.rx(a.send("AT+CREG?", 1000), "\\+CREG:\\s*([^\\r\\n]+)")
            val gtrat = AtParse.rx(a.send("AT+GTRAT?", 800), "\\+GTRAT:\\s*([^\\r\\n]+)")
            val d = AtParse.parseDiag(g, csq, cops, cereg, creg, gtrat)
            ui.post { diag = d }
            logLine("网络诊断已刷新")
        }
    }

    fun dial() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        val apnValue = apn.trim().ifEmpty { "cmnet" }
        runBg {
            dialBlocking(apnValue)
            readAllBlocking()
        }
    }

    fun hangup() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            logLine("GTRNDIS=1,0 -> " + AtParse.firstLine(a.send("AT+GTRNDIS=1,0", 3000)))
            logLine("CGACT=0,1 -> " + AtParse.firstLine(a.send("AT+CGACT=0,1", 3000)))
            readAllBlocking()
        }
    }

    private fun dialBlocking(apnValue: String) {
        val a = at ?: return
        logLine("CGDCONT($apnValue) -> " + AtParse.firstLine(a.send("AT+CGDCONT=1,\"IP\",\"$apnValue\"", 1500)))
        logLine("CGACT=1,1 -> " + AtParse.firstLine(a.send("AT+CGACT=1,1", 5000)))
        logLine("GTRNDIS=1,1 -> " + AtParse.firstLine(a.send("AT+GTRNDIS=1,1", 5000)))
    }

    fun beginEcm() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        val apnValue = apn.trim().ifEmpty { "cmnet" }
        runBg {
            val a = at ?: return@runBg
            val mode = AtParse.rx(a.send("AT+GTUSBMODE?", 1000), "\\+GTUSBMODE:\\s*(\\d+)")
            if (mode != "31") {
                logLine("当前 USB 模式=$mode，请先切到 ECM 模式 31")
                toast("请先切到 ECM 模式 31")
                return@runBg
            }
            dialBlocking(apnValue)
            ui.post {
                app.startService(Intent(app, EcmVpnService::class.java).setAction(EcmVpnService.ACTION_START))
                ecmState = "已启动，正在 DHCP…"
            }
        }
    }

    fun stopEcm() {
        stopEcmInternal()
        logLine("已停止 ECM 上网")
    }

    private fun stopEcmInternal() {
        try {
            app.stopService(Intent(app, EcmVpnService::class.java))
            ecmState = "已停止"
        } catch (t: Throwable) {
            logLine("停止 ECM 失败: $t")
        }
    }

    fun sendAt(cmd: String) {
        val c = cmd.trim()
        if (c.isEmpty()) return
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val r = a.send(c, 2000)
            ui.post { atOutput = "> $c\n" + r.trim() }
        }
    }

    // ------------------------------------------------------------ SMS
    fun refreshSms() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg { readSmsBlocking() }
    }

    private fun readSmsBlocking() {
        val a = at ?: return
        val cnum = a.send("AT+CNUM", 1200)
        val cpms = a.send("AT+CPMS?", 1200)
        a.send("AT+CMGF=1", 800)
        val resp = a.send("AT+CMGL=\"ALL\"", 10000)
        a.send("AT+CMGF=0", 800)
        val list = SmsUtil.parseCmgl(resp)
        val own = SmsUtil.parseCnum(cnum)
        val cp = SmsUtil.parseCpms(cpms)
        val unread = list.count { it.unread() }
        ui.post {
            sms = list.sortedByDescending { it.index }
            smsInfo = "本机号码: " + own.ifBlank { "—" } + "   存储: " + cp.ifBlank { "—" } +
                    "   共 " + list.size + " 条，未读 " + unread
        }
        logLine("短信已刷新: " + list.size + " 条（未读 " + unread + "）")
    }

    fun sendSms() {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        val to = smsTo.trim()
        val body = smsBody
        if (to.isEmpty()) {
            toast("请输入号码")
            return
        }
        if (body.trim().isEmpty()) {
            toast("短信内容为空")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val pdu: String
            try {
                pdu = SmsUtil.buildPdu(to, body)
            } catch (e: Exception) {
                toast(e.message ?: "号码/内容有误")
                return@runBg
            }
            a.send("AT+CMGF=0", 800)
            val resp = a.sendPrompt("AT+CMGS=" + SmsUtil.pduLength(pdu), pdu, 12000)
            val ok = resp.contains("+CMGS") && resp.contains("OK")
            if (ok) {
                logLine("短信发送成功 → " + to)
                ui.post { smsBody = "" }
                toast("短信已发送")
                readSmsBlocking()
            } else {
                val info = AtParse.firstLine(resp)
                logLine("短信发送失败: " + info)
                toast("短信发送失败: " + info)
            }
        }
    }

    fun deleteSms(index: Int) {
        if (!connected) {
            toast("请先连接模块")
            return
        }
        runBg {
            val a = at ?: return@runBg
            val r = a.send("AT+CMGD=" + index, 1500)
            logLine("删除短信 #" + index + " -> " + AtParse.firstLine(r))
            readSmsBlocking()
        }
    }

    // ------------------------------------------------------------ hotspot
    fun toggleHotspot(enable: Boolean): Boolean {
        val ok = try {
            HotspotHelper.toggle(app, enable)
        } catch (t: Throwable) {
            logLine("热点: $t")
            false
        }
        if (ok) {
            val msg = if (enable) "热点已开启" else "热点已关闭"
            logLine(msg)
            toast(msg)
        } else {
            logLine("本机系统限制第三方 App 直接开关热点")
            toast("系统限制：请在系统热点设置中" + (if (enable) "开启" else "关闭") + "热点")
            HotspotHelper.openSettings(app)
        }
        return ok
    }

    companion object {
        const val ACTION_USB_PERM = "com.vogtplus.toolbox.action.USB_PERM"
    }
}
