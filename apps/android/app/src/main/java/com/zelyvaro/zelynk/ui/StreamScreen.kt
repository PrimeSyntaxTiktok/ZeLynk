package com.zelyvaro.zelynk.ui

import android.content.pm.ActivityInfo
import android.view.InputDevice
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.SurfaceHolder
import android.view.SurfaceView
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.aspectRatio
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.imePadding
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyRow
import androidx.compose.foundation.rememberScrollState
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.foundation.text.BasicTextField
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.verticalScroll
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Close
import androidx.compose.material.icons.outlined.Gamepad
import androidx.compose.material.icons.outlined.Insights
import androidx.compose.material.icons.outlined.Keyboard
import androidx.compose.material.icons.outlined.Menu
import androidx.compose.material.icons.outlined.Mouse
import androidx.compose.material.icons.outlined.TouchApp
import androidx.compose.material.icons.automirrored.outlined.VolumeOff
import androidx.compose.material.icons.automirrored.outlined.VolumeUp
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.Icon
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.focus.FocusRequester
import androidx.compose.ui.focus.focusRequester
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.input.pointer.PointerId
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.layout.boundsInWindow
import androidx.compose.ui.layout.onGloballyPositioned
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.platform.LocalSoftwareKeyboardController
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.TextRange
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.text.input.TextFieldValue
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import androidx.compose.ui.viewinterop.AndroidView
import com.zelyvaro.zelynk.MainActivity
import com.zelyvaro.zelynk.Nav
import com.zelyvaro.zelynk.R
import com.zelyvaro.zelynk.Screen
import com.zelyvaro.zelynk.ZeLynkApp
import com.zelyvaro.zelynk.data.Profiles
import com.zelyvaro.zelynk.input.Keys
import com.zelyvaro.zelynk.media.Codecs
import com.zelyvaro.zelynk.media.MediaPlayer
import com.zelyvaro.zelynk.net.Phase
import kotlinx.coroutines.delay
import org.json.JSONArray
import org.json.JSONObject
import kotlin.math.abs
import kotlin.math.hypot

/** Paramètres de diffusion demandés au PC, déduits du profil et des capacités du téléphone. */
fun streamRequest(profileId: String, monitor: Int, window: Long, displayHz: Int, hostCodecs: List<String>): JSONObject {
    val store = ZeLynkApp.I.store
    val custom = store.stream
    val p = if (profileId == "custom") Profiles.P(custom.width, custom.height, custom.fps, custom.bitrate, listOf("hevc", "h264"))
        else Profiles.all[profileId] ?: Profiles.all.getValue("balanced")
    val phone = Codecs.supported()
    var codecs = p.codecs.filter { it in phone && it in hostCodecs }.ifEmpty { listOf("h264") }
    if (custom.codec != "auto" && custom.codec in phone && custom.codec in hostCodecs) codecs = listOf(custom.codec) + (codecs - custom.codec)
    val fps = minOf(p.fps, maxOf(displayHz, 30))
    // Définition : on descend tant que le décodeur du téléphone ne suit pas.
    val sizes = listOf(p.w to p.h, 3840 to 2160, 2560 to 1440, 1920 to 1080, 1600 to 900, 1280 to 720, 854 to 480)
        .filter { (w, h) -> (p.w == 0 && w == 0) || (w in 1..(if (p.w == 0) 99999 else p.w) && h <= (if (p.h == 0) 99999 else p.h)) }
    val (w, h) = sizes.firstOrNull { (w, h) -> w == 0 || Codecs.supports(codecs.first(), w, h, fps) } ?: (1280 to 720)
    return JSONObject().put("monitor", monitor).put("width", w).put("height", h).put("fps", fps).put("bitrate", p.kbps)
        .put("codecs", JSONArray(codecs)).put("audio", custom.audio).put("auto", custom.auto).put("cursor", true)
        .apply { if (window != 0L) put("window", window) }
}

