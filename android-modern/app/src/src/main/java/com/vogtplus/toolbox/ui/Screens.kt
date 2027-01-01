package com.vogtplus.toolbox.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.horizontalScroll
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.items
import androidx.compose.foundation.lazy.rememberLazyListState
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.selection.SelectionContainer
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.filled.Refresh
import androidx.compose.material.icons.filled.Send
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.Button
import androidx.compose.material3.Card
import androidx.compose.material3.CardDefaults
import androidx.compose.material3.Checkbox
import androidx.compose.material3.HorizontalDivider
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.Surface
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontFamily
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.runtime.LaunchedEffect
import com.vogtplus.toolbox.AtParse
import com.vogtplus.toolbox.HotspotHelper
import com.vogtplus.toolbox.SmsMsg
import com.vogtplus.toolbox.ToolboxViewModel
import kotlinx.coroutines.delay

@Composable
fun DeviceScreen(vm: ToolboxViewModel) {
    var confirmReboot by remember { mutableStateOf(false) }
    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        if (!vm.connected) {
            item {
                SectionCard(
                    "连接模块",
                    subtitle = if (vm.usbPresent) "已发现模块，请授权 USB 后连接" else "未发现模块（VID_2CA3 PID_4009）"
                ) {
                    Text(
                        "用 OTG 把 DJI Cellular Dongle 2 接到设备，点右上角“连接”并允许 USB 权限；连接后会自动执行 ATI → AT → ATE0 唤醒。",
                        style = MaterialTheme.typography.bodySmall
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        Button(onClick = { vm.connect() }, modifier = Modifier.weight(1f)) { Text("连接模块") }
                        OutlinedButton(onClick = { vm.refresh() }, modifier = Modifier.weight(1f)) { Text("刷新") }
                    }
                }
            }
        } else {
            item {
                SectionCard(
                    "设备信息",
                    subtitle = "型号 ${vm.devInfo.model.ifBlank { "—" }} · 固件 ${vm.devInfo.revision.ifBlank { "—" }}"
                ) {
                    InfoRow("IMEI", vm.devInfo.imei)
                    InfoRow("ICCID", vm.devInfo.iccid)
                    InfoRow("运营商", vm.devInfo.operator)
                    InfoRow("注册 CEREG", vm.devInfo.reg)
                    InfoRow("SIM 状态", vm.devInfo.sim)
                    InfoRow("信号 CSQ", vm.devInfo.signal)
                    InfoRow("ADB", vm.devInfo.adb)
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        OutlinedButton(onClick = { vm.refresh() }, modifier = Modifier.weight(1f)) { Text("刷新信息") }
                        OutlinedButton(onClick = { vm.disconnect() }, modifier = Modifier.weight(1f)) { Text("断开") }
                    }
                }
            }
            item {
                SectionCard("SIM 卡槽", subtitle = "0 = 物理卡（自插） · 1 = 内置卡（模块自带）") {
                    Text(
                        "当前卡槽: ${AtParse.slotText(vm.devInfo.slot)}   ·   CPIN: ${vm.devInfo.sim.ifBlank { "—" }}",
                        style = MaterialTheme.typography.bodyMedium
                    )
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        OutlinedButton(onClick = { vm.switchSim(0) }, modifier = Modifier.weight(1f)) {
                            Text("切到物理 SIM (0)", maxLines = 1, style = MaterialTheme.typography.labelMedium)
                        }
                        OutlinedButton(onClick = { vm.switchSim(1) }, modifier = Modifier.weight(1f)) {
                            Text("切到内置 SIM (1)", maxLines = 1, style = MaterialTheme.typography.labelMedium)
                        }
                    }
                    Text(
                        "切换后模块重新搜网/注册；工具会轮询 CPIN? 直到 READY 再刷新信息。",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                }
            }
            item {
                SectionCard("USB 模式与 ADB", subtitle = "ECM 上网需要模式 31；切换会重新枚举 USB 并自动重连") {
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        ModeButton("私有模式 30", vm.devInfo.usbMode == "30", modifier = Modifier.weight(1f)) {
                            vm.switchMode(30)
                        }
                        ModeButton("ECM 模式 31", vm.devInfo.usbMode == "31", modifier = Modifier.weight(1f)) {
                            vm.switchMode(31)
                        }
                    }
                    Row(
                        modifier = Modifier.fillMaxWidth(),
                        horizontalArrangement = Arrangement.spacedBy(8.dp)
                    ) {
                        OutlinedButton(onClick = { vm.setAdb(true) }, modifier = Modifier.weight(1f)) { Text("打开 ADB") }
                        OutlinedButton(onClick = { vm.setAdb(false) }, modifier = Modifier.weight(1f)) { Text("关闭 ADB") }
                    }
                    OutlinedButton(
                        onClick = { confirmReboot = true },
                        modifier = Modifier.fillMaxWidth()
                    ) { Text("重启模块 (AT+CFUN=1,1)") }
                }
            }
        }
    }
    if (confirmReboot) {
        AlertDialog(
            onDismissRequest = { confirmReboot = false },
            title = { Text("重启模块") },
            text = { Text("发送 AT+CFUN=1,1 会重启模块并重新枚举 USB，稍后自动重连。") },
            confirmButton = {
                TextButton(onClick = {
                    confirmReboot = false
                    vm.reboot()
                }) { Text("重启") }
            },
            dismissButton = {
                TextButton(onClick = { confirmReboot = false }) { Text("取消") }
            }
        )
    }
}

