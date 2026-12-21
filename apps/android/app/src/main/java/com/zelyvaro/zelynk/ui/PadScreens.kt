package com.zelyvaro.zelynk.ui

import android.content.pm.ActivityInfo
import androidx.compose.foundation.Canvas
import androidx.compose.foundation.background
import androidx.compose.foundation.border
import androidx.compose.foundation.clickable
import androidx.compose.foundation.layout.Arrangement
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.Column
import androidx.compose.foundation.layout.FlowRow
import androidx.compose.foundation.layout.PaddingValues
import androidx.compose.foundation.layout.Row
import androidx.compose.foundation.layout.Spacer
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.foundation.layout.fillMaxWidth
import androidx.compose.foundation.layout.height
import androidx.compose.foundation.layout.padding
import androidx.compose.foundation.layout.safeDrawingPadding
import androidx.compose.foundation.layout.size
import androidx.compose.foundation.layout.width
import androidx.compose.foundation.lazy.LazyColumn
import androidx.compose.foundation.shape.RoundedCornerShape
import androidx.compose.material.icons.Icons
import androidx.compose.material.icons.outlined.Close
import androidx.compose.material.icons.outlined.Visibility
import androidx.compose.material.icons.outlined.VisibilityOff
import androidx.compose.material3.Icon
import androidx.compose.material3.IconButton
import androidx.compose.material3.Text
import androidx.compose.runtime.Composable
import androidx.compose.runtime.DisposableEffect
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.setValue
import androidx.compose.ui.Alignment
import androidx.compose.ui.Modifier
import androidx.compose.ui.draw.clip
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.activity.compose.LocalActivity
import androidx.compose.ui.res.stringResource
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.unit.dp
import androidx.compose.ui.unit.sp
import com.zelyvaro.zelynk.MainActivity
import com.zelyvaro.zelynk.R
import com.zelyvaro.zelynk.ZeLynkApp
import com.zelyvaro.zelynk.input.PadState
import com.zelyvaro.zelynk.input.XBtn
import kotlinx.coroutines.delay
import kotlinx.coroutines.launch
import androidx.compose.runtime.rememberCoroutineScope

