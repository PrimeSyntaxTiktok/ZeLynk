package com.zelyvaro.zelynk.ui

import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.text.KeyboardOptions
import androidx.compose.foundation.text.KeyboardActions
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Add
import androidx.compose.material.icons.outlined.Computer
import androidx.compose.material.icons.outlined.DeleteOutline
import androidx.compose.material.icons.outlined.MoreVert
import androidx.compose.material.icons.outlined.PowerSettingsNew
import androidx.compose.material.icons.outlined.QrCodeScanner
import androidx.compose.material.icons.outlined.Refresh
import androidx.compose.material.icons.outlined.Settings
import androidx.compose.material3.AlertDialog
import androidx.compose.material3.CircularProgressIndicator
import androidx.compose.material3.DropdownMenu
import androidx.compose.material3.DropdownMenuItem
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.OutlinedTextField
import androidx.compose.material3.OutlinedTextFieldDefaults
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.LaunchedEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberCoroutineScope
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.input.ImeAction
import androidx.compose.ui.text.input.KeyboardType
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.zelyvaro.zelynk.Nav
import com.zelyvaro.zelynk.R
import com.zelyvaro.zelynk.Screen
import com.zelyvaro.zelynk.ZeLynkApp
import com.zelyvaro.zelynk.data.KnownHost
import com.zelyvaro.zelynk.net.Discovery
import com.zelyvaro.zelynk.net.Endpoints
import com.zelyvaro.zelynk.net.FoundHost
import com.zelyvaro.zelynk.net.Phase
import com.zelyvaro.zelynk.net.Target
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch

@Composable
fun HomeScreen() {
    val app = ZeLynkApp.I
    val store = app.store
    val session = app.session
    val scope = rememberCoroutineScope()
    var found by remember { mutableStateOf<List<FoundHost>>(emptyList()) }
    var scanning by remember { mutableStateOf(false) }
    var manual by remember { mutableStateOf(false) }
    var connecting by remember { mutableStateOf<String?>(null) }
    var toast by remember { mutableStateOf<String?>(null) }

    // Un PC reste listé 25 s après sa dernière réponse : une réponse UDP perdue ne le fait pas disparaître.
    val seen = remember { mutableMapOf<String, Pair<FoundHost, Long>>() }
    suspend fun scan() {
        scanning = true
        val now = System.currentTimeMillis()
        Discovery.scan().forEach { seen[it.hostId] = it to now }
        seen.entries.removeAll { now - it.value.second > 25_000 }
        found = seen.values.map { it.first }.sortedBy { it.name.lowercase() }
        scanning = false
    }
    LaunchedEffect(Unit) { while (true) { scan(); delay(8000) } }

    fun connect(h: KnownHost, f: FoundHost?) {
        if (connecting != null) return
        connecting = h.hostId
        scope.launch {
            val eps = listOfNotNull(f?.endpoint)
            val r = session.connect(Target(eps, host = h))
            connecting = null
            if (r.isSuccess) Nav.go(Screen.Host)
        }
    }

    val ctx = androidx.compose.ui.platform.LocalContext.current

    val res = androidx.compose.ui.platform.LocalResources.current
    val errText = session.lastError?.let { errorText(res, it.code) }

    Column(Modifier.fillMaxSize().safeDrawingPadding().padding(horizontal = 20.dp)) {
        Row(Modifier.fillMaxWidth().padding(top = 14.dp, bottom = 6.dp), verticalAlignment = Alignment.CenterVertically) {
            Logo(38)
            Spacer(Modifier.width(10.dp))
            Column(Modifier.weight(1f)) {
                Text("ZeLynk", color = Z.text, fontSize = 22.sp, fontWeight = FontWeight.Bold)
                Dim(stringResource(R.string.slogan), size = 12, maxLines = 1)
            }
            IconButton({ scope.launch { scan() } }) {
                if (scanning) CircularProgressIndicator(Modifier.size(20.dp), color = Z.accent2, strokeWidth = 2.dp)
                else Icon(Icons.Outlined.Refresh, stringResource(R.string.refresh), tint = Z.dim)
            }
            IconButton({ Nav.go(Screen.Settings) }) { Icon(Icons.Outlined.Settings, stringResource(R.string.settings), tint = Z.dim) }
        }

        LazyColumn(Modifier.weight(1f), verticalArrangement = Arrangement.spacedBy(10.dp)) {
            if (errText != null && connecting == null && session.phase == Phase.Idle) item {
                Card(padding = androidx.compose.foundation.layout.PaddingValues(14.dp)) {
                    Text(errText, color = Z.err, fontSize = 14.sp)
                }
            }
            if (store.hosts.isNotEmpty()) item { Section(stringResource(R.string.my_pcs)) }
            items(store.hosts.size) { i ->
                val h = store.hosts.sortedByDescending { it.lastUsed }[i]
                val f = found.firstOrNull { it.hostId == h.hostId }
                HostRow(h, f, connecting == h.hostId, onClick = { connect(h, f) },
                    onWake = { scope.launch { val n = Discovery.wake(h.macs, h.lastAddress); toast = res.getString(if (n > 0) R.string.wake_sent else R.string.wake_failed) } },
                    onForget = { store.removeHost(h.hostId) })
            }
            val others = found.filter { f -> store.hosts.none { it.hostId == f.hostId } }
            if (others.isNotEmpty()) item { Section(stringResource(R.string.on_network)) }
            items(others.size) { i ->
                val f = others[i]
                Card(onClick = { Nav.go(Screen.Pair(Target(listOf(f.endpoint), name = f.name))) }) {
                    Row(verticalAlignment = Alignment.CenterVertically) {
                        IconTile(Icons.Outlined.Computer)
                        Spacer(Modifier.width(12.dp))
                        Column(Modifier.weight(1f)) {
                            Text(f.name, color = Z.text, fontSize = 16.sp, fontWeight = FontWeight.Medium)
                            Dim(f.endpoint, size = 12)
                        }
                        if (f.pairing) Pill(stringResource(R.string.pairing_open), Z.accent2)
                    }
                }
            }
            if (store.hosts.isEmpty() && others.isEmpty()) item {
                Column(Modifier.fillMaxWidth().padding(top = 60.dp, bottom = 30.dp), horizontalAlignment = Alignment.CenterHorizontally) {
                    Logo(96)
                    Gap(16)
                    Text(stringResource(R.string.welcome_title), color = Z.text, fontSize = 20.sp, fontWeight = FontWeight.SemiBold)
                    Gap(6)
                    Dim(stringResource(R.string.welcome_sub), size = 14)
                }
            }
            item { Gap(4) }
        }

        Row(Modifier.fillMaxWidth().padding(vertical = 14.dp), horizontalArrangement = Arrangement.spacedBy(10.dp)) {
            Primary(stringResource(R.string.scan_qr), { Nav.go(Screen.Scan) }, Modifier.weight(1f), Icons.Outlined.QrCodeScanner)
            Secondary(stringResource(R.string.add_manual), { manual = true }, Modifier.weight(1f), Icons.Outlined.Add)
        }
    }

    if (manual) ManualDialog(onDismiss = { manual = false }) { addr, pin ->
        manual = false
        Nav.go(Screen.Pair(Target(listOf(addr), pin = pin.ifEmpty { null })))
    }
    toast?.let { t -> LaunchedEffect(t) { delay(2500); toast = null }; Snack(t) }
}