@Composable
fun NetworkScreen(vm: ToolboxViewModel, onStartEcm: () -> Unit) {
    val ctx = LocalContext.current
    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            SectionCard("APN 与拨号", subtitle = "ECM（模式 31）下用 GTRNDIS 拨号") {
                OutlinedTextField(
                    value = vm.apn,
                    onValueChange = { vm.apn = it },
                    modifier = Modifier.fillMaxWidth(),
                    label = { Text("APN") },
                    singleLine = true
                )
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Button(
                        onClick = { vm.dial() },
                        enabled = vm.connected,
                        modifier = Modifier.weight(1f)
                    ) { Text("拨号 GTRNDIS=1,1", maxLines = 1, style = MaterialTheme.typography.labelMedium) }
                    OutlinedButton(
                        onClick = { vm.hangup() },
                        enabled = vm.connected,
                        modifier = Modifier.weight(1f)
                    ) { Text("断开") }
                }
                InfoRow("GTRNDIS", vm.devInfo.gtrndis)
                InfoRow("CGPADDR", vm.devInfo.cgpaddr)
            }
        }
        item {
            SectionCard("ECM 网卡 · 用户态 CDC-ECM", subtitle = "VpnService TUN + 用户态 DHCP / ARP") {
                Text(
                    vm.ecmState,
                    style = MaterialTheme.typography.titleMedium,
                    fontWeight = FontWeight.SemiBold,
                    color = MaterialTheme.colorScheme.primary
                )
                Text(
                    "流程：连接 AT → 切到 USB 模式 31 → 拨号 GTRNDIS=1,1 → DHCP/ARP → VPN TUN 转发。",
                    style = MaterialTheme.typography.bodySmall
                )
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    Button(
                        onClick = onStartEcm,
                        enabled = vm.connected,
                        modifier = Modifier.weight(1f)
                    ) { Text("开始 ECM 上网") }
                    OutlinedButton(
                        onClick = { vm.stopEcm() },
                        modifier = Modifier.weight(1f)
                    ) { Text("停止 ECM") }
                }
                Text(
                    "仅 IPv4；占用一个 VPN；需要 OTG；模块需处于模式 31。首次启动会请求 VPN 授权。",
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
        }
        item {
            SectionCard("热点 · Wi-Fi AP", subtitle = "Android 5.0+ 系统限制") {
                Text(
                    "Android 5.0+ 不允许第三方 App 直接开关热点；点“尝试”失败后会自动打开系统热点设置。Android 12+ 可在系统热点设置里打开“允许客户端使用 VPN”，让热点客户端共享本 App 的 ECM/VPN 联网。",
                    style = MaterialTheme.typography.bodySmall
                )
                Row(
                    modifier = Modifier.fillMaxWidth(),
                    horizontalArrangement = Arrangement.spacedBy(8.dp)
                ) {
                    OutlinedButton(onClick = { vm.toggleHotspot(true) }, modifier = Modifier.weight(1f)) { Text("尝试开启") }
                    OutlinedButton(onClick = { vm.toggleHotspot(false) }, modifier = Modifier.weight(1f)) { Text("尝试关闭") }
                }
                Button(onClick = { HotspotHelper.openSettings(ctx) }, modifier = Modifier.fillMaxWidth()) {
                    Text("打开系统热点设置")
                }
            }
        }
    }
}