@Composable
fun StreamScreen(screen: Screen.Stream, activity: MainActivity) {
    val app = ZeLynkApp.I
    val s = app.session
    val store = app.store
    val pads = app.pads
    val w = s.welcome
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current
    val video = screen.mode != "pad"
    val profile = when { screen.mode == "eco" -> "eco"; screen.profile != null -> screen.profile; else -> store.stream.profile }
    var menu by remember { mutableStateOf(false) }
    var showPad by remember { mutableStateOf(screen.mode == "pad" || (screen.mode == "gaming" && !pads.hasAny())) }
    var keyboard by remember { mutableStateOf(false) }
    var muted by remember { mutableStateOf(false) }
    var stats by remember { mutableStateOf(store.input.showStats) }
    var touchMode by remember { mutableStateOf(if (screen.mode == "second") "direct" else store.input.touchMode) }
    var error by remember { mutableStateOf<String?>(null) }
    // Retour ne coupe jamais la partie : il ferme le clavier ou ouvre le menu (« Arrêter » s'y trouve).
    androidx.activity.compose.BackHandler { if (keyboard) keyboard = false else menu = !menu }
    var videoRect by remember { mutableStateOf(androidx.compose.ui.geometry.Rect.Zero) }
    val player = remember { MediaPlayer(s) }
    val touchSlot = remember { pads.freeSlot() }
    val layout = remember { TouchLayout.parse(store.layouts()[screen.layout ?: store.pad.touchLayout]) }
    val canMouse = w?.can("mouse") == true
    val canKeys = w?.can("keyboard") == true
    val canPad = w?.can("gamepad") == true && w.gamepad

    // Mise en place : plein écran, paysage, flux vidéo, manettes et entrées physiques.
    DisposableEffect(Unit) {
        activity.immersive(true)
        activity.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        s.media = player
        s.onRumble = { slot, l, sm -> pads.rumble(slot, l, sm, touchSlot) }
        if (canPad) {
            pads.sink = { slot, st -> s.gamepad(slot, st.buttons, st.lt, st.rt, st.lx, st.ly, st.rx, st.ry) }
            pads.onRemoved = { slot -> s.gamepadRemove(slot) }
        }
        if (video) {
            val hz = activity.refreshHz()
            s.startStream(streamRequest(profile, screen.monitor, screen.window, hz, w?.codecs ?: listOf("h264")))
        }
        onDispose {
            if (video) s.stopStream() else s.releaseAll()
            pads.slots.forEach { s.gamepadRemove(it) }
            s.gamepadRemove(touchSlot)
            pads.sink = null; pads.onRemoved = null
            pads.stopRumble()
            s.onRumble = null
            s.media = null
            player.release()
            activity.keyHandler = null
            activity.motionHandler = null
            activity.window.decorView.releasePointerCapture()
            activity.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
            activity.immersive(false)
        }
    }

    LaunchedEffect(Unit) {
        s.events.collect { (ev, detail) ->
            when (ev) {
                "streamError" -> error = res.getString(R.string.stream_error) + if (detail.isNotEmpty()) " ($detail)" else ""
                "denied" -> error = errorText(res, "denied")
                "audioError" -> error = res.getString(R.string.audio_error)
                "reconnected" -> error = null
            }
        }
    }
    LaunchedEffect(s.phase) { if (s.phase == Phase.Idle) Nav.home() }
    LaunchedEffect(muted) { player.muted = muted }

    // Clavier et souris physiques (USB, Bluetooth) : codes de balayage et capture du pointeur.
    val rect by rememberUpdatedState(videoRect)
    val mods = remember { mutableStateMapOf<Int, Boolean>() }
    DisposableEffect(canKeys, canMouse) {
        activity.keyHandler = handler@{ e ->
            if (e.keyCode == KeyEvent.KEYCODE_BACK || e.keyCode == KeyEvent.KEYCODE_VOLUME_UP || e.keyCode == KeyEvent.KEYCODE_VOLUME_DOWN) {
                if (e.keyCode == KeyEvent.KEYCODE_BACK && e.action == KeyEvent.ACTION_UP && e.source and InputDevice.SOURCE_MOUSE == InputDevice.SOURCE_MOUSE) {
                    s.mouseButton(2, false); return@handler true // bouton droit de certaines souris
                }
                if (e.keyCode == KeyEvent.KEYCODE_BACK && e.action == KeyEvent.ACTION_DOWN && e.source and InputDevice.SOURCE_MOUSE == InputDevice.SOURCE_MOUSE) {
                    s.mouseButton(2, true); return@handler true
                }
                if (e.keyCode == KeyEvent.KEYCODE_BACK && e.action == KeyEvent.ACTION_UP) menu = !menu
                return@handler e.keyCode == KeyEvent.KEYCODE_BACK
            }
            if (!canKeys || e.repeatCount > 0 && e.action == KeyEvent.ACTION_DOWN && Keys.isModifier(Keys.scanFor(e))) return@handler canKeys
            val scan = Keys.scanFor(e)
            if (scan == 0) return@handler false
            when (e.action) {
                KeyEvent.ACTION_DOWN -> s.key(scan, true)
                KeyEvent.ACTION_UP -> s.key(scan, false)
            }
            true
        }
        val decor = activity.window.decorView
        decor.setOnCapturedPointerListener { _, ev ->
            if (!canMouse) return@setOnCapturedPointerListener false
            when (ev.actionMasked) {
                MotionEvent.ACTION_MOVE, MotionEvent.ACTION_HOVER_MOVE -> s.mouseMove(ev.x.toInt(), ev.y.toInt())
                MotionEvent.ACTION_BUTTON_PRESS -> s.mouseButton(btn(ev.actionButton), true)
                MotionEvent.ACTION_BUTTON_RELEASE -> s.mouseButton(btn(ev.actionButton), false)
                MotionEvent.ACTION_SCROLL -> s.wheel((ev.getAxisValue(MotionEvent.AXIS_VSCROLL) * 120).toInt(), (ev.getAxisValue(MotionEvent.AXIS_HSCROLL) * 120).toInt())
            }
            true
        }
        activity.motionHandler = handler@{ ev ->
            if (!canMouse || ev.source and InputDevice.SOURCE_MOUSE != InputDevice.SOURCE_MOUSE) return@handler false
            // Souris détectée : on capture le pointeur (mouvements relatifs, idéal pour les jeux).
            if (store.input.captureMouse && !decor.hasPointerCapture()) { decor.requestPointerCapture(); return@handler true }
            val r = rect
            when (ev.actionMasked) {
                MotionEvent.ACTION_HOVER_MOVE, MotionEvent.ACTION_MOVE -> if (r.width > 0) s.mouseAbs((ev.rawX - r.left) / r.width, (ev.rawY - r.top) / r.height)
                MotionEvent.ACTION_BUTTON_PRESS -> s.mouseButton(btn(ev.actionButton), true)
                MotionEvent.ACTION_BUTTON_RELEASE -> s.mouseButton(btn(ev.actionButton), false)
                MotionEvent.ACTION_SCROLL -> s.wheel((ev.getAxisValue(MotionEvent.AXIS_VSCROLL) * 120).toInt(), (ev.getAxisValue(MotionEvent.AXIS_HSCROLL) * 120).toInt())
                else -> return@handler false
            }
            true
        }
        onDispose { decor.setOnCapturedPointerListener(null) }
    }

    Box(Modifier.fillMaxSize().background(Color.Black)) {
        // Vidéo, cadrée sans déformation.
        if (video) {
            val info = s.streamInfo
            val ratio = if (info != null && info.height > 0) info.width.toFloat() / info.height else 16f / 9f
            Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) {
                AndroidView({ c ->
                    SurfaceView(c).apply {
                        holder.addCallback(object : SurfaceHolder.Callback {
                            override fun surfaceCreated(h: SurfaceHolder) = player.setSurface(h.surface)
                            override fun surfaceChanged(h: SurfaceHolder, f: Int, wd: Int, ht: Int) = Unit
                            override fun surfaceDestroyed(h: SurfaceHolder) = player.setSurface(null)
                        })
                    }
                }, Modifier.aspectRatio(ratio).onGloballyPositioned { videoRect = it.boundsInWindow() })
            }
            if (info == null && error == null) Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { CircularProgressIndicator(color = Z.accent2) }
        } else {
            Column(Modifier.fillMaxSize().padding(top = 28.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                Text(stringResource(R.string.mode_pad), color = Z.text, fontSize = 18.sp, fontWeight = FontWeight.SemiBold)
                Dim(w?.hostName ?: "", size = 13)
                val live = pads.live
                if (live.isNotEmpty()) { Gap(6); Dim(live.values.joinToString(" · ") { it.first }, size = 12) }
            }
        }

        // Souris tactile (pavé tactile ou toucher direct) sous la manette tactile.
        val mouseLayer = if (canMouse && video) Modifier.mouseGestures(touchMode, store.input.sensitivity, rect, s, onThreeFingers = { keyboard = !keyboard }) else Modifier
        Box(Modifier.fillMaxSize().then(mouseLayer)) {
            if (showPad && canPad) TouchPad(layout, store.pad.touchOpacity, onState = { st -> s.gamepad(touchSlot, st.buttons, st.lt, st.rt, st.lx, st.ly, st.rx, st.ry) })
        }

        if (stats && video) StatsHud(Modifier.align(Alignment.TopStart).padding(12.dp))
        error?.let {
            Text(it, color = Color.White, fontSize = 13.sp, modifier = Modifier.align(Alignment.TopCenter).padding(top = 14.dp)
                .clip(RoundedCornerShape(10.dp)).background(Z.err.copy(alpha = 0.85f)).clickable { error = null }.padding(horizontal = 14.dp, vertical = 8.dp))
        }
        if (s.phase == Phase.Reconnecting) Text(stringResource(R.string.reconnecting), color = Color.White, fontSize = 13.sp,
            modifier = Modifier.align(Alignment.Center).clip(RoundedCornerShape(10.dp)).background(Color(0xCC101521)).padding(14.dp))

        // Bouton de menu discret, en haut au centre.
        Box(Modifier.align(Alignment.TopCenter).padding(top = 4.dp).size(46.dp, 26.dp).clip(RoundedCornerShape(0.dp, 0.dp, 12.dp, 12.dp))
            .background(Color(0x55101521)).clickable { menu = !menu }, contentAlignment = Alignment.Center) {
            Icon(Icons.Outlined.Menu, stringResource(R.string.menu), Modifier.size(18.dp), tint = Color.White.copy(alpha = 0.8f))
        }

        if (keyboard && canKeys) KeyboardBar(mods, Modifier.align(Alignment.BottomCenter)) { keyboard = false }

        if (menu) StreamMenu(
            video = video, showPad = showPad, canPad = canPad, canMouse = canMouse, canKeys = canKeys, touchMode = touchMode, stats = stats, muted = muted,
            profile = profile,
            onPad = { showPad = !showPad }, onKeyboard = { keyboard = true; menu = false },
            onTouchMode = { touchMode = if (touchMode == "trackpad") "direct" else "trackpad"; store.setInput(store.input.copy(touchMode = touchMode)) },
            onStats = { stats = !stats; store.setInput(store.input.copy(showStats = stats)) },
            onMute = { muted = !muted },
            onProfile = { id ->
                val hz = activity.refreshHz()
                val req = streamRequest(id, s.streamInfo?.monitor ?: screen.monitor, screen.window, hz, w?.codecs ?: listOf("h264"))
                s.startStream(req)
                menu = false
            },
            onClose = { menu = false },
            onQuit = { menu = false; Nav.back() },
        )
    }
}