@Composable
private fun HostRow(h: KnownHost, f: FoundHost?, busy: Boolean, onClick: () -> Unit, onWake: () -> Unit, onForget: () -> Unit) {
    var menu by remember { mutableStateOf(false) }
    var confirm by remember { mutableStateOf(false) }
    Card(onClick = onClick, padding = androidx.compose.foundation.layout.PaddingValues(start = 16.dp, top = 14.dp, bottom = 14.dp, end = 4.dp)) {
        Row(verticalAlignment = Alignment.CenterVertically) {
            IconTile(Icons.Outlined.Computer, tint = if (f != null) Z.accent2 else Z.dim, bg = if (f != null) Z.accent.copy(alpha = 0.12f) else Z.surface2)
            Spacer(Modifier.width(12.dp))
            Column(Modifier.weight(1f)) {
                Text(h.name, color = Z.text, fontSize = 16.sp, fontWeight = FontWeight.Medium)
                Row(verticalAlignment = Alignment.CenterVertically) {
                    Dot(if (f != null) Z.ok else Z.faint, 7)
                    Spacer(Modifier.width(6.dp))
                    Dim(if (f != null) stringResource(R.string.online_local) else h.lastAddress.ifEmpty { h.addresses.firstOrNull() ?: "" }, size = 12, maxLines = 1)
                }
            }
            if (busy) CircularProgressIndicator(Modifier.size(22.dp).padding(end = 8.dp), color = Z.accent2, strokeWidth = 2.dp)
            Box {
                IconButton({ menu = true }) { Icon(Icons.Outlined.MoreVert, null, tint = Z.dim) }
                DropdownMenu(menu, { menu = false }) {
                    if (h.macs.isNotEmpty()) DropdownMenuItem({ Text(stringResource(R.string.wake)) }, { menu = false; onWake() },
                        leadingIcon = { Icon(Icons.Outlined.PowerSettingsNew, null) })
                    DropdownMenuItem({ Text(stringResource(R.string.forget)) }, { menu = false; confirm = true },
                        leadingIcon = { Icon(Icons.Outlined.DeleteOutline, null) })
                }
            }
        }
    }
    if (confirm) Confirm(stringResource(R.string.forget_title, h.name), stringResource(R.string.forget_text), stringResource(R.string.forget), danger = true,
        onDismiss = { confirm = false }) { confirm = false; onForget() }
}