@Composable
fun DiagScreen(vm: ToolboxViewModel) {
    Column(modifier = Modifier.fillMaxSize()) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 16.dp, vertical = 12.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                "网络诊断",
                style = MaterialTheme.typography.titleMedium,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier.weight(1f)
            )
            Button(onClick = { vm.refreshDiag() }, enabled = vm.connected) {
                Icon(Icons.Default.Refresh, contentDescription = null)
                Spacer(modifier = Modifier.width(6.dp))
                Text("刷新")
            }
        }
        val d = vm.diag
        if (d == null) {
            Column(modifier = Modifier.padding(horizontal = 16.dp)) {
                SectionCard("AT+GTCCINFO?") {
                    Text(
                        if (vm.connected) "点“刷新”读取 LTE 服务小区与邻区信息。" else "请先连接模块。",
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }
        } else {
            LazyColumn(
                modifier = Modifier.weight(1f),
                contentPadding = PaddingValues(horizontal = 16.dp, vertical = 4.dp),
                verticalArrangement = Arrangement.spacedBy(12.dp)
            ) {
                item {
                    SectionCard(
                        "服务小区",
                        subtitle = d.serving?.let { "MCC/MNC ${it.mcc}/${it.mnc} · RAT ${it.rat} · Band ${it.band}" }
                            ?: "未解析到 LTE 服务小区"
                    ) {
                        val s = d.serving
                        if (s != null) {
                            Row(
                                modifier = Modifier.fillMaxWidth(),
                                horizontalArrangement = Arrangement.spacedBy(8.dp)
                            ) {
                                MetricTile("RSRP", s.rsrp, Modifier.weight(1f))
                                MetricTile("RSRQ", s.rsrq, Modifier.weight(1f))
                                MetricTile("RSSNR", s.rssnr, Modifier.weight(1f))
                                MetricTile("带宽", s.bandwidth, Modifier.weight(1f))
                            }
                            InfoRow("TAC", s.tac)
                            InfoRow("CellID", s.cellId)
                            InfoRow("EARFCN", s.earfcn)
                            InfoRow("PCI", s.pci)
                            InfoRow("RXLEV", s.rxlev)
                        } else {
                            Text("模块返回中没有 LTE service cell 行。", style = MaterialTheme.typography.bodySmall)
                        }
                    }
                }
                item {
                    SectionCard("CSQ / 注册 / 运营商") {
                        InfoRow("CSQ", d.csq)
                        InfoRow("COPS", d.cops)
                        InfoRow("CEREG", d.cereg)
                        InfoRow("CREG", d.creg)
                        InfoRow("GTRAT", d.gtrat)
                    }
                }
                if (d.neighbors.isNotEmpty()) {
                    item {
                        SectionCard("邻区 (${d.neighbors.size})") {
                            d.neighbors.forEachIndexed { i, n ->
                                if (i > 0) HorizontalDivider(modifier = Modifier.padding(vertical = 4.dp))
                                Text(
                                    "邻区 ${i + 1}: EARFCN ${n.earfcn} · PCI ${n.pci}",
                                    style = MaterialTheme.typography.bodyMedium
                                )
                                Text(
                                    "RSRP ${n.rsrp} · RSRQ ${n.rsrq}" + (if (n.bandwidth != "—") " · 带宽 ${n.bandwidth}" else ""),
                                    style = MaterialTheme.typography.bodySmall,
                                    color = MaterialTheme.colorScheme.onSurfaceVariant
                                )
                            }
                        }
                    }
                }
                item {
                    SectionCard("原始 GTCCINFO", subtitle = "AT+GTCCINFO? 返回") {
                        SelectionContainer {
                            Text(
                                d.raw.trim().ifBlank { "—" },
                                fontFamily = FontFamily.Monospace,
                                fontSize = 11.sp
                            )
                        }
                    }
                }
            }
        }
    }
}

