package com.zelyvaro.zelynk.ui

import android.content.ClipData
import android.content.ClipboardManager
import android.content.Context
import android.graphics.BitmapFactory
import android.provider.OpenableColumns
import android.util.Base64
import androidx.activity.compose.rememberLauncherForActivityResult
import androidx.activity.result.contract.ActivityResultContracts
import androidx.compose.foundation.Image
import androidx.compose.foundation.background
import androidx.compose.foundation.clickable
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
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.lazy.grid.GridCells
import androidx.compose.foundation.lazy.grid.GridItemSpan
import androidx.compose.foundation.lazy.grid.LazyVerticalGrid
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Bedtime
import androidx.compose.material.icons.outlined.ContentPaste
import androidx.compose.material.icons.outlined.CopyAll
import androidx.compose.material.icons.outlined.DesktopWindows
import androidx.compose.material.icons.outlined.Gamepad
import androidx.compose.material.icons.outlined.Keyboard
import androidx.compose.material.icons.outlined.Lock
import androidx.compose.material.icons.outlined.Mouse
import androidx.compose.material.icons.outlined.PowerSettingsNew
import androidx.compose.material.icons.outlined.RestartAlt
import androidx.compose.material.icons.outlined.Search
import androidx.compose.material.icons.automirrored.outlined.Send
import androidx.compose.material.icons.outlined.SettingsRemote
import androidx.compose.material.icons.outlined.SportsEsports
import androidx.compose.material.icons.outlined.Star
import androidx.compose.material.icons.outlined.StarBorder
import androidx.compose.material.icons.outlined.UploadFile
import androidx.compose.material.icons.outlined.VideoLibrary
import androidx.compose.material.icons.automirrored.outlined.ViewQuilt
import androidx.compose.material.icons.outlined.DataSaverOn
import androidx.compose.material.icons.automirrored.outlined.VolumeOff
import androidx.compose.material.icons.automirrored.outlined.VolumeUp
import androidx.compose.material.icons.outlined.FastForward
import androidx.compose.material.icons.outlined.FastRewind
import androidx.compose.material.icons.outlined.PlayArrow
import androidx.compose.material.icons.outlined.Stop
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.LinearProgressIndicator
import androidx.compose.material3.NavigationBar
import androidx.compose.material3.NavigationBarItem
import androidx.compose.material3.NavigationBarItemDefaults
import androidx.compose.material3.Slider
import androidx.compose.material3.SliderDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.saveable.rememberSaveable
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.graphics.ImageBitmap
import androidx.compose.ui.graphics.asImageBitmap
import androidx.compose.ui.graphics.vector.ImageVector
import androidx.compose.ui.layout.ContentScale
import androidx.compose.ui.platform.LocalContext
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.style.TextOverflow
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.zelyvaro.zelynk.Nav
import com.zelyvaro.zelynk.R
import com.zelyvaro.zelynk.Screen
import com.zelyvaro.zelynk.ZeLynkApp
import com.zelyvaro.zelynk.data.Profiles
import com.zelyvaro.zelynk.net.Phase
import com.zelyvaro.zelynk.net.ZlError
import com.zelyvaro.zelynk.net.objects
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import org.json.JSONArray
import org.json.JSONObject

data class Game(val id: String, val name: String, val platform: String, val favorite: Boolean, val hasBanner: Boolean, val hasCover: Boolean,
                val profile: String, val layout: String, val lastPlayed: String)

/** Images des jeux gardées en mémoire pendant la session. */
private val artCache = mutableStateMapOf<String, ImageBitmap?>()

