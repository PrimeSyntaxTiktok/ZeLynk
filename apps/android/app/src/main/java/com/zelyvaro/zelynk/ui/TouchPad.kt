package com.zelyvaro.zelynk.ui

import androidx.compose.foundation.Canvas
import androidx.compose.foundation.gestures.awaitEachGesture
import androidx.compose.foundation.gestures.awaitFirstDown
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.BoxWithConstraints
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.Composable
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableStateMapOf
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.remember
import androidx.compose.runtime.rememberUpdatedState
import androidx.compose.runtime.setValue
import androidx.compose.ui.Modifier
import androidx.compose.ui.geometry.Offset
import androidx.compose.ui.graphics.Color
import androidx.compose.ui.graphics.drawscope.DrawScope
import androidx.compose.ui.graphics.drawscope.Stroke
import androidx.compose.ui.input.pointer.PointerId
import androidx.compose.ui.input.pointer.pointerInput
import androidx.compose.ui.platform.LocalDensity
import androidx.compose.ui.text.TextStyle
import androidx.compose.ui.text.drawText
import androidx.compose.ui.text.font.FontWeight
import androidx.compose.ui.text.rememberTextMeasurer
import androidx.compose.ui.unit.sp
import com.zelyvaro.zelynk.input.PadState
import com.zelyvaro.zelynk.input.XBtn
import org.json.JSONObject
import kotlin.math.atan2
import kotlin.math.hypot
import kotlin.math.min
import kotlin.math.roundToInt

/** Élément de la manette tactile : centre et taille relatifs à la zone (taille = fraction de la hauteur). */
data class Placement(val cx: Float, val cy: Float, val size: Float, val visible: Boolean = true)

enum class PadEl(val label: String, val bit: Int = 0) {
    LSTICK("L"), RSTICK("R"), DPAD("+"),
    A("A", XBtn.A), B("B", XBtn.B), X("X", XBtn.X), Y("Y", XBtn.Y),
    LB("LB", XBtn.LB), RB("RB", XBtn.RB), LT("LT"), RT("RT"),
    BACK("⧉", XBtn.BACK), START("≡", XBtn.START), GUIDE("◉", XBtn.GUIDE), L3("L3", XBtn.LTHUMB), R3("R3", XBtn.RTHUMB);

    val isStick get() = this == LSTICK || this == RSTICK
}

data class TouchLayout(val items: Map<PadEl, Placement>) {
    fun toJson(): String = JSONObject().apply {
        items.forEach { (k, p) -> put(k.name, JSONObject().put("x", p.cx.toDouble()).put("y", p.cy.toDouble()).put("s", p.size.toDouble()).put("v", p.visible)) }
    }.toString()

    fun with(el: PadEl, p: Placement) = TouchLayout(items + (el to p))

    companion object {
        val default = TouchLayout(mapOf(
            PadEl.LSTICK to Placement(0.17f, 0.66f, 0.36f),
            PadEl.RSTICK to Placement(0.66f, 0.76f, 0.30f),
            PadEl.DPAD to Placement(0.33f, 0.80f, 0.27f),
            PadEl.A to Placement(0.885f, 0.70f, 0.13f),
            PadEl.B to Placement(0.945f, 0.56f, 0.13f),
            PadEl.X to Placement(0.825f, 0.56f, 0.13f),
            PadEl.Y to Placement(0.885f, 0.42f, 0.13f),
            PadEl.LB to Placement(0.10f, 0.30f, 0.12f),
            PadEl.RB to Placement(0.90f, 0.24f, 0.12f),
            PadEl.LT to Placement(0.10f, 0.13f, 0.12f),
            PadEl.RT to Placement(0.90f, 0.08f, 0.12f),
            PadEl.BACK to Placement(0.43f, 0.10f, 0.09f),
            PadEl.START to Placement(0.57f, 0.10f, 0.09f),
            PadEl.GUIDE to Placement(0.50f, 0.10f, 0.09f, visible = false),
            PadEl.L3 to Placement(0.27f, 0.50f, 0.09f),
            PadEl.R3 to Placement(0.55f, 0.60f, 0.09f),
        ))

        fun parse(json: String?): TouchLayout {
            if (json.isNullOrEmpty()) return default
            return try {
                val o = JSONObject(json)
                val m = default.items.toMutableMap()
                for (el in PadEl.entries) o.optJSONObject(el.name)?.let {
                    m[el] = Placement(it.optDouble("x").toFloat().coerceIn(0f, 1f), it.optDouble("y").toFloat().coerceIn(0f, 1f),
                        it.optDouble("s").toFloat().coerceIn(0.05f, 0.6f), it.optBoolean("v", true))
                }
                TouchLayout(m)
            } catch (e: Exception) { default }
        }
    }
}