@Composable
fun AtScreen(vm: ToolboxViewModel) {
    var cmd by remember { mutableStateOf("ATI") }
    val quick = remember {
        listOf(
            "ATI", "AT+CSQ", "AT+CPIN?", "AT+GTSWITCHSIM?", "AT+GTUSBMODE?",
            "AT+GTCCINFO?", "AT+GTRNDIS?", "AT+CGACT?", "AT+CGPADDR"
        )
    }
    Column(modifier = Modifier.fillMaxSize().padding(16.dp)) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .horizontalScroll(rememberScrollState()),
            horizontalArrangement = Arrangement.spacedBy(8.dp)
        ) {
            quick.forEach { q ->
                OutlinedButton(
                    onClick = {
                        cmd = q
                        vm.sendAt(q)
                    },
                    enabled = vm.connected,
                    contentPadding = PaddingValues(horizontal = 10.dp, vertical = 4.dp)
                ) {
                    Text(q, style = MaterialTheme.typography.labelSmall, fontFamily = FontFamily.Monospace, maxLines = 1)
                }
            }
        }
        Spacer(modifier = Modifier.height(10.dp))
        Surface(
            modifier = Modifier.weight(1f).fillMaxWidth(),
            shape = RoundedCornerShape(12.dp),
            color = MaterialTheme.colorScheme.surface
        ) {
            Column(
                modifier = Modifier
                    .padding(12.dp)
                    .verticalScroll(rememberScrollState())
            ) {
                SelectionContainer {
                    Text(
                        vm.atOutput.ifBlank { "输出区：发送 AT 指令后显示响应" },
                        fontFamily = FontFamily.Monospace,
                        fontSize = 12.sp
                    )
                }
            }
        }
        Spacer(modifier = Modifier.height(10.dp))
        Row(verticalAlignment = Alignment.CenterVertically) {
            OutlinedTextField(
                value = cmd,
                onValueChange = { cmd = it },
                modifier = Modifier.weight(1f),
                label = { Text("AT 指令") },
                singleLine = true,
                textStyle = TextStyle(fontFamily = FontFamily.Monospace)
            )
            Spacer(modifier = Modifier.width(8.dp))
            Button(onClick = { vm.sendAt(cmd) }, enabled = vm.connected) {
                Icon(Icons.Default.Send, contentDescription = null)
                Spacer(modifier = Modifier.width(4.dp))
                Text("发送")
            }
        }
    }
}

@Composable
fun LogScreen(vm: ToolboxViewModel) {
    val listState = rememberLazyListState()
    LaunchedEffect(vm.logs.size) {
        if (vm.logs.isNotEmpty()) {
            listState.animateScrollToItem(vm.logs.size - 1)
        }
    }
    Column(modifier = Modifier.fillMaxSize()) {
        Row(
            modifier = Modifier
                .fillMaxWidth()
                .padding(horizontal = 16.dp, vertical = 8.dp),
            verticalAlignment = Alignment.CenterVertically
        ) {
            Text(
                "日志 (${vm.logs.size})",
                style = MaterialTheme.typography.titleSmall,
                fontWeight = FontWeight.SemiBold,
                modifier = Modifier.weight(1f)
            )
            TextButton(onClick = { vm.clearLogs() }) { Text("清空") }
        }
        LazyColumn(
            modifier = Modifier.fillMaxSize(),
            state = listState,
            contentPadding = PaddingValues(horizontal = 16.dp, vertical = 4.dp)
        ) {
            items(vm.logs) { line ->
                Text(
                    line,
                    fontFamily = FontFamily.Monospace,
                    fontSize = 11.sp,
                    color = MaterialTheme.colorScheme.onSurfaceVariant,
                    modifier = Modifier.padding(vertical = 2.dp)
                )
            }
        }
    }
}