@Composable
fun HostScreen() {
    val app = ZeLynkApp.I
    val s = app.session
    val w = s.welcome
    var tab by rememberSaveable { mutableIntStateOf(0) }

    // Session fermée (PC arrêté, révocation…) : retour à l'accueil, l'erreur y est affichée.
    LaunchedEffect(s.phase) { if (s.phase == Phase.Idle) Nav.home() }
    if (w == null) return

    Column(Modifier.fillMaxSize().safeDrawingPadding()) {
        Row(Modifier.fillMaxWidth().padding(start = 20.dp, end = 8.dp, top = 12.dp, bottom = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            Column(Modifier.weight(1f)) {
                Text(w.hostName, color = Z.text, fontSize = 22.sp, fontWeight = FontWeight.SemiBold, maxLines = 1, overflow = TextOverflow.Ellipsis)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Dot(if (s.phase == Phase.Connected) Z.ok else Z.warn, 7)
                    Spacer(Modifier.width(6.dp))
                    Dim(listOfNotNull(s.address, s.rttMs?.let { "%.0f ms".format(it) }).joinToString(" · "), size = 12, maxLines = 1)
                }
            }
            Secondary(stringResource(R.string.disconnect), { s.disconnect(); Nav.home() }, danger = true)
        }
        Box(Modifier.weight(1f)) {
            when (tab) {
                0 -> PlayTab()
                1 -> LibraryTab()
                else -> RemoteTab()
            }
        }
        NavigationBar(containerColor = Z.surface, tonalElevation = 0.dp) {
            val items = listOf(Triple(R.string.tab_play, Icons.Outlined.SportsEsports, 0), Triple(R.string.tab_library, Icons.Outlined.VideoLibrary, 1),
                Triple(R.string.tab_remote, Icons.Outlined.SettingsRemote, 2))
            for ((label, icon, i) in items) NavigationBarItem(tab == i, { tab = i }, { Icon(icon, null) }, label = { Text(stringResource(label)) },
                colors = NavigationBarItemDefaults.colors(selectedIconColor = Z.accent2, selectedTextColor = Z.accent2, indicatorColor = Z.accent.copy(alpha = 0.14f),
                    unselectedIconColor = Z.dim, unselectedTextColor = Z.dim))
        }
    }
}

// ----------------------------------------------------------------------- Jouer

private data class Mode(val id: String, val title: Int, val icon: ImageVector)

@Composable
private fun PlayTab() {
    val app = ZeLynkApp.I
    val s = app.session
    val w = s.welcome ?: return
    val store = app.store
    var monitor by rememberSaveable { mutableIntStateOf(w.monitors.firstOrNull { it.primary }?.index ?: 0) }
    var window by remember { mutableStateOf<Pair<Long, String>?>(null) }
    var windows by remember { mutableStateOf<List<JSONObject>?>(null) }
    val scope = rememberCoroutineScope()
    val modes = listOf(
        Mode("gaming", R.string.mode_gaming, Icons.Outlined.SportsEsports),
        Mode("desktop", R.string.mode_desktop, Icons.Outlined.Mouse),
        Mode("pad", R.string.mode_pad, Icons.Outlined.Gamepad),
        Mode("second", R.string.mode_second, Icons.Outlined.DesktopWindows),
        Mode("eco", R.string.mode_eco, Icons.Outlined.DataSaverOn),
    )

    LazyColumn(Modifier.fillMaxSize().padding(horizontal = 20.dp), contentPadding = PaddingValues(bottom = 20.dp)) {
        if (!w.can("view")) item { Gap(8); Card { Text(stringResource(R.string.perm_view_off), color = Z.warn, fontSize = 14.sp) } }
        item { Section(stringResource(R.string.source)) }
        item {
            val opts = w.monitors.map { m -> m.index to "${m.name.ifEmpty { "#${m.index + 1}" }} · ${m.width}×${m.height}" }
            Chips(opts, if (window == null) monitor else -99, { monitor = it; window = null })
            Gap(8)
            Row(verticalAlignment = Alignment.CenterVertically) {
                Ghost(window?.second?.let { stringResource(R.string.window_selected, it) } ?: stringResource(R.string.pick_window), {
                    scope.launch { windows = try { s.request("windows").optJSONArray("data")?.objects() ?: emptyList() } catch (e: ZlError) { emptyList() } }
                })
                if (window != null) Ghost(stringResource(R.string.full_screen), { window = null }, color = Z.dim)
            }
        }
        item { Section(stringResource(R.string.quality)) }
        item {
            Chips(Profiles.ids.map { it to profileName(it) }, store.stream.profile, { store.setStream(store.stream.copy(profile = it)) })
        }
        item { Section(stringResource(R.string.modes)) }
        items(modes.size) { i ->
            val m = modes[i]
            Card(Modifier.fillMaxWidth().padding(bottom = 10.dp), onClick = {
                if (!w.can("view") && m.id != "pad") return@Card
                Nav.go(Screen.Stream(m.id, monitor = if (window == null) monitor else -1, window = window?.first ?: 0))
            }) {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    IconTile(m.icon)
                    Spacer(Modifier.width(14.dp))
                    Column(Modifier.weight(1f)) {
                        Text(stringResource(m.title), color = Z.text, fontSize = 16.sp, fontWeight = FontWeight.Medium)
                        Dim(stringResource(modeSub(m.id)), size = 12.5.toInt())
                    }
                }
            }
        }
    }

    windows?.let { list ->
        androidx.compose.material3.AlertDialog({ windows = null }, containerColor = Z.surface,
            title = { Text(stringResource(R.string.pick_window), color = Z.text) },
            text = {
                LazyColumn(Modifier.height(380.dp)) {
                    items(list.size) { i ->
                        val o = list[i]
                        Column(Modifier.fillMaxWidth().clickable { window = o.optLong("handle") to o.optString("title"); windows = null }.padding(vertical = 10.dp)) {
                            Text(o.optString("title"), color = Z.text, maxLines = 1, overflow = TextOverflow.Ellipsis)
                            Dim("${o.optString("process")} · ${o.optInt("width")}×${o.optInt("height")}", size = 12)
                        }
                    }
                }
            },
            confirmButton = { Ghost(stringResource(R.string.cancel), { windows = null }, color = Z.dim) })
    }
}