@Composable
private fun ManualDialog(onDismiss: () -> Unit, onOk: (String, String) -> Unit) {
    var addr by remember { mutableStateOf("") }
    var pin by remember { mutableStateOf("") }
    val valid = Endpoints.parse(addr) != null && (pin.isEmpty() || pin.length == 6)
    AlertDialog(onDismiss, containerColor = Z.surface,
        title = { Text(stringResource(R.string.add_manual), color = Z.text) },
        text = {
            Column {
                // En paysage le bouton « Suivant » peut être sous le clavier : la touche du clavier fait la même chose.
                Field(addr, { addr = it.trim() }, stringResource(R.string.address_hint), type = KeyboardType.Uri, imeAction = ImeAction.Next)
                Gap(10)
                Field(pin, { pin = it.filter(Char::isDigit).take(6) }, stringResource(R.string.pin_hint), type = KeyboardType.Number,
                    imeAction = ImeAction.Done, onImeAction = { if (valid) onOk(addr, pin) })
            }
        },
        confirmButton = { Ghost(stringResource(R.string.next), { if (valid) onOk(addr, pin) }, color = if (valid) Z.accent2 else Z.faint) },
        dismissButton = { Ghost(stringResource(R.string.cancel), onDismiss, color = Z.dim) })
}

@Composable
fun Field(value: String, onChange: (String) -> Unit, label: String, modifier: Modifier = Modifier, type: KeyboardType = KeyboardType.Text, singleLine: Boolean = true,
          imeAction: ImeAction = ImeAction.Default, onImeAction: (() -> Unit)? = null) =
    OutlinedTextField(value, onChange, modifier.fillMaxWidth(), label = { Text(label) }, singleLine = singleLine,
        keyboardOptions = KeyboardOptions(keyboardType = type, imeAction = imeAction),
        keyboardActions = KeyboardActions(onAny = { onImeAction?.invoke() ?: defaultKeyboardAction(imeAction) }),
        colors = OutlinedTextFieldDefaults.colors(focusedBorderColor = Z.accent, unfocusedBorderColor = Z.line, focusedLabelColor = Z.accent2,
            unfocusedLabelColor = Z.dim, focusedTextColor = Z.text, unfocusedTextColor = Z.text, cursorColor = Z.accent2))

@Composable
fun Confirm(title: String, text: String, ok: String, danger: Boolean = false, onDismiss: () -> Unit, onOk: () -> Unit) =
    AlertDialog(onDismiss, containerColor = Z.surface,
        title = { Text(title, color = Z.text) }, text = { Text(text, color = Z.dim) },
        confirmButton = { Ghost(ok, onOk, color = if (danger) Z.err else Z.accent2) },
        dismissButton = { Ghost(stringResource(R.string.cancel), onDismiss, color = Z.dim) })

@Composable
fun Snack(text: String) =
    Box(Modifier.fillMaxSize().safeDrawingPadding().padding(bottom = 90.dp), contentAlignment = Alignment.BottomCenter) {
        Card(padding = androidx.compose.foundation.layout.PaddingValues(horizontal = 18.dp, vertical = 12.dp)) { Text(text, color = Z.text, fontSize = 14.sp) }
    }

fun errorText(res: android.content.res.Resources, code: String): String {
    val id = when (code) {
        "no_address" -> R.string.err_no_address
        "unreachable", "closed" -> R.string.err_unreachable
        "timeout" -> R.string.err_timeout
        "fingerprint" -> R.string.err_fingerprint
        "protocol" -> R.string.err_protocol
        "unknown_device", "revoked" -> R.string.err_unknown_device
        "auth" -> R.string.err_auth
        "pairing_closed" -> R.string.err_pairing_closed
        "pair_invalid" -> R.string.err_pair_invalid
        "pin" -> R.string.err_pin
        "refused" -> R.string.err_refused
        "not_paired" -> R.string.err_not_paired
        "lost" -> R.string.err_lost
        "denied" -> R.string.err_denied
        "launch_failed" -> R.string.err_launch
        "codec" -> R.string.err_codec
        "no_monitor" -> R.string.err_no_monitor
        "no_ffmpeg", "no_encoder" -> R.string.err_no_encoder
        "host", "server_stopped" -> R.string.err_kicked
        else -> R.string.err_generic
    }
    return res.getString(id)
}