private fun btn(actionButton: Int) = when (actionButton) {
    MotionEvent.BUTTON_SECONDARY -> 2; MotionEvent.BUTTON_TERTIARY -> 3; MotionEvent.BUTTON_BACK -> 4; MotionEvent.BUTTON_FORWARD -> 5; else -> 1
}

/**
 * Gestes de souris : pavé tactile (glisser = déplacer, toucher = clic, deux doigts = clic droit / défilement,
 * appui long = glisser-déposer) ou toucher direct (le doigt place le curseur). Trois doigts : clavier.
 */
private fun Modifier.mouseGestures(mode: String, sens: Float, rect: androidx.compose.ui.geometry.Rect, s: com.zelyvaro.zelynk.net.Session, onThreeFingers: () -> Unit) =
    pointerInput(mode, sens, rect) {
        val slop = viewConfiguration.touchSlop
        awaitEachGesture {
            val first = awaitFirstDown(requireUnconsumed = true)
            val t0 = first.uptimeMillis
            val start = first.position
            var last = first.position
            var moved = false
            var maxFingers = 1
            var dragging = false
            var leftDown = false
            var accX = 0f; var accY = 0f; var scrollAcc = 0f
            val ids = mutableSetOf<PointerId>(first.id)
            fun abs(p: Offset) = s.mouseAbs(p.x / size.width, p.y / size.height)
            if (mode == "direct") abs(first.position)
            do {
                val ev = awaitPointerEvent()
                val active = ev.changes.filter { it.pressed && !it.isConsumed }
                ev.changes.filter { it.pressed }.forEach { ids.add(it.id) }
                maxFingers = maxOf(maxFingers, active.size)
                val now = ev.changes.firstOrNull()?.uptimeMillis ?: t0
                if (active.size >= 2) {
                    // Deux doigts : défilement vertical.
                    val dy = active.map { it.position.y - it.previousPosition.y }.average().toFloat()
                    scrollAcc += dy
                    if (abs(scrollAcc) > 18f) { s.wheel((scrollAcc / 18f).toInt() * 40); scrollAcc %= 18f; moved = true }
                    active.forEach { it.consume() }
                } else if (active.size == 1) {
                    val c = active[0]
                    val p = c.position
                    if (!moved && hypot(p.x - start.x, p.y - start.y) > slop) moved = true
                    if (!moved && !dragging && now - t0 > 550 && maxFingers == 1) {
                        // Appui long : glisser-déposer (pavé) ou clic droit (direct).
                        dragging = true
                        if (mode == "trackpad") { s.mouseButton(1, true); leftDown = true } else { s.mouseButton(2, true); s.mouseButton(2, false) }
                    }
                    if (moved) {
                        if (mode == "direct") {
                            if (!leftDown && !dragging) { s.mouseButton(1, true); leftDown = true }
                            abs(p)
                        } else {
                            accX += (p.x - last.x) * sens; accY += (p.y - last.y) * sens
                            val dx = accX.toInt(); val dy = accY.toInt()
                            if (dx != 0 || dy != 0) { s.mouseMove(dx, dy); accX -= dx; accY -= dy }
                        }
                    }
                    last = p
                    c.consume()
                }
            } while (ev.changes.any { it.pressed })
            if (leftDown) s.mouseButton(1, false)
            else if (!moved && !dragging) when (maxFingers) {
                1 -> { if (mode == "direct") abs(start); s.mouseButton(1, true); s.mouseButton(1, false) }
                2 -> { s.mouseButton(2, true); s.mouseButton(2, false) }
                else -> onThreeFingers()
            }
        }
    }