private fun modeSub(id: String) = when (id) {
    "gaming" -> R.string.mode_gaming_sub; "desktop" -> R.string.mode_desktop_sub; "pad" -> R.string.mode_pad_sub
    "second" -> R.string.mode_second_sub; else -> R.string.mode_eco_sub
}

@Composable
fun profileName(id: String): String = stringResource(when (id) {
    "eco" -> R.string.profile_eco; "4g" -> R.string.profile_4g; "wifi_weak" -> R.string.profile_wifi_weak; "5g" -> R.string.profile_5g
    "competitive" -> R.string.profile_competitive; "balanced" -> R.string.profile_balanced; "high" -> R.string.profile_high
    "max" -> R.string.profile_max; else -> R.string.profile_custom
})

// ----------------------------------------------------------------------- Bibliothèque

@Composable
private fun LibraryTab() {
    val s = ZeLynkApp.I.session
    var games by remember { mutableStateOf<List<Game>?>(null) }
    var query by rememberSaveable { mutableStateOf("") }
    var favOnly by rememberSaveable { mutableStateOf(false) }
    var error by remember { mutableStateOf<String?>(null) }
    var selected by remember { mutableStateOf<Game?>(null) }
    val scope = rememberCoroutineScope()
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current

    LaunchedEffect(Unit) {
        try {
            val a = s.request("library").optJSONArray("data") ?: JSONArray()
            games = a.objects().map { o -> Game(o.optString("id"), o.optString("name"), o.optString("platform"), o.optBoolean("favorite"),
                o.optBoolean("banner"), o.optBoolean("cover"), o.optString("profile"), o.optString("layout"), o.optString("lastPlayed")) }
        } catch (e: ZlError) { error = errorText(res, e.code); games = emptyList() }
    }

    val list = games
    Column(Modifier.fillMaxSize().padding(horizontal = 16.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            Field(query, { query = it }, stringResource(R.string.search), modifier = Modifier.weight(1f).padding(vertical = 6.dp))
            IconButton({ favOnly = !favOnly }) { Icon(if (favOnly) Icons.Outlined.Star else Icons.Outlined.StarBorder, null, tint = if (favOnly) Z.warn else Z.dim) }
        }
        when {
            list == null -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { androidx.compose.material3.CircularProgressIndicator(color = Z.accent2) }
            error != null -> Text(error!!, color = Z.err, modifier = Modifier.padding(8.dp))
            list.isEmpty() -> Box(Modifier.fillMaxSize(), contentAlignment = Alignment.Center) { Dim(stringResource(R.string.library_empty), size = 14) }
            else -> {
                val shown = list.filter { (!favOnly || it.favorite) && (query.isBlank() || it.name.contains(query.trim(), true)) }
                    .sortedWith(compareByDescending<Game> { it.favorite }.thenByDescending { it.lastPlayed }.thenBy { it.name.lowercase() })
                LazyVerticalGrid(GridCells.Adaptive(160.dp), Modifier.fillMaxSize(), horizontalArrangement = Arrangement.spacedBy(10.dp),
                    verticalArrangement = Arrangement.spacedBy(10.dp), contentPadding = PaddingValues(bottom = 16.dp)) {
                    items(shown.size) { i -> GameTile(shown[i]) { selected = shown[i] } }
                    if (shown.isEmpty()) item(span = { GridItemSpan(maxLineSpan) }) { Dim(stringResource(R.string.no_result), Modifier.padding(20.dp)) }
                }
            }
        }
    }

    selected?.let { g ->
        androidx.compose.material3.AlertDialog({ selected = null }, containerColor = Z.surface,
            title = { Text(g.name, color = Z.text) },
            text = {
                Column {
                    Dim(platformName(g.platform), size = 13)
                    if (g.profile.isNotEmpty()) Dim(stringResource(R.string.quality) + " : " + profileName(g.profile), size = 13)
                }
            },
            confirmButton = {
                Ghost(stringResource(R.string.launch_play), {
                    selected = null
                    scope.launch {
                        try {
                            s.request("launch", JSONObject().put("id", g.id))
                            Nav.go(Screen.Stream("gaming", profile = g.profile.ifEmpty { null }, layout = g.layout.ifEmpty { null }))
                        } catch (e: ZlError) { error = errorText(res, e.code) }
                    }
                })
            },
            dismissButton = {
                Row {
                    Ghost(stringResource(if (g.favorite) R.string.unfavorite else R.string.favorite), {
                        scope.launch {
                            try {
                                s.request("favorite", JSONObject().put("id", g.id).put("value", !g.favorite))
                                games = games?.map { if (it.id == g.id) it.copy(favorite = !g.favorite) else it }
                            } catch (_: ZlError) { }
                        }
                        selected = null
                    }, color = Z.dim)
                    Ghost(stringResource(R.string.launch_only), {
                        selected = null
                        scope.launch { try { s.request("launch", JSONObject().put("id", g.id)) } catch (e: ZlError) { error = errorText(res, e.code) } }
                    }, color = Z.dim)
                }
            })
    }
}

