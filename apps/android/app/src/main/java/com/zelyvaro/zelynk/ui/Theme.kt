package com.zelyvaro.zelynk.ui

import androidx.compose.foundation.BorderStroke
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.isSystemInDarkTheme
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.ColumnScope
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.shape.CircleShape
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material3.Button
import androidx.compose.material3.ButtonDefaults
import androidx.compose.material3.Icon
import androidx.compose.material3.MaterialTheme
import androidx.compose.material3.OutlinedButton
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Switch
import androidx.compose.material3.SwitchDefaults
import androidx.compose.material3.Text
import androidx.compose.material3.TextButton
import androidx.compose.material3.darkColorScheme
import androidx.compose.material3.lightColorScheme
import androidx.compose.runtime.Composable
import androidx.compose.runtime.CompositionLocalProvider
import androidx.compose.runtime.Immutable
import androidx.compose.runtime.staticCompositionLocalOf
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.res.painterResource
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.zelyvaro.zelynk.R

@Immutable
data class Palette(
    val bg: Color, val surface: Color, val surface2: Color, val line: Color,
    val accent: Color, val accent2: Color, val text: Color, val dim: Color, val faint: Color,
    val ok: Color = Color(0xFF22C55E), val warn: Color = Color(0xFFF59E0B), val err: Color = Color(0xFFEF4444),
)

val DarkPalette = Palette(Color(0xFF080B12), Color(0xFF101521), Color(0xFF161D2D), Color(0xFF20293B),
    Color(0xFF1E6BFF), Color(0xFF438BFF), Color.White, Color(0xFF94A3B8), Color(0xFF5D6B82))
val LightPalette = Palette(Color(0xFFF3F5FA), Color(0xFFFFFFFF), Color(0xFFF0F3F9), Color(0xFFDDE3EE),
    Color(0xFF1E6BFF), Color(0xFF1E6BFF), Color(0xFF0B1220), Color(0xFF55627A), Color(0xFF8A96AB))

val LocalPalette = staticCompositionLocalOf { DarkPalette }
val Z: Palette @Composable get() = LocalPalette.current

@Composable
fun ZeLynkTheme(theme: String, content: @Composable () -> Unit) {
    val dark = when (theme) { "light" -> false; "system" -> isSystemInDarkTheme(); else -> true }
    val p = if (dark) DarkPalette else LightPalette
    val scheme = if (dark) darkColorScheme(primary = p.accent, onPrimary = Color.White, background = p.bg, surface = p.surface,
        onBackground = p.text, onSurface = p.text, surfaceVariant = p.surface2, onSurfaceVariant = p.dim, outline = p.line, error = p.err)
    else lightColorScheme(primary = p.accent, onPrimary = Color.White, background = p.bg, surface = p.surface,
        onBackground = p.text, onSurface = p.text, surfaceVariant = p.surface2, onSurfaceVariant = p.dim, outline = p.line, error = p.err)
    CompositionLocalProvider(LocalPalette provides p) {
        MaterialTheme(colorScheme = scheme, content = content)
    }
}

// ---------------------------------------------------------------- composants

@Composable
fun Title(text: String, modifier: Modifier = Modifier) =
    Text(text, modifier, color = Z.text, fontSize = 26.sp, fontWeight = FontWeight.SemiBold)

@Composable
fun Section(text: String, modifier: Modifier = Modifier) =
    Text(text.uppercase(), modifier.padding(start = 4.dp, top = 18.dp, bottom = 8.dp), color = Z.faint, fontSize = 11.5.sp,
        fontWeight = FontWeight.SemiBold, letterSpacing = 0.8.sp)

@Composable
fun Dim(text: String, modifier: Modifier = Modifier, size: Int = 13, maxLines: Int = 2) =
    Text(text, modifier, color = Z.dim, fontSize = size.sp, maxLines = maxLines, overflow = TextOverflow.Ellipsis)

@Composable
fun Card(modifier: Modifier = Modifier, onClick: (() -> Unit)? = null, padding: PaddingValues = PaddingValues(16.dp), content: @Composable ColumnScope.() -> Unit) {
    val shape = RoundedCornerShape(16.dp)
    Column(
        modifier.clip(shape).background(Z.surface).border(1.dp, Z.line, shape)
            .let { if (onClick != null) it.clickable(onClick = onClick) else it }.padding(padding),
        content = content,
    )
}

@Composable
fun Primary(text: String, onClick: () -> Unit, modifier: Modifier = Modifier, icon: ImageVector? = null, enabled: Boolean = true) =
    Button(onClick, modifier.height(48.dp), enabled = enabled, shape = RoundedCornerShape(12.dp),
        colors = ButtonDefaults.buttonColors(containerColor = Z.accent, contentColor = Color.White, disabledContainerColor = Z.surface2)) {
        if (icon != null) { Icon(icon, null, Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)) }
        Text(text, fontWeight = FontWeight.SemiBold)
    }

