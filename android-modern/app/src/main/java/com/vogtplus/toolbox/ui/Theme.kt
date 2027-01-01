package com.vogtplus.toolbox.ui

import android.os.Build
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.dynamicDarkColorScheme
import androidx.compose.material3.dynamicLightColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.platform.LocalContext

private val LightColors = lightColorScheme(
    primary = Color(0xFF2F6BFF),
    onPrimary = Color.White,
    primaryContainer = Color(0xFFDCE4FF),
    onPrimaryContainer = Color(0xFF0B2A6B),
    secondary = Color(0xFF00897B),
    onSecondary = Color.White,
    secondaryContainer = Color(0xFFC8F5EE),
    onSecondaryContainer = Color(0xFF00332C),
    tertiary = Color(0xFFF57C00),
    onTertiary = Color.White,
    background = Color(0xFFF6F8FC),
    onBackground = Color(0xFF1A1D24),
    surface = Color(0xFFFFFFFF),
    onSurface = Color(0xFF1A1D24),
    surfaceVariant = Color(0xFFEDF1F8),
    onSurfaceVariant = Color(0xFF5B6270),
    outline = Color(0xFFBFC6D4),
    error = Color(0xFFD32F2F),
    onError = Color.White
)

private val DarkColors = darkColorScheme(
    primary = Color(0xFF9DB7FF),
    onPrimary = Color(0xFF0B2A6B),
    primaryContainer = Color(0xFF1D3F8F),
    onPrimaryContainer = Color(0xFFDCE4FF),
    secondary = Color(0xFF64D8C9),
    onSecondary = Color(0xFF00332C),
    secondaryContainer = Color(0xFF00504A),
    onSecondaryContainer = Color(0xFFC8F5EE),
    tertiary = Color(0xFFFFB86B),
    onTertiary = Color(0xFF4A2800),
    background = Color(0xFF0F1218),
    onBackground = Color(0xFFE7EAF0),
    surface = Color(0xFF161A22),
    onSurface = Color(0xFFE7EAF0),
    surfaceVariant = Color(0xFF232A36),
    onSurfaceVariant = Color(0xFFB4BDCB),
    outline = Color(0xFF4A5361),
    error = Color(0xFFFF8A80),
    onError = Color(0xFF5A0000)
)

@Composable
fun VoGTTheme(
    darkTheme: Boolean = isSystemInDarkTheme(),
    dynamicColor: Boolean = true,
    content: @Composable () -> Unit
) {
    val context = LocalContext.current
    val colors = when {
        dynamicColor && Build.VERSION.SDK_INT >= 31 ->
            if (darkTheme) dynamicDarkColorScheme(context) else dynamicLightColorScheme(context)

        darkTheme -> DarkColors
        else -> LightColors
    }
    MaterialTheme(colorScheme = colors, content = content)
}
