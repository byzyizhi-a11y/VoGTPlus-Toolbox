package com.vogtplus.toolbox

import android.app.Activity
import android.net.VpnService
import android.os.Build
import android.os.Bundle
import androidx.activity.ComponentActivity
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.compose.setContent
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.runtime.SideEffect
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.toArgb
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalView
import androidx.core.view.WindowCompat
import androidx.lifecycle.viewmodel.compose.viewModel
import com.vogtplus.toolbox.ui.AppScaffold
import com.vogtplus.toolbox.ui.VoGTTheme

class MainActivity : ComponentActivity() {
    override fun onCreate(savedInstanceState: Bundle?) {
        super.onCreate(savedInstanceState)
        setContent {
            val dark = isSystemInDarkTheme()
            VoGTTheme(darkTheme = dark) {
                val vm: ToolboxViewModel = viewModel()
                val view = LocalView.current
                val activity = LocalContext.current as? ComponentActivity
                val surface = MaterialTheme.colorScheme.surface
                SideEffect {
                    val window = activity?.window ?: return@SideEffect
                    val controller = WindowCompat.getInsetsController(window, view)
                    if (Build.VERSION.SDK_INT >= 23) {
                        window.statusBarColor = surface.toArgb()
                        controller.isAppearanceLightStatusBars = !dark
                    } else {
                        window.statusBarColor = Color(0xFF1B2333).toArgb()
                    }
                    if (Build.VERSION.SDK_INT >= 26) {
                        window.navigationBarColor = surface.toArgb()
                        controller.isAppearanceLightNavigationBars = !dark
                    } else {
                        window.navigationBarColor = Color(0xFF1B2333).toArgb()
                    }
                }
                val vpnLauncher = rememberLauncherForActivityResult(
                    ActivityResultContracts.StartActivityForResult()
                ) { result ->
                    if (result.resultCode == Activity.RESULT_OK) {
                        vm.beginEcm()
                    } else {
                        vm.toast("VPN 授权被拒绝")
                    }
                }
                AppScaffold(vm) {
                    if (!vm.connected) {
                        vm.toast("请先连接模块")
                    } else {
                        val consent = VpnService.prepare(this@MainActivity)
                        if (consent != null) vpnLauncher.launch(consent) else vm.beginEcm()
                    }
                }
            }
        }
    }
}