@Composable
private fun GameTile(g: Game, onClick: () -> Unit) {
    val s = ZeLynkApp.I.session
    val kind = if (g.hasBanner) "banner" else "icon"
    val key = g.id + kind
    LaunchedEffect(key) {
        if (artCache.containsKey(key)) return@LaunchedEffect
        artCache[key] = null
        val b64 = try { s.request("art", JSONObject().put("id", g.id).put("kind", kind)).optString("data") } catch (e: ZlError) { "" }
        if (b64.isNotEmpty() && b64 != "null") artCache[key] = withContext(Dispatchers.Default) {
            val bytes = Base64.decode(b64, Base64.DEFAULT)
            BitmapFactory.decodeByteArray(bytes, 0, bytes.size)?.asImageBitmap()
        }
    }
    val img = artCache[key]
    Card(onClick = onClick, padding = PaddingValues(0.dp)) {
        Box(Modifier.fillMaxWidth().aspectRatio(460f / 215f).background(Z.surface2), contentAlignment = Alignment.Center) {
            if (img != null) Image(img, null, Modifier.then(if (g.hasBanner) Modifier.fillMaxSize() else Modifier.size(48.dp)),
                contentScale = if (g.hasBanner) ContentScale.Crop else ContentScale.Fit)
            if (g.favorite) Icon(Icons.Outlined.Star, null, Modifier.align(Alignment.TopEnd).padding(6.dp).size(18.dp), tint = Z.warn)
        }
        Column(Modifier.padding(horizontal = 12.dp, vertical = 10.dp)) {
            Text(g.name, color = Z.text, fontSize = 14.sp, fontWeight = FontWeight.Medium, maxLines = 1, overflow = TextOverflow.Ellipsis)
            Dim(platformName(g.platform), size = 12, maxLines = 1)
        }
    }
}

