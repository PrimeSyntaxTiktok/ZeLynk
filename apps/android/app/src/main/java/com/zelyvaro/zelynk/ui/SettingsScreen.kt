package com.zelyvaro.zelynk.ui

import android.content.Intent
import androidx.core.net.toUri
import android.provider.Settings
import androidx.appcompat.app.AppCompatDelegate
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Gamepad
import androidx.compose.material.icons.outlined.SystemUpdate
import androidx.compose.material.icons.automirrored.outlined.ViewQuilt
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.core.os.LocaleListCompat
import com.zelyvaro.zelynk.BuildConfig
import com.zelyvaro.zelynk.MainActivity
import com.zelyvaro.zelynk.Nav
import com.zelyvaro.zelynk.R
import com.zelyvaro.zelynk.Screen
import com.zelyvaro.zelynk.ZeLynkApp
import com.zelyvaro.zelynk.media.Codecs
import com.zelyvaro.zelynk.net.DeviceIdentity
import com.zelyvaro.zelynk.update.Release
import com.zelyvaro.zelynk.update.SemVer
import com.zelyvaro.zelynk.update.UpdateError
import com.zelyvaro.zelynk.update.Updater
import kotlinx.coroutines.launch
import kotlin.math.roundToInt

@Composable
fun SettingsScreen(activity: MainActivity) {
    val app = ZeLynkApp.I
    val store = app.store
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current
    val st = store.stream
    val pad = store.pad
    val inp = store.input
    var reset by remember { mutableStateOf(false) }
    val phoneCodecs = remember { Codecs.supported() }

    Column(Modifier.fillMaxSize().safeDrawingPadding().padding(horizontal = 12.dp)) {
        TopBar(stringResource(R.string.settings))
        LazyColumn(Modifier.fillMaxSize().padding(horizontal = 8.dp), contentPadding = PaddingValues(bottom = 30.dp)) {
            // ------------------------------------------------ Diffusion
            item { Section(stringResource(R.string.streaming)) }
            item {
                Card {
                    Dim(stringResource(R.string.default_quality), size = 13)
                    Gap(8)
                    Chips(com.zelyvaro.zelynk.data.Profiles.ids.map { it to profileName(it) }, st.profile, { store.setStream(st.copy(profile = it)) })
                    if (st.profile == "custom") {
                        Gap(12)
                        Dim(stringResource(R.string.resolution), size = 13); Gap(6)
                        val sizes = listOf(854 to 480, 1280 to 720, 1600 to 900, 1920 to 1080, 2560 to 1440, 3840 to 2160, 0 to 0)
                        Chips(sizes.map { (w, h) -> "$w×$h" to if (w == 0) res.getString(R.string.native_res) else "${h}p" }, "${st.width}×${st.height}",
                            { v -> val (w, h) = v.split('×').map(String::toInt); store.setStream(st.copy(width = w, height = h)) })
                        Gap(10)
                        Dim(stringResource(R.string.fps), size = 13); Gap(6)
                        Chips(listOf(30, 60, 90, 120, 144, 165).map { it to "$it" }, st.fps, { store.setStream(st.copy(fps = it)) })
                        Gap(10)
                        SliderRow(stringResource(R.string.bitrate), st.bitrate.toFloat(), 1000f..150000f, "${"%.1f".format(st.bitrate / 1000f)} Mb/s",
                            { store.setStream(st.copy(bitrate = (it / 500f).roundToInt() * 500)) })
                    }
                    Gap(10)
                    Dim(stringResource(R.string.codec), size = 13); Gap(6)
                    Chips(listOf("auto" to res.getString(R.string.auto)) + phoneCodecs.map { it to it.uppercase() }, st.codec, { store.setStream(st.copy(codec = it)) })
                    Gap(4)
                    SwitchRow(stringResource(R.string.adaptive_bitrate), st.auto, { store.setStream(st.copy(auto = it)) })
                    SwitchRow(stringResource(R.string.pc_sound), st.audio, { store.setStream(st.copy(audio = it)) })
                    SwitchRow(stringResource(R.string.stats_overlay), inp.showStats, { store.setInput(inp.copy(showStats = it)) })
                }
            }
            // ------------------------------------------------ Souris et clavier
            item { Section(stringResource(R.string.mouse_keyboard)) }
            item {
                Card {
                    Dim(stringResource(R.string.touch_mode), size = 13); Gap(6)
                    Chips(listOf("trackpad" to res.getString(R.string.trackpad), "direct" to res.getString(R.string.direct_touch)), inp.touchMode,
                        { store.setInput(inp.copy(touchMode = it)) })
                    Gap(6)
                    SliderRow(stringResource(R.string.sensitivity), inp.sensitivity, 0.5f..4f, "×${"%.1f".format(inp.sensitivity)}",
                        { store.setInput(inp.copy(sensitivity = (it * 10).roundToInt() / 10f)) })
                    SwitchRow(stringResource(R.string.capture_mouse), inp.captureMouse, { store.setInput(inp.copy(captureMouse = it)) })
                }
            }
            // ------------------------------------------------ Manettes
            item { Section(stringResource(R.string.gamepads)) }
            item {
                Card {
                    SliderRow(stringResource(R.string.left_deadzone), pad.leftDeadzone, 0f..0.4f, "${(pad.leftDeadzone * 100).roundToInt()} %",
                        { store.setPad(pad.copy(leftDeadzone = it)) })
                    SliderRow(stringResource(R.string.right_deadzone), pad.rightDeadzone, 0f..0.4f, "${(pad.rightDeadzone * 100).roundToInt()} %",
                        { store.setPad(pad.copy(rightDeadzone = it)) })
                    SliderRow(stringResource(R.string.trigger_deadzone), pad.triggerDeadzone, 0f..0.3f, "${(pad.triggerDeadzone * 100).roundToInt()} %",
                        { store.setPad(pad.copy(triggerDeadzone = it)) })
                    SwitchRow(stringResource(R.string.swap_abxy), pad.swapAbxy, { store.setPad(pad.copy(swapAbxy = it)) })
                    SwitchRow(stringResource(R.string.phone_vibrate), pad.phoneVibrate, { store.setPad(pad.copy(phoneVibrate = it)) })
                    SliderRow(stringResource(R.string.touch_opacity), pad.touchOpacity, 0.15f..1f, "${(pad.touchOpacity * 100).roundToInt()} %",
                        { store.setPad(pad.copy(touchOpacity = it)) })
                    val layouts = store.layouts().keys.toList()
                    if (layouts.isNotEmpty()) {
                        Gap(6); Dim(stringResource(R.string.touch_layout), size = 13); Gap(6)
                        Chips(listOf("default" to res.getString(R.string.layout_default)) + layouts.map { it to it }, pad.touchLayout,
                            { store.setPad(pad.copy(touchLayout = it)) })
                    }
                    Gap(10)
                    Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        Secondary(stringResource(R.string.pad_test), { Nav.go(Screen.PadTest) }, Modifier.weight(1f), Icons.Outlined.Gamepad)
                        Secondary(stringResource(R.string.layout_editor), { Nav.go(Screen.LayoutEditor) }, Modifier.weight(1f), Icons.AutoMirrored.Outlined.ViewQuilt)
                    }
                }
            }
            // ------------------------------------------------ Apparence
            item { Section(stringResource(R.string.appearance)) }
            item {
                Card {
                    Dim(stringResource(R.string.theme), size = 13); Gap(6)
                    Chips(listOf("dark" to res.getString(R.string.theme_dark), "light" to res.getString(R.string.theme_light), "system" to res.getString(R.string.theme_system)),
                        store.theme, { store.setTheme(it) })
                    Gap(12)
                    Dim(stringResource(R.string.language), size = 13); Gap(6)
                    val cur = AppCompatDelegate.getApplicationLocales().toLanguageTags().ifEmpty { "system" }.substringBefore('-')
                    Chips(listOf("system" to res.getString(R.string.theme_system), "fr" to "Français", "en" to "English"), cur, {
                        AppCompatDelegate.setApplicationLocales(if (it == "system") LocaleListCompat.getEmptyLocaleList() else LocaleListCompat.forLanguageTags(it))
                    })
                }
            }
            // ------------------------------------------------ Mises à jour
            item { Section(stringResource(R.string.updates)) }
            item { UpdateCard() }
            // ------------------------------------------------ À propos
            item { Section(stringResource(R.string.about)) }
            item {
                Card {
                    Row { Logo(44); Column(Modifier.padding(start = 12.dp)) {
                        Text("ZeLynk ${BuildConfig.VERSION_NAME}", color = Z.text, fontSize = 16.sp, fontWeight = FontWeight.SemiBold)
                        Dim("ZELYVARO · " + stringResource(R.string.slogan), size = 12)
                    } }
                    Gap(10)
                    Dim(stringResource(R.string.device_id) + " : " + DeviceIdentity.deviceId, size = 12, maxLines = 1)
                    Gap(6)
                    Row(horizontalArrangement = Arrangement.spacedBy(4.dp)) {
                        Ghost("GitHub", { ctx.startActivity(Intent(Intent.ACTION_VIEW, "https://github.com/${Updater.REPO}".toUri())) })
                        Ghost(stringResource(R.string.licenses), { ctx.startActivity(Intent(Intent.ACTION_VIEW, "https://github.com/${Updater.REPO}/blob/main/THIRD_PARTY_NOTICES.md".toUri())) })
                    }
                    Gap(4)
                    Secondary(stringResource(R.string.reset_all), { reset = true }, Modifier.fillMaxWidth(), danger = true)
                }
            }
        }
    }
    if (reset) Confirm(stringResource(R.string.reset_all), stringResource(R.string.reset_text), stringResource(R.string.reset), danger = true,
        onDismiss = { reset = false }) {
        reset = false
        app.session.disconnect(silent = true)
        store.clearAll()
        DeviceIdentity.reset()
        Nav.home()
    }
}