@Composable
private fun StatsHud(modifier: Modifier) {
    val s = ZeLynkApp.I.session
    var tick by remember { mutableIntStateOf(0) }
    LaunchedEffect(Unit) { while (true) { delay(1000); tick++ } }
    val i = s.streamInfo ?: return
    val hs = s.hostStats
    val lines = listOf(
        "${i.width}×${i.height} · ${i.codec.uppercase()} · ${i.encoder}",
        "${s.clientFps} / ${i.fps} i/s · ${"%.1f".format(s.clientKbps / 1000.0)} Mb/s" + (hs?.optInt("bitrate")?.let { " (${it / 1000} max)" } ?: ""),
        "RTT ${s.rttMs?.let { "%.0f".format(it) } ?: "—"} ms · ${stringResource(R.string.decode)} ${"%.1f".format(s.decodeMs)} ms",
        "${stringResource(R.string.dropped)} ${s.framesDropped}" + (hs?.let { " · PC ${it.optInt("fps")} i/s" } ?: ""),
    )
    @Suppress("UNUSED_EXPRESSION") tick
    Column(modifier.clip(RoundedCornerShape(10.dp)).background(Color(0xB0080B12)).padding(horizontal = 10.dp, vertical = 7.dp)) {
        lines.forEach { Text(it, color = Color.White, fontSize = 11.sp, style = Mono) }
    }
}