fun platformName(id: String) = when (id) {
    "steam" -> "Steam"; "epic" -> "Epic Games"; "gog" -> "GOG"; "ubisoft" -> "Ubisoft Connect"; "xbox" -> "Xbox"
    "ea" -> "EA app"; "battlenet" -> "Battle.net"; "riot" -> "Riot"; "rockstar" -> "Rockstar Games"; "bethesda" -> "Bethesda"
    else -> "—"
}

// ----------------------------------------------------------------------- Télécommande

@Composable
private fun RemoteTab() {
    val ctx = LocalContext.current
    val res = androidx.compose.ui.platform.LocalResources.current
    val s = ZeLynkApp.I.session
    val w = s.welcome ?: return
    val scope = rememberCoroutineScope()
    var volume by remember { mutableStateOf<Float?>(null) }
    var muted by remember { mutableStateOf(false) }
    var msg by remember { mutableStateOf<String?>(null) }
    var power by remember { mutableStateOf<String?>(null) }
    var text by remember { mutableStateOf("") }
    var upload by remember { mutableStateOf<Float?>(null) }

    fun run(block: suspend () -> Unit) = scope.launch {
        try { block() } catch (e: ZlError) { msg = errorText(res, e.code) }
    }
    fun media(a: String) = run { s.request("media", JSONObject().put("action", a)) }

    LaunchedEffect(Unit) {
        try {
            val d = s.request("volume.get").optJSONObject("data")
            volume = d?.optDouble("level")?.toFloat(); muted = d?.optBoolean("muted") == true
        } catch (_: ZlError) { }
    }

    val picker = rememberLauncherForActivityResult(ActivityResultContracts.OpenDocument()) { uri ->
        if (uri == null) return@rememberLauncherForActivityResult
        run {
            var name = "fichier"; var size = 0L
            ctx.contentResolver.query(uri, null, null, null, null)?.use { c ->
                if (c.moveToFirst()) {
                    c.getColumnIndex(OpenableColumns.DISPLAY_NAME).takeIf { it >= 0 }?.let { name = c.getString(it) }
                    c.getColumnIndex(OpenableColumns.SIZE).takeIf { it >= 0 }?.let { size = c.getLong(it) }
                }
            }
            upload = 0f
            try {
                val saved = s.sendFile(name, size, { ctx.contentResolver.openInputStream(uri)!! }) { p -> upload = p }
                msg = res.getString(R.string.file_sent, saved)
            } finally { upload = null }
        }
    }

    LazyColumn(Modifier.fillMaxSize().padding(horizontal = 20.dp), contentPadding = PaddingValues(bottom = 20.dp)) {
        item { Section(stringResource(R.string.media)) }
        item {
            Card {
                Row(Modifier.fillMaxWidth(), horizontalArrangement = Arrangement.SpaceEvenly) {
                    RoundIcon(Icons.Outlined.FastRewind) { media("prev") }
                    RoundIcon(Icons.Outlined.PlayArrow, big = true) { media("playpause") }
                    RoundIcon(Icons.Outlined.Stop) { media("stop") }
                    RoundIcon(Icons.Outlined.FastForward) { media("next") }
                }
                volume?.let { v ->
                    Gap(10)
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        IconButton({ muted = !muted; run { s.request("volume.set", JSONObject().put("level", v.toDouble()).put("muted", muted)) } }) {
                            Icon(if (muted) Icons.AutoMirrored.Outlined.VolumeOff else Icons.AutoMirrored.Outlined.VolumeUp, null, tint = Z.text)
                        }
                        Slider(v, { volume = it }, Modifier.weight(1f),
                            onValueChangeFinished = { run { s.request("volume.set", JSONObject().put("level", (volume ?: v).toDouble())) } },
                            colors = SliderDefaults.colors(thumbColor = Z.accent, activeTrackColor = Z.accent, inactiveTrackColor = Z.surface2))
                        Text("${((volume ?: 0f) * 100).toInt()} %", color = Z.dim, fontSize = 13.sp, modifier = Modifier.width(48.dp))
                    }
                }
            }
        }

        if (w.can("keyboard")) {
            item { Section(stringResource(R.string.send_text)) }
            item {
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Field(text, { text = it }, stringResource(R.string.text_hint), modifier = Modifier.weight(1f), singleLine = false)
                    IconButton({ if (text.isNotEmpty()) { s.text(text); text = "" } }) { Icon(Icons.AutoMirrored.Outlined.Send, null, tint = Z.accent2) }
                }
            }
        }

        if (w.can("clipboard") || w.can("files")) item { Section(stringResource(R.string.transfer)) }
        if (w.can("clipboard")) item {
            Row(Modifier.fillMaxWidth().padding(bottom = 10.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Secondary(stringResource(R.string.clip_from_pc), {
                    run {
                        val t = s.request("clipboard.get").optString("data")
                        (ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).setPrimaryClip(ClipData.newPlainText("ZeLynk", t))
                        msg = res.getString(R.string.clip_copied)
                    }
                }, Modifier.weight(1f), Icons.Outlined.ContentPaste)
                Secondary(stringResource(R.string.clip_to_pc), {
                    val t = (ctx.getSystemService(Context.CLIPBOARD_SERVICE) as ClipboardManager).primaryClip?.getItemAt(0)?.coerceToText(ctx)?.toString() ?: ""
                    run { s.request("clipboard.set", JSONObject().put("text", t)); msg = res.getString(R.string.clip_sent) }
                }, Modifier.weight(1f), Icons.Outlined.CopyAll)
            }
        }
        if (w.can("files")) item {
            Secondary(stringResource(R.string.send_file), { if (upload == null) picker.launch(arrayOf("*/*")) }, Modifier.fillMaxWidth(), Icons.Outlined.UploadFile)
            upload?.let { Gap(8); LinearProgressIndicator({ it }, Modifier.fillMaxWidth(), color = Z.accent, trackColor = Z.surface2) }
        }

        if (w.can("power")) {
            item { Section(stringResource(R.string.power)) }
            item {
                val acts = listOf(Triple("lock", R.string.pw_lock, Icons.Outlined.Lock), Triple("sleep", R.string.pw_sleep, Icons.Outlined.Bedtime),
                    Triple("restart", R.string.pw_restart, Icons.Outlined.RestartAlt), Triple("shutdown", R.string.pw_shutdown, Icons.Outlined.PowerSettingsNew))
                Column(verticalArrangement = Arrangement.spacedBy(10.dp)) {
                    for (row in acts.chunked(2)) Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                        for ((id, label, icon) in row) Secondary(stringResource(label), { power = id }, Modifier.weight(1f), icon, danger = id == "shutdown")
                    }
                }
            }
        }
        item {
            Gap(16)
            Row(horizontalArrangement = Arrangement.spacedBy(10.dp)) {
                Secondary(stringResource(R.string.pad_test), { Nav.go(Screen.PadTest) }, Modifier.weight(1f), Icons.Outlined.Gamepad)
                Secondary(stringResource(R.string.layout_editor), { Nav.go(Screen.LayoutEditor) }, Modifier.weight(1f), Icons.AutoMirrored.Outlined.ViewQuilt)
            }
            Gap(10)
            Secondary(stringResource(R.string.keyboard_mouse), { Nav.go(Screen.Stream("desktop")) }, Modifier.fillMaxWidth(), Icons.Outlined.Keyboard)
        }
    }

    power?.let { id ->
        val label = stringResource(when (id) { "lock" -> R.string.pw_lock; "sleep" -> R.string.pw_sleep; "restart" -> R.string.pw_restart; else -> R.string.pw_shutdown })
        Confirm(label, stringResource(R.string.power_confirm, w.hostName), label, danger = id != "lock", onDismiss = { power = null }) {
            power = null
            run { s.request("power", JSONObject().put("action", id)); msg = res.getString(R.string.power_sent) }
        }
    }
    msg?.let { m -> LaunchedEffect(m) { delay(2600); msg = null }; Snack(m) }
}

@Composable
private fun RoundIcon(icon: ImageVector, big: Boolean = false, onClick: () -> Unit) =
    Box(Modifier.size(if (big) 64.dp else 52.dp).clip(RoundedCornerShape(50)).background(if (big) Z.accent else Z.surface2).clickable(onClick = onClick),
        contentAlignment = Alignment.Center) {
        Icon(icon, null, Modifier.size(if (big) 30.dp else 24.dp), tint = if (big) androidx.compose.ui.graphics.Color.White else Z.text)
    }