@Composable
fun SmsScreen(vm: ToolboxViewModel) {
    LaunchedEffect(vm.connected, vm.smsAuto) {
        if (vm.connected) vm.refreshSms()
        if (vm.smsAuto) {
            while (true) {
                delay(10000)
                if (vm.connected) vm.refreshSms()
            }
        }
    }
    LazyColumn(
        modifier = Modifier.fillMaxSize(),
        contentPadding = PaddingValues(16.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        item {
            SectionCard("收件箱", subtitle = vm.smsInfo.ifBlank { "点击“刷新”读取短信（AT+CMGL）" }) {
                Row(verticalAlignment = Alignment.CenterVertically, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                    OutlinedButton(onClick = { vm.refreshSms() }, enabled = vm.connected) {
                        Icon(Icons.Default.Refresh, contentDescription = null)
                        Spacer(modifier = Modifier.width(6.dp))
                        Text("刷新")
                    }
                    Checkbox(checked = vm.smsAuto, onCheckedChange = { vm.smsAuto = it })
                    Text("自动刷新(10s)", style = MaterialTheme.typography.bodySmall)
                }
                Text(
                    "读取短信会把未读标记为已读（模块行为）；发送用 UCS2 单条，最多 70 字。",
                    style = MaterialTheme.typography.labelSmall,
                    color = MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
        }
        item {
            SectionCard("发送短信") {
                OutlinedTextField(
                    value = vm.smsTo,
                    onValueChange = { vm.smsTo = it },
                    modifier = Modifier.fillMaxWidth(),
                    label = { Text("号码（可带开头 +）") },
                    singleLine = true
                )
                OutlinedTextField(
                    value = vm.smsBody,
                    onValueChange = { if (it.length <= 70) vm.smsBody = it },
                    modifier = Modifier.fillMaxWidth(),
                    label = { Text("内容") },
                    minLines = 2,
                    maxLines = 4
                )
                Row(modifier = Modifier.fillMaxWidth(), verticalAlignment = Alignment.CenterVertically) {
                    Text(
                        "${vm.smsBody.length} / 70 字",
                        style = MaterialTheme.typography.labelSmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant,
                        modifier = Modifier.weight(1f)
                    )
                    Button(onClick = { vm.sendSms() }, enabled = vm.connected) {
                        Icon(Icons.Default.Send, contentDescription = null)
                        Spacer(modifier = Modifier.width(4.dp))
                        Text("发送短信")
                    }
                }
            }
        }
        if (vm.sms.isEmpty()) {
            item {
                SectionCard("短信") {
                    Text(
                        if (vm.connected) "没有短信，或还没刷新。" else "请先连接模块。",
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }
        } else {
            items(vm.sms, key = { it.index }) { m ->
                SmsCard(m, onDelete = { vm.deleteSms(m.index) }, onReply = { vm.smsTo = m.sender })
            }
        }
    }
}

@Composable
private fun SmsCard(m: SmsMsg, onDelete: () -> Unit, onReply: () -> Unit) {
    var expanded by remember { mutableStateOf(false) }
    Card(
        modifier = Modifier.fillMaxWidth(),
        colors = CardDefaults.cardColors(containerColor = MaterialTheme.colorScheme.surface),
        elevation = CardDefaults.cardElevation(defaultElevation = 1.dp)
    ) {
        Column(modifier = Modifier.padding(14.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(
                    (if (m.unread()) "● " else "") + m.sender,
                    style = MaterialTheme.typography.titleSmall,
                    fontWeight = if (m.unread()) FontWeight.Bold else FontWeight.Medium,
                    color = if (m.unread()) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurface,
                    modifier = Modifier.weight(1f),
                    maxLines = 1,
                    overflow = TextOverflow.Ellipsis
                )
                Text(
                    m.statusLabel(),
                    style = MaterialTheme.typography.labelSmall,
                    color = if (m.unread()) MaterialTheme.colorScheme.primary else MaterialTheme.colorScheme.onSurfaceVariant
                )
            }
            Text(
                m.date,
                style = MaterialTheme.typography.labelSmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
            Text(
                m.body,
                style = MaterialTheme.typography.bodyMedium,
                maxLines = if (expanded) 20 else 5,
                overflow = TextOverflow.Ellipsis,
                modifier = Modifier.clickable { expanded = !expanded }
            )
            Row(modifier = Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.End) {
                TextButton(onClick = onReply) { Text("回复") }
                TextButton(onClick = onDelete) { Text("删除") }
            }
        }
    }
}