@Composable
private fun KeyboardBar(mods: MutableMap<Int, Boolean>, modifier: Modifier, onClose: () -> Unit) {
    val s = ZeLynkApp.I.session
    val focus = remember { FocusRequester() }
    val kb = LocalSoftwareKeyboardController.current
    // Champ sentinelle : le clavier du téléphone y écrit, chaque ajout part au PC puis le champ se vide.
    val sentinel = " "
    var field by remember { mutableStateOf(TextFieldValue(sentinel, TextRange(1))) }
    var fkeys by remember { mutableStateOf(false) }
    LaunchedEffect(Unit) { focus.requestFocus(); kb?.show() }

    fun tap(scan: Int) {
        val held = mods.filterValues { it }.keys
        held.forEach { s.key(it, true) }
        s.key(scan, true); s.key(scan, false)
        held.forEach { s.key(it, false) }
        mods.clear()
    }
    fun typed(t: String) {
        if (mods.values.any { it }) {
            // Raccourci (Ctrl+C…) : on envoie la touche physique correspondante avec les modificateurs.
            for (ch in t) {
                val code = KeyEvent.keyCodeFromString("KEYCODE_" + ch.uppercaseChar())
                val scan = Keys.scanFor(KeyEvent(KeyEvent.ACTION_DOWN, code))
                if (scan != 0) tap(scan) else s.text(ch.toString())
            }
        } else s.text(t)
    }

    Column(modifier.fillMaxWidth().imePadding().background(Color(0xE6101521)).padding(6.dp)) {
        BasicTextField(field, { v ->
            val txt = v.text
            when {
                txt.isEmpty() -> tap(Keys.BACKSPACE)
                txt.length > 1 -> typed(txt.substring(1).replace("\n", ""))
            }
            if (txt.contains('\n')) tap(Keys.ENTER)
            field = TextFieldValue(sentinel, TextRange(1))
        }, Modifier.size(1.dp).focusRequester(focus),
            keyboardOptions = KeyboardOptions(keyboardType = KeyboardType.Password, imeAction = ImeAction.Send, autoCorrectEnabled = false),
            keyboardActions = KeyboardActions(onSend = { tap(Keys.ENTER) }))
        LazyRow(horizontalArrangement = Arrangement.spacedBy(6.dp), contentPadding = PaddingValues(horizontal = 2.dp)) {
            val keys = if (fkeys) (1..12).map { "F$it" to Keys.f(it) } else listOf(
                "Esc" to Keys.ESC, "Tab" to Keys.TAB, "Ctrl" to Keys.LCTRL, "Alt" to Keys.LALT, "Maj" to Keys.LSHIFT, "Win" to Keys.LWIN,
                "←" to Keys.LEFT, "↑" to Keys.UP, "↓" to Keys.DOWN, "→" to Keys.RIGHT, "Suppr" to Keys.DELETE, "Début" to Keys.HOME,
                "Fin" to Keys.END, "PgPréc" to Keys.PAGE_UP, "PgSuiv" to Keys.PAGE_DOWN, "Impr" to Keys.PRINT)
            item { KeyCap(if (fkeys) "abc" else "F1–12", false) { fkeys = !fkeys } }
            items(keys.size) { i ->
                val (label, scan) = keys[i]
                val isMod = Keys.isModifier(scan)
                KeyCap(label, mods[scan] == true) { if (isMod) mods[scan] = mods[scan] != true else tap(scan) }
            }
            item { KeyCap("✕", false) { kb?.hide(); onClose() } }
        }
    }
}