@Composable
fun Secondary(text: String, onClick: () -> Unit, modifier: Modifier = Modifier, icon: ImageVector? = null, danger: Boolean = false, enabled: Boolean = true) =
    OutlinedButton(onClick, modifier.height(46.dp), enabled = enabled, shape = RoundedCornerShape(12.dp), border = BorderStroke(1.dp, Z.line),
        colors = ButtonDefaults.outlinedButtonColors(containerColor = Z.surface2, contentColor = if (danger) Z.err else Z.text)) {
        if (icon != null) { Icon(icon, null, Modifier.size(18.dp)); Spacer(Modifier.width(8.dp)) }
        Text(text, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
    }

@Composable
fun Ghost(text: String, onClick: () -> Unit, modifier: Modifier = Modifier, color: Color = Z.accent2) =
    TextButton(onClick, modifier) { Text(text, color = color, fontWeight = FontWeight.Medium) }

@Composable
fun IconTile(icon: ImageVector, tint: Color = Z.accent2, bg: Color = Z.accent.copy(alpha = 0.12f), size: Int = 42) =
    Box(Modifier.size(size.dp).clip(RoundedCornerShape(12.dp)).background(bg), contentAlignment = Alignment.Center) {
        Icon(icon, null, Modifier.size((size * 0.5f).dp), tint = tint)
    }

@Composable
fun Dot(color: Color, size: Int = 8) = Box(Modifier.size(size.dp).clip(CircleShape).background(color))

@Composable
fun Logo(size: Int = 40) = Image(painterResource(R.mipmap.ic_launcher_foreground), null, Modifier.size(size.dp))

@Composable
fun SwitchRow(label: String, checked: Boolean, onChange: (Boolean) -> Unit, sub: String? = null, enabled: Boolean = true) =
    Row(Modifier.fillMaxWidth().clickable(enabled) { onChange(!checked) }.padding(vertical = 10.dp), verticalAlignment = Alignment.CenterVertically) {
        Column(Modifier.weight(1f)) {
            Text(label, color = if (enabled) Z.text else Z.faint, fontSize = 15.sp)
            if (sub != null) Dim(sub, size = 12)
        }
        Switch(checked, onChange, enabled = enabled, colors = SwitchDefaults.colors(checkedTrackColor = Z.accent, checkedThumbColor = Color.White,
            uncheckedTrackColor = Z.surface2, uncheckedThumbColor = Z.dim, uncheckedBorderColor = Z.line))
    }

@Composable
fun SliderRow(label: String, value: Float, range: ClosedFloatingPointRange<Float>, display: String, onChange: (Float) -> Unit, steps: Int = 0) =
    Column(Modifier.fillMaxWidth().padding(vertical = 4.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Text(label, color = Z.text, fontSize = 15.sp, modifier = Modifier.weight(1f))
            Text(display, color = Z.accent2, fontSize = 14.sp, fontWeight = FontWeight.SemiBold)
        }
        Slider(value, onChange, valueRange = range, steps = steps,
            colors = SliderDefaults.colors(thumbColor = Z.accent, activeTrackColor = Z.accent, inactiveTrackColor = Z.surface2))
    }

/** Rangée de choix exclusifs (puces). */
@Composable
fun <T> Chips(options: List<Pair<T, String>>, selected: T, onSelect: (T) -> Unit, modifier: Modifier = Modifier) =
    androidx.compose.foundation.lazy.LazyRow(modifier, horizontalArrangement = Arrangement.spacedBy(8.dp)) {
        items(options.size) { i ->
            val (v, label) = options[i]
            val on = v == selected
            val shape = RoundedCornerShape(10.dp)
            Box(Modifier.clip(shape).background(if (on) Z.accent else Z.surface2).border(1.dp, if (on) Z.accent else Z.line, shape)
                .clickable { onSelect(v) }.padding(horizontal = 14.dp, vertical = 9.dp)) {
                Text(label, color = if (on) Color.White else Z.text, fontSize = 13.5.sp, fontWeight = if (on) FontWeight.SemiBold else FontWeight.Normal)
            }
        }
    }

@Composable
fun Pill(text: String, color: Color) =
    Row(Modifier.clip(RoundedCornerShape(20.dp)).background(color.copy(alpha = 0.14f)).padding(horizontal = 10.dp, vertical = 4.dp),
        verticalAlignment = Alignment.CenterVertically) {
        Dot(color, 6); Spacer(Modifier.width(6.dp)); Text(text, color = color, fontSize = 12.sp, fontWeight = FontWeight.Medium)
    }

val Mono = TextStyle(fontFamily = androidx.compose.ui.text.font.FontFamily.Monospace)

@Composable
fun Gap(h: Int = 12) = Spacer(Modifier.height(h.dp))