@Composable
private fun UpdateCard() {
    val store = ZeLynkApp.I.store
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current
    val scope = rememberCoroutineScope()
    var checking by remember { mutableStateOf(false) }
    var found by remember { mutableStateOf<Release?>(null) }
    var status by remember { mutableStateOf<String?>(null) }
    var progress by remember { mutableStateOf<Float?>(null) }

    fun check() {
        if (checking) return
        checking = true; status = null
        scope.launch {
            try {
                val r = Updater.check(store.updateChannel)
                if (r != null && SemVer.compare(r.version, BuildConfig.VERSION_NAME) > 0) found = r
                else { found = null; status = res.getString(R.string.up_to_date) }
            } catch (e: UpdateError) { status = updateErrorText(res, e.code) }
            checking = false
        }
    }
    LaunchedEffect(Unit) { if (store.autoUpdate) check() }

    Card {
        Dim(stringResource(R.string.channel), size = 13); Gap(6)
        Chips(listOf("stable" to "Stable", "beta" to "Beta", "nightly" to "Nightly"), store.updateChannel, { store.setUpdateChannel(it); found = null; status = null })
        SwitchRow(stringResource(R.string.auto_check), store.autoUpdate, { store.setAutoUpdate(it) })
        val r = found
        if (r != null) {
            Gap(4)
            Text(stringResource(R.string.update_available, r.version), color = Z.text, fontSize = 15.sp, fontWeight = FontWeight.SemiBold)
            if (r.notes.isNotBlank()) { Gap(4); Dim(r.notes.take(600), size = 12, maxLines = 10) }
            Gap(10)
            progress?.let { LinearProgressIndicator({ it }, Modifier.fillMaxWidth(), color = Z.accent, trackColor = Z.surface2); Gap(10) }
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Primary(stringResource(R.string.install), {
                    if (progress != null) return@Primary
                    if (!Updater.canInstall(ctx)) {
                        ctx.startActivity(Intent(Settings.ACTION_MANAGE_UNKNOWN_APP_SOURCES, "package:${ctx.packageName}".toUri()))
                        return@Primary
                    }
                    progress = 0f
                    scope.launch {
                        try {
                            val f = Updater.download(ctx, r) { progress = it }
                            Updater.install(ctx, f)
                        } catch (e: UpdateError) { status = updateErrorText(res, e.code) }
                        progress = null
                    }
                }, Modifier.weight(1f), Icons.Outlined.SystemUpdate)
                Secondary(stringResource(R.string.later), { store.skippedVersion = r.version; found = null }, Modifier.weight(1f))
            }
        } else {
            Gap(6)
            Secondary(stringResource(if (checking) R.string.checking else R.string.check_now), { check() }, Modifier.fillMaxWidth(), enabled = !checking)
        }
        status?.let { Gap(8); Dim(it, size = 13) }
    }
}

fun updateErrorText(res: android.content.res.Resources, code: String) = res.getString(when (code) {
    "network" -> R.string.upd_err_network
    "unsigned", "signature" -> R.string.upd_err_signature
    "hash" -> R.string.upd_err_hash
    "assets" -> R.string.upd_err_assets
    else -> R.string.err_generic
})