@Composable
private fun KeyCap(label: String, on: Boolean, onClick: () -> Unit) =
    Box(Modifier.height(40.dp).clip(RoundedCornerShape(8.dp)).background(if (on) Z.accent else Color(0xFF1B2436)).clickable(onClick = onClick)
        .padding(horizontal = 12.dp), contentAlignment = Alignment.Center) {
        Text(label, color = Color.White, fontSize = 13.sp, fontWeight = FontWeight.Medium)
    }

@Composable
private fun StreamMenu(
    video: Boolean, showPad: Boolean, canPad: Boolean, canMouse: Boolean, canKeys: Boolean, touchMode: String, stats: Boolean, muted: Boolean, profile: String,
    onPad: () -> Unit, onKeyboard: () -> Unit, onTouchMode: () -> Unit, onStats: () -> Unit, onMute: () -> Unit, onProfile: (String) -> Unit,
    onClose: () -> Unit, onQuit: () -> Unit,
) {
    var current by remember { mutableStateOf(profile) }
    Box(Modifier.fillMaxSize().background(Color(0x99000000)).clickable(onClick = onClose), contentAlignment = Alignment.Center) {
        Column(Modifier.width(520.dp).clip(RoundedCornerShape(18.dp)).background(Z.surface).clickable(enabled = false) {}
            .verticalScroll(rememberScrollState()).padding(18.dp)) {
            Row(verticalAlignment = Alignment.CenterVertically) {
                Text(stringResource(R.string.menu), color = Z.text, fontSize = 18.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.weight(1f))
                Icon(Icons.Outlined.Close, null, Modifier.clickable(onClick = onClose).padding(4.dp), tint = Z.dim)
            }
            Gap(12)
            Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                if (canKeys) MenuTile(Icons.Outlined.Keyboard, stringResource(R.string.keyboard), false, Modifier.weight(1f), onKeyboard)
                if (canPad) MenuTile(Icons.Outlined.Gamepad, stringResource(R.string.touch_pad), showPad, Modifier.weight(1f), onPad)
                if (canMouse && video) MenuTile(if (touchMode == "trackpad") Icons.Outlined.Mouse else Icons.Outlined.TouchApp,
                    stringResource(if (touchMode == "trackpad") R.string.trackpad else R.string.direct_touch), false, Modifier.weight(1f), onTouchMode)
                if (video) MenuTile(Icons.Outlined.Insights, stringResource(R.string.stats), stats, Modifier.weight(1f), onStats)
                if (video) MenuTile(if (muted) Icons.AutoMirrored.Outlined.VolumeOff else Icons.AutoMirrored.Outlined.VolumeUp, stringResource(R.string.sound), !muted, Modifier.weight(1f), onMute)
            }
            if (video) {
                Section(stringResource(R.string.quality))
                Chips(Profiles.ids.filter { it != "custom" }.map { it to profileName(it) }, current, { current = it; onProfile(it) })
            }
            Gap(18)
            Secondary(stringResource(R.string.stop_stream), onQuit, Modifier.fillMaxWidth(), danger = true)
        }
    }
}

@Composable
private fun MenuTile(icon: ImageVector, label: String, on: Boolean, modifier: Modifier, onClick: () -> Unit) =
    Column(modifier.clip(RoundedCornerShape(12.dp)).background(if (on) Z.accent.copy(alpha = 0.18f) else Z.surface2).clickable(onClick = onClick)
        .padding(vertical = 12.dp), horizontalAlignment = Alignment.CenterHorizontally) {
        Icon(icon, null, tint = if (on) Z.accent2 else Z.text)
        Spacer(Modifier.height(6.dp))
        Text(label, color = Z.text, fontSize = 11.5.sp, maxLines = 1)
    }

