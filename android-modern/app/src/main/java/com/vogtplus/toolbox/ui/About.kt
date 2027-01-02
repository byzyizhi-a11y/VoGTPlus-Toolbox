package com.vogtplus.toolbox.ui

import androidx.compose.foundation.Image
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.verticalScroll
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.platform.LocalUriHandler
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import com.vogtplus.toolbox.R

@Composable
fun AboutScreen() {
    val uri = LocalUriHandler.current
    Column(
        modifier = Modifier
            .fillMaxSize()
            .verticalScroll(rememberScrollState())
            .padding(14.dp),
        verticalArrangement = Arrangement.spacedBy(12.dp)
    ) {
        SectionCard("VoGT+ CE") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Image(
                    painter = painterResource(R.drawable.ic_launcher),
                    contentDescription = "VoGT+ 图标",
                    modifier = Modifier
                        .size(64.dp)
                        .clip(RoundedCornerShape(14.dp))
                )
                Spacer(Modifier.width(12.dp))
                Column {
                    Text(
                        "VoGT+ CE",
                        style = MaterialTheme.typography.titleLarge,
                        fontWeight = FontWeight.Bold
                    )
                    Text(
                        "Android v2.1.0 · MIT License",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Text(
                        "DJI Cellular Dongle 2 / Fibocom NL668T-GL 工具箱",
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }
            Text(
                "面向 DJI Cellular Dongle 2 / Fibocom NL668T-GL 的开源管理、诊断与工具应用。",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
        }

        SectionCard("开发者") {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Image(
                    painter = painterResource(R.drawable.avatar),
                    contentDescription = "开发者头像",
                    modifier = Modifier
                        .size(96.dp)
                        .clip(CircleShape)
                )
                Spacer(Modifier.width(14.dp))
                Column {
                    Text(
                        "iC1aude",
                        style = MaterialTheme.typography.titleMedium,
                        fontWeight = FontWeight.SemiBold
                    )
                    Text(
                        "@byzyizhi-a11y",
                        style = MaterialTheme.typography.bodySmall,
                        color = MaterialTheme.colorScheme.onSurfaceVariant
                    )
                    Spacer(Modifier.height(4.dp))
                    Text(
                        "爱折腾 Linux 的一个每天对着电脑荧幕的高中牲",
                        style = MaterialTheme.typography.bodySmall
                    )
                }
            }
            OutlinedButton(
                onClick = { uri.openUri("https://github.com/byzyizhi-a11y") },
                modifier = Modifier.fillMaxWidth()
            ) {
                Text("GitHub 主页")
            }
        }

        SectionCard("项目") {
            Text(
                "支持 USB 模式、SIM 卡槽、网络诊断、ECM、热点、AT 和短信。",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
            OutlinedButton(
                onClick = { uri.openUri("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox") },
                modifier = Modifier.fillMaxWidth()
            ) {
                Text("GitHub 仓库")
            }
            OutlinedButton(
                onClick = { uri.openUri("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox/releases") },
                modifier = Modifier.fillMaxWidth()
            ) {
                Text("Releases")
            }
            OutlinedButton(
                onClick = { uri.openUri("https://github.com/byzyizhi-a11y/VoGTPlus-Toolbox/issues") },
                modifier = Modifier.fillMaxWidth()
            ) {
                Text("Issues")
            }
        }

        SectionCard("许可与声明") {
            Text(
                "代码与文档采用 MIT License。\n" +
                    "本项目与 DJI、Fibocom、Qualcomm、BAIWANG 等厂商无隶属关系。\n" +
                    "使用本工具及改造硬件产生的任何后果由使用者自行承担，请遵守当地法律法规与运营商条款。\n" +
                    "Copyright © 2026–2027 iC1aude（@byzyizhi-a11y）",
                style = MaterialTheme.typography.bodySmall,
                color = MaterialTheme.colorScheme.onSurfaceVariant
            )
        }
    }
}