/**
 * Manette tactile multipoint. En mode édition, un glisser déplace l'élément touché et [onSelect]
 * indique l'élément choisi (taille et visibilité se règlent dans la barre de l'éditeur).
 */
@Composable
fun TouchPad(
    layout: TouchLayout,
    opacity: Float,
    modifier: Modifier = Modifier,
    edit: Boolean = false,
    selected: PadEl? = null,
    onSelect: (PadEl?) -> Unit = {},
    onLayout: (TouchLayout) -> Unit = {},
    onState: (PadState) -> Unit = {},
    onHaptic: () -> Unit = {},
) {
    val measurer = rememberTextMeasurer()
    val pressed = remember { mutableStateMapOf<PadEl, Boolean>() }
    val knobs = remember { mutableStateMapOf<PadEl, Offset>() }
    var dpadBits by remember { mutableIntStateOf(0) }
    val cur by rememberUpdatedState(layout)
    val editing by rememberUpdatedState(edit)
    val stateCb by rememberUpdatedState(onState)
    val layoutCb by rememberUpdatedState(onLayout)
    val selectCb by rememberUpdatedState(onSelect)
    val haptic by rememberUpdatedState(onHaptic)
    val density = LocalDensity.current

    BoxWithConstraints(modifier.fillMaxSize()) {
        val w = with(density) { maxWidth.toPx() }
        val h = with(density) { maxHeight.toPx() }

        fun center(p: Placement) = Offset(p.cx * w, p.cy * h)
        fun radius(p: Placement) = p.size * h / 2f
        fun hit(pos: Offset): PadEl? = cur.items.entries.filter { it.value.visible || editing }
            .map { it.key to (hypot(pos.x - center(it.value).x, pos.y - center(it.value).y) / (radius(it.value) * 1.15f)) }
            .filter { it.second <= 1f }.minByOrNull { it.second }?.first

        fun emit() {
            var b = dpadBits
            var lt = 0; var rt = 0
            for ((el, down) in pressed) if (down) {
                b = b or el.bit
                if (el == PadEl.LT) lt = 255
                if (el == PadEl.RT) rt = 255
            }
            fun ax(v: Float) = (v.coerceIn(-1f, 1f) * 32767).roundToInt()
            val l = knobs[PadEl.LSTICK] ?: Offset.Zero
            val r = knobs[PadEl.RSTICK] ?: Offset.Zero
            stateCb(PadState(b, lt, rt, ax(l.x), ax(-l.y), ax(r.x), ax(-r.y)))
        }

        fun dpad(pos: Offset, p: Placement): Int {
            val c = center(p)
            val dx = pos.x - c.x; val dy = pos.y - c.y
            if (hypot(dx, dy) < radius(p) * 0.25f) return 0
            val a = Math.toDegrees(atan2(dy.toDouble(), dx.toDouble())).let { if (it < 0) it + 360 else it }
            val sector = ((a + 22.5) / 45).toInt() % 8
            return when (sector) {
                0 -> XBtn.RIGHT; 1 -> XBtn.RIGHT or XBtn.DOWN; 2 -> XBtn.DOWN; 3 -> XBtn.DOWN or XBtn.LEFT
                4 -> XBtn.LEFT; 5 -> XBtn.LEFT or XBtn.UP; 6 -> XBtn.UP; else -> XBtn.UP or XBtn.RIGHT
            }
        }

        Box(Modifier.fillMaxSize().pointerInput(w, h) {
            val owner = HashMap<PointerId, PadEl>()
            val dragStart = HashMap<PointerId, Pair<Offset, Placement>>()
            awaitEachGesture {
                awaitFirstDown(requireUnconsumed = false)
                do {
                    val ev = awaitPointerEvent()
                    var changed = false
                    for (c in ev.changes) {
                        if (c.pressed && !c.previousPressed) {
                            val el = hit(c.position)
                            if (editing) {
                                selectCb(el)
                                if (el != null) { owner[c.id] = el; dragStart[c.id] = c.position to cur.items.getValue(el) }
                            } else if (el != null) {
                                owner[c.id] = el
                                when {
                                    el.isStick -> knobs[el] = Offset.Zero
                                    el == PadEl.DPAD -> dpadBits = dpad(c.position, cur.items.getValue(el))
                                    else -> pressed[el] = true
                                }
                                haptic(); changed = true
                            }
                            c.consume()
                        } else if (c.pressed) {
                            val el = owner[c.id] ?: continue
                            val p = cur.items.getValue(el)
                            if (editing) {
                                val (start, orig) = dragStart[c.id] ?: continue
                                val d = c.position - start
                                layoutCb(cur.with(el, orig.copy(cx = (orig.cx + d.x / w).coerceIn(0.03f, 0.97f), cy = (orig.cy + d.y / h).coerceIn(0.04f, 0.96f))))
                            } else when {
                                el.isStick -> {
                                    val cc = center(p); val r = radius(p)
                                    var v = Offset((c.position.x - cc.x) / r, (c.position.y - cc.y) / r)
                                    val m = hypot(v.x, v.y)
                                    if (m > 1f) v = Offset(v.x / m, v.y / m)
                                    knobs[el] = v; changed = true
                                }
                                el == PadEl.DPAD -> { val nb = dpad(c.position, p); if (nb != dpadBits) { dpadBits = nb; haptic(); changed = true } }
                            }
                            c.consume()
                        } else if (!c.pressed && c.previousPressed) {
                            val el = owner.remove(c.id); dragStart.remove(c.id)
                            if (el != null && !editing) {
                                when {
                                    el.isStick -> knobs[el] = Offset.Zero
                                    el == PadEl.DPAD -> dpadBits = 0
                                    else -> pressed[el] = false
                                }
                                changed = true
                            }
                        }
                    }
                    if (changed) emit()
                } while (ev.changes.any { it.pressed })
                // Tous les doigts levés : tout est relâché.
                owner.clear(); dragStart.clear()
                if (!editing && (pressed.values.any { it } || dpadBits != 0 || knobs.values.any { it != Offset.Zero })) {
                    pressed.clear(); knobs.clear(); dpadBits = 0; emit()
                }
            }
        }) {
            Canvas(Modifier.fillMaxSize()) {
                val base = Color.White.copy(alpha = opacity * 0.20f)
                val line = Color.White.copy(alpha = opacity * 0.75f)
                val active = Color(0xFF438BFF).copy(alpha = 0.55f + opacity * 0.3f)
                for ((el, p) in cur.items) {
                    if (!p.visible && !edit) continue
                    val c = center(p); val r = radius(p)
                    val isOn = pressed[el] == true || (el == PadEl.DPAD && dpadBits != 0)
                    val ghost = !p.visible
                    drawCircle(if (isOn) active else base.copy(alpha = if (ghost) 0.05f else base.alpha), r, c)
                    drawCircle(if (edit && el == selected) Color(0xFF438BFF) else line.copy(alpha = if (ghost) 0.25f else line.alpha), r, c, style = Stroke(if (edit && el == selected) 5f else 2.5f))
                    when {
                        el.isStick -> {
                            val k = knobs[el] ?: Offset.Zero
                            drawCircle(if (k != Offset.Zero) active else line.copy(alpha = line.alpha * 0.6f), r * 0.42f, c + Offset(k.x * r * 0.6f, k.y * r * 0.6f))
                        }
                        el == PadEl.DPAD -> drawDpad(c, r, line, active, dpadBits)
                        else -> {
                            val fs = (min(r * 0.9f, 60f) / 1.6f).toSp()
                            val res = measurer.measure(el.label, TextStyle(color = line, fontSize = fs, fontWeight = FontWeight.SemiBold))
                            drawText(res, topLeft = Offset(c.x - res.size.width / 2f, c.y - res.size.height / 2f))
                        }
                    }
                }
            }
        }
    }
}

private fun DrawScope.drawDpad(c: Offset, r: Float, line: Color, active: Color, bits: Int) {
    val arm = r * 0.36f
    fun arm(dx: Float, dy: Float, on: Boolean) {
        val o = Offset(c.x + dx * r * 0.55f, c.y + dy * r * 0.55f)
        drawCircle(if (on) active else line.copy(alpha = line.alpha * 0.35f), arm * 0.75f, o)
    }
    arm(0f, -1f, bits and XBtn.UP != 0); arm(0f, 1f, bits and XBtn.DOWN != 0)
    arm(-1f, 0f, bits and XBtn.LEFT != 0); arm(1f, 0f, bits and XBtn.RIGHT != 0)
}