/** Test des manettes : état en direct, vibrations, réaffectation des boutons. */
@Composable
fun PadTestScreen() {
    val app = ZeLynkApp.I
    val pads = app.pads
    val store = app.store
    val scope = rememberCoroutineScope()
    var touch by remember { mutableStateOf(PadState()) }
    var remapFrom by remember { mutableStateOf<Int?>(null) }

    // Réaffectation : on attend l'appui sur le bouton physique à déplacer.
    DisposableEffect(remapFrom) {
        if (remapFrom == -1) pads.onRawButton = { b -> remapFrom = b }
        onDispose { pads.onRawButton = null }
    }

    Column(Modifier.fillMaxSize().safeDrawingPadding().padding(horizontal = 12.dp)) {
        TopBar(stringResource(R.string.pad_test))
        LazyColumn(Modifier.fillMaxSize().padding(horizontal = 8.dp), contentPadding = PaddingValues(bottom = 24.dp)) {
            val live = pads.live.toSortedMap()
            if (live.isEmpty()) item {
                Card { Dim(stringResource(R.string.no_pad), size = 14) }
            }
            live.forEach { (slot, v) ->
                item(key = slot) {
                    val (name, st) = v
                    Card(Modifier.fillMaxWidth().padding(bottom = 10.dp)) {
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Pill("P${slot + 1}", Z.accent2)
                            Spacer(Modifier.width(10.dp))
                            Text(name, color = Z.text, fontSize = 15.sp, fontWeight = FontWeight.Medium, modifier = Modifier.weight(1f), maxLines = 1)
                        }
                        Gap(10)
                        PadLive(st)
                        Gap(10)
                        Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            Secondary(stringResource(R.string.vibrate_test), {
                                scope.launch { pads.rumble(slot, 200, 0, null); delay(400); pads.rumble(slot, 0, 200, null); delay(400); pads.rumble(slot, 0, 0, null) }
                            }, Modifier.weight(1f))
                        }
                    }
                }
            }
            item { Section(stringResource(R.string.touch_pad)) }
            item { Card { PadLive(touch) } }
            item {
                Box(Modifier.fillMaxWidth().height(260.dp).padding(top = 10.dp).clip(RoundedCornerShape(16.dp)).background(Z.surface2)) {
                    TouchPad(TouchLayout.parse(store.layouts()[store.pad.touchLayout]), store.pad.touchOpacity, onState = { touch = it })
                }
            }
            item { Section(stringResource(R.string.remap)) }
            item {
                Card {
                    val remap = store.pad.remap
                    if (remap.isEmpty()) Dim(stringResource(R.string.remap_none), size = 13)
                    remap.forEach { (from, to) ->
                        Row(verticalAlignment = Alignment.CenterVertically) {
                            Text("${XBtn.name(from)}  →  ${XBtn.name(to)}", color = Z.text, fontSize = 15.sp, modifier = Modifier.weight(1f))
                            IconButton({ store.setPad(store.pad.copy(remap = remap - from)) }) { Icon(Icons.Outlined.Close, null, tint = Z.dim) }
                        }
                    }
                    Gap(8)
                    when (val f = remapFrom) {
                        null -> Row(horizontalArrangement = Arrangement.spacedBy(8.dp)) {
                            Secondary(stringResource(R.string.remap_add), { remapFrom = -1 }, Modifier.weight(1f), enabled = live.isNotEmpty())
                            if (remap.isNotEmpty()) Secondary(stringResource(R.string.reset), { store.setPad(store.pad.copy(remap = emptyMap())) }, Modifier.weight(1f))
                        }
                        -1 -> Text(stringResource(R.string.remap_press), color = Z.accent2, fontSize = 14.sp)
                        else -> {
                            Text(stringResource(R.string.remap_target, XBtn.name(f)), color = Z.text, fontSize = 14.sp)
                            Gap(8)
                            FlowRow(horizontalArrangement = Arrangement.spacedBy(6.dp), verticalArrangement = Arrangement.spacedBy(6.dp)) {
                                XBtn.all.forEach { b ->
                                    Box(Modifier.clip(RoundedCornerShape(8.dp)).background(Z.surface2).border(1.dp, Z.line, RoundedCornerShape(8.dp))
                                        .clickable {
                                            store.setPad(store.pad.copy(remap = if (b == f) store.pad.remap - f else store.pad.remap + (f to b)))
                                            remapFrom = null
                                        }.padding(horizontal = 12.dp, vertical = 8.dp)) {
                                        Text(XBtn.name(b), color = Z.text, fontSize = 13.sp)
                                    }
                                }
                            }
                            Ghost(stringResource(R.string.cancel), { remapFrom = null }, color = Z.dim)
                        }
                    }
                }
            }
        }
    }
}

/** Représentation compacte de l'état d'une manette : boutons, gâchettes, sticks. */
@Composable
private fun PadLive(s: PadState) {
    Row(verticalAlignment = Alignment.CenterVertically) {
        Stick(s.lx, s.ly, s.buttons and XBtn.LTHUMB != 0)
        Spacer(Modifier.width(10.dp))
        Column(Modifier.weight(1f)) {
            TriggerBar("LT", s.lt); Gap(4); TriggerBar("RT", s.rt)
            Gap(8)
            FlowRow(horizontalArrangement = Arrangement.spacedBy(4.dp), verticalArrangement = Arrangement.spacedBy(4.dp)) {
                XBtn.all.filter { it != XBtn.LTHUMB && it != XBtn.RTHUMB }.forEach { b ->
                    val on = s.buttons and b != 0
                    Box(Modifier.clip(RoundedCornerShape(6.dp)).background(if (on) Z.accent else Z.surface2).padding(horizontal = 7.dp, vertical = 3.dp)) {
                        Text(XBtn.name(b), color = if (on) Color.White else Z.dim, fontSize = 11.sp)
                    }
                }
            }
        }
        Spacer(Modifier.width(10.dp))
        Stick(s.rx, s.ry, s.buttons and XBtn.RTHUMB != 0)
    }
}

@Composable
private fun Stick(x: Int, y: Int, pressed: Boolean) {
    val line = Z.line; val accent = Z.accent; val bg = Z.surface2
    Canvas(Modifier.size(64.dp)) {
        val r = size.minDimension / 2
        drawCircle(bg, r)
        drawCircle(if (pressed) accent else line, r, style = Stroke(2.dp.toPx()))
        val c = Offset(center.x + x / 32767f * r * 0.75f, center.y - y / 32767f * r * 0.75f)
        drawCircle(accent, r * 0.22f, c)
    }
}

@Composable
private fun TriggerBar(label: String, v: Int) =
    Row(verticalAlignment = Alignment.CenterVertically) {
        Text(label, color = Z.dim, fontSize = 11.sp, modifier = Modifier.width(22.dp))
        Box(Modifier.weight(1f).height(6.dp).clip(RoundedCornerShape(3.dp)).background(Z.surface2)) {
            Box(Modifier.fillMaxWidth(v / 255f).height(6.dp).background(Z.accent))
        }
    }

/** Éditeur de disposition de la manette tactile : glisser, redimensionner, masquer, enregistrer. */
@Composable
fun LayoutEditorScreen() {
    val app = ZeLynkApp.I
    val store = app.store
    val activity = LocalActivity.current as MainActivity
    var name by remember { mutableStateOf(store.pad.touchLayout.takeIf { it != "default" } ?: "") }
    var layout by remember { mutableStateOf(TouchLayout.parse(store.layouts()[store.pad.touchLayout])) }
    var selected by remember { mutableStateOf<PadEl?>(null) }
    var saveDialog by remember { mutableStateOf(false) }

    DisposableEffect(Unit) {
        activity.immersive(true)
        activity.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_SENSOR_LANDSCAPE
        onDispose {
            activity.requestedOrientation = ActivityInfo.SCREEN_ORIENTATION_UNSPECIFIED
            activity.immersive(false)
        }
    }

    Box(Modifier.fillMaxSize().background(Color(0xFF05070C))) {
        TouchPad(layout, maxOf(store.pad.touchOpacity, 0.6f), edit = true, selected = selected, onSelect = { selected = it }, onLayout = { layout = it })
        Row(Modifier.align(Alignment.TopCenter).padding(top = 8.dp).clip(RoundedCornerShape(14.dp)).background(Z.surface.copy(alpha = 0.94f))
            .padding(horizontal = 8.dp, vertical = 4.dp), verticalAlignment = Alignment.CenterVertically) {
            val sel = selected
            if (sel != null) {
                val p = layout.items[sel]!!
                Text(sel.label, color = Z.text, fontSize = 13.sp, fontWeight = FontWeight.SemiBold, modifier = Modifier.padding(horizontal = 8.dp))
                Ghost("−", { layout = layout.with(sel, p.copy(size = (p.size * 0.9f).coerceAtLeast(0.05f))) })
                Ghost("+", { layout = layout.with(sel, p.copy(size = (p.size * 1.1f).coerceAtMost(0.5f))) })
                IconButton({ layout = layout.with(sel, p.copy(visible = !p.visible)) }) {
                    Icon(if (p.visible) Icons.Outlined.Visibility else Icons.Outlined.VisibilityOff, null, tint = Z.text)
                }
            }
            Ghost(stringResource(R.string.reset), { layout = TouchLayout.default; selected = null }, color = Z.dim)
            Ghost(stringResource(R.string.save), { saveDialog = true })
            Ghost(stringResource(R.string.close), { com.zelyvaro.zelynk.Nav.back() }, color = Z.dim)
        }
    }

    if (saveDialog) androidx.compose.material3.AlertDialog({ saveDialog = false }, containerColor = Z.surface,
        title = { Text(stringResource(R.string.save_layout), color = Z.text) },
        text = { Field(name, { name = it.take(32) }, stringResource(R.string.layout_name)) },
        confirmButton = {
            Ghost(stringResource(R.string.save), {
                val n = name.trim()
                if (n.isNotEmpty() && n != "default") {
                    store.saveLayout(n, layout.toJson())
                    store.setPad(store.pad.copy(touchLayout = n))
                    saveDialog = false
                    com.zelyvaro.zelynk.Nav.back()
                }
            })
        },
        dismissButton = { Ghost(stringResource(R.string.cancel), { saveDialog = false }, color = Z.dim) })
}
