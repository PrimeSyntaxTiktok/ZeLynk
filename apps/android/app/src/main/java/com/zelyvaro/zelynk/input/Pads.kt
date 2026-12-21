package com.zelyvaro.zelynk.input

import android.content.Context
import android.hardware.input.InputManager
import android.os.Build
import android.os.Handler
import android.os.Looper
import android.os.VibrationEffect
import android.os.Vibrator
import android.os.VibratorManager
import android.view.InputDevice
import android.view.KeyEvent
import android.view.MotionEvent
import androidx.compose.runtime.mutableStateMapOf
import com.zelyvaro.zelynk.data.PadPrefs
import kotlin.math.hypot
import kotlin.math.roundToInt

/** État d'une manette au format XInput (boutons, gâchettes 0-255, sticks -32768..32767, haut = positif). */
data class PadState(val buttons: Int = 0, val lt: Int = 0, val rt: Int = 0, val lx: Int = 0, val ly: Int = 0, val rx: Int = 0, val ry: Int = 0)

object XBtn {
    const val UP = 0x0001; const val DOWN = 0x0002; const val LEFT = 0x0004; const val RIGHT = 0x0008
    const val START = 0x0010; const val BACK = 0x0020; const val LTHUMB = 0x0040; const val RTHUMB = 0x0080
    const val LB = 0x0100; const val RB = 0x0200; const val GUIDE = 0x0400
    const val A = 0x1000; const val B = 0x2000; const val X = 0x4000; const val Y = 0x8000

    val all = listOf(A, B, X, Y, LB, RB, LTHUMB, RTHUMB, START, BACK, GUIDE, UP, DOWN, LEFT, RIGHT)
    fun name(b: Int) = when (b) {
        A -> "A"; B -> "B"; X -> "X"; Y -> "Y"; LB -> "LB"; RB -> "RB"; LTHUMB -> "L3"; RTHUMB -> "R3"
        START -> "Start"; BACK -> "Back"; GUIDE -> "Guide"; UP -> "↑"; DOWN -> "↓"; LEFT -> "←"; RIGHT -> "→"; else -> "?"
    }
}

/**
 * Manettes physiques branchées au téléphone (USB, Bluetooth) : jusqu'à 4, chacune sur son emplacement,
 * transformées en manettes XInput virtuelles côté PC.
 */
class Pads(ctx: Context, private val prefs: () -> PadPrefs) : InputManager.InputDeviceListener {
    class Pad(val deviceId: Int, val slot: Int, val name: String, var state: PadState = PadState()) {
        var rawButtons = 0
        var hatButtons = 0
        var digitalLt = false
        var digitalRt = false
    }

    private val im = ctx.getSystemService(Context.INPUT_SERVICE) as InputManager
    private val pads = linkedMapOf<Int, Pad>()
    /** États visibles par l'interface (test de manette), par emplacement. */
    val live = mutableStateMapOf<Int, Pair<String, PadState>>()
    var sink: ((slot: Int, s: PadState) -> Unit)? = null
    var onRemoved: ((slot: Int) -> Unit)? = null
    /** Bouton physique pressé (pour la réaffectation) : bouton XInput d'origine. */
    var onRawButton: ((xbtn: Int) -> Unit)? = null
    private val main = Handler(Looper.getMainLooper())

    init {
        im.registerInputDeviceListener(this, main)
        im.inputDeviceIds.forEach { onInputDeviceAdded(it) }
    }

    fun close() = im.unregisterInputDeviceListener(this)

    val slots: List<Int> get() = pads.values.map { it.slot }

    /** Premier emplacement libre (la manette tactile prend celui-là). */
    fun freeSlot(): Int = (0..3).firstOrNull { s -> pads.values.none { it.slot == s } } ?: 3

    private fun isPad(d: InputDevice?): Boolean {
        if (d == null || d.isVirtual) return false
        val s = d.sources
        return (s and InputDevice.SOURCE_GAMEPAD == InputDevice.SOURCE_GAMEPAD) || (s and InputDevice.SOURCE_JOYSTICK == InputDevice.SOURCE_JOYSTICK)
    }

    override fun onInputDeviceAdded(id: Int) {
        val d = im.getInputDevice(id)
        if (!isPad(d) || pads.containsKey(id) || pads.size >= 4) return
        val p = Pad(id, freeSlot(), d!!.name)
        pads[id] = p
        live[p.slot] = p.name to p.state
    }

    override fun onInputDeviceRemoved(id: Int) {
        val p = pads.remove(id) ?: return
        live.remove(p.slot)
        onRemoved?.invoke(p.slot)
    }

    override fun onInputDeviceChanged(id: Int) = Unit

    private fun bit(keyCode: Int): Int = when (keyCode) {
        KeyEvent.KEYCODE_BUTTON_A -> XBtn.A; KeyEvent.KEYCODE_BUTTON_B -> XBtn.B
        KeyEvent.KEYCODE_BUTTON_X -> XBtn.X; KeyEvent.KEYCODE_BUTTON_Y -> XBtn.Y
        KeyEvent.KEYCODE_BUTTON_L1 -> XBtn.LB; KeyEvent.KEYCODE_BUTTON_R1 -> XBtn.RB
        KeyEvent.KEYCODE_BUTTON_THUMBL -> XBtn.LTHUMB; KeyEvent.KEYCODE_BUTTON_THUMBR -> XBtn.RTHUMB
        KeyEvent.KEYCODE_BUTTON_START, KeyEvent.KEYCODE_MENU -> XBtn.START
        KeyEvent.KEYCODE_BUTTON_SELECT, KeyEvent.KEYCODE_BACK -> XBtn.BACK
        KeyEvent.KEYCODE_BUTTON_MODE -> XBtn.GUIDE
        KeyEvent.KEYCODE_DPAD_UP -> XBtn.UP; KeyEvent.KEYCODE_DPAD_DOWN -> XBtn.DOWN
        KeyEvent.KEYCODE_DPAD_LEFT -> XBtn.LEFT; KeyEvent.KEYCODE_DPAD_RIGHT -> XBtn.RIGHT
        else -> 0
    }

    /** Renvoie true si l'événement venait d'une manette et a été consommé. */
    fun onKey(e: KeyEvent): Boolean {
        val p = pads[e.deviceId] ?: return false
        if (e.repeatCount > 0) return true
        val down = e.action == KeyEvent.ACTION_DOWN
        when (e.keyCode) {
            KeyEvent.KEYCODE_BUTTON_L2 -> { p.digitalLt = down; publish(p); return true }
            KeyEvent.KEYCODE_BUTTON_R2 -> { p.digitalRt = down; publish(p); return true }
        }
        val b = bit(e.keyCode)
        if (b == 0) return e.keyCode != KeyEvent.KEYCODE_VOLUME_UP && e.keyCode != KeyEvent.KEYCODE_VOLUME_DOWN
        if (down) onRawButton?.invoke(b)
        p.rawButtons = if (down) p.rawButtons or b else p.rawButtons and b.inv()
        publish(p)
        return true
    }

    fun onMotion(e: MotionEvent): Boolean {
        val p = pads[e.deviceId] ?: return false
        if (e.source and InputDevice.SOURCE_JOYSTICK != InputDevice.SOURCE_JOYSTICK && e.source and InputDevice.SOURCE_GAMEPAD != InputDevice.SOURCE_GAMEPAD) return false
        val d = e.device ?: return false
        fun has(axis: Int) = d.getMotionRange(axis, e.source) != null
        val pr = prefs()

        val (lxr, lyr) = stick(e.getAxisValue(MotionEvent.AXIS_X), e.getAxisValue(MotionEvent.AXIS_Y), pr.leftDeadzone)
        val zRz = has(MotionEvent.AXIS_Z) && has(MotionEvent.AXIS_RZ)
        val (rxr, ryr) = if (zRz) stick(e.getAxisValue(MotionEvent.AXIS_Z), e.getAxisValue(MotionEvent.AXIS_RZ), pr.rightDeadzone)
            else stick(e.getAxisValue(MotionEvent.AXIS_RX), e.getAxisValue(MotionEvent.AXIS_RY), pr.rightDeadzone)
        var lt = maxOf(e.getAxisValue(MotionEvent.AXIS_LTRIGGER), e.getAxisValue(MotionEvent.AXIS_BRAKE))
        var rt = maxOf(e.getAxisValue(MotionEvent.AXIS_RTRIGGER), e.getAxisValue(MotionEvent.AXIS_GAS))
        if (zRz && !has(MotionEvent.AXIS_LTRIGGER) && !has(MotionEvent.AXIS_BRAKE) && has(MotionEvent.AXIS_RX) && has(MotionEvent.AXIS_RY)) {
            // Certaines manettes exposent les gâchettes en RX/RY (-1..1).
            lt = (e.getAxisValue(MotionEvent.AXIS_RX) + 1f) / 2f
            rt = (e.getAxisValue(MotionEvent.AXIS_RY) + 1f) / 2f
        }
        val hx = e.getAxisValue(MotionEvent.AXIS_HAT_X); val hy = e.getAxisValue(MotionEvent.AXIS_HAT_Y)
        var hat = 0
        if (hx < -0.5f) hat = hat or XBtn.LEFT else if (hx > 0.5f) hat = hat or XBtn.RIGHT
        if (hy < -0.5f) hat = hat or XBtn.UP else if (hy > 0.5f) hat = hat or XBtn.DOWN
        if (hat != p.hatButtons) hat.and(p.hatButtons.inv()).let { if (it != 0) onRawButton?.invoke(it.takeHighestOneBit()) }
        p.hatButtons = hat
        p.state = p.state.copy(
            lx = axis(lxr), ly = axis(-lyr), rx = axis(rxr), ry = axis(-ryr),
            lt = trigger(lt, pr.triggerDeadzone), rt = trigger(rt, pr.triggerDeadzone),
        )
        publish(p)
        return true
    }

    private fun publish(p: Pad) {
        val pr = prefs()
        var b = p.rawButtons or p.hatButtons
        if (pr.swapAbxy) b = swap(b)
        if (pr.remap.isNotEmpty()) {
            var out = 0
            for (bit in XBtn.all) if (b and bit != 0) out = out or (pr.remap[bit] ?: bit)
            b = out
        }
        var s = p.state.copy(buttons = b)
        if (p.digitalLt) s = s.copy(lt = 255)
        if (p.digitalRt) s = s.copy(rt = 255)
        p.state = s
        live[p.slot] = p.name to s
        sink?.invoke(p.slot, s)
    }

    private fun swap(b: Int): Int {
        var o = b and (XBtn.A or XBtn.B or XBtn.X or XBtn.Y).inv()
        if (b and XBtn.A != 0) o = o or XBtn.B
        if (b and XBtn.B != 0) o = o or XBtn.A
        if (b and XBtn.X != 0) o = o or XBtn.Y
        if (b and XBtn.Y != 0) o = o or XBtn.X
        return o
    }

    /** Zone morte radiale avec remise à l'échelle : pas de saut à la sortie de la zone morte. */
    private fun stick(x: Float, y: Float, dz: Float): Pair<Float, Float> {
        val m = hypot(x, y)
        if (m < dz || m == 0f) return 0f to 0f
        val k = ((m - dz) / (1f - dz)).coerceAtMost(1f) / m
        return x * k to y * k
    }

    private fun axis(v: Float) = (v.coerceIn(-1f, 1f) * 32767f).roundToInt()
    private fun trigger(v: Float, dz: Float): Int {
        if (v < dz) return 0
        return (((v - dz) / (1f - dz)).coerceIn(0f, 1f) * 255f).roundToInt()
    }

    // ----------------------------------------------------------------- vibrations

    private val phoneVibrator: Vibrator? = if (Build.VERSION.SDK_INT >= 31)
        (ctx.getSystemService(Context.VIBRATOR_MANAGER_SERVICE) as VibratorManager).defaultVibrator
        else @Suppress("DEPRECATION") (ctx.getSystemService(Context.VIBRATOR_SERVICE) as Vibrator)

    /** Vibration demandée par le jeu sur le PC : relayée à la manette, sinon au téléphone (option). */
    fun rumble(slot: Int, large: Int, small: Int, touchSlot: Int?) {
        val strength = maxOf(large, small)
        val p = pads.values.firstOrNull { it.slot == slot }
        val vibrators: List<Vibrator> = when {
            p != null -> {
                val d = im.getInputDevice(p.deviceId)
                when {
                    d == null -> emptyList()
                    Build.VERSION.SDK_INT >= 31 -> d.vibratorManager.vibratorIds.map { d.vibratorManager.getVibrator(it) }
                    else -> @Suppress("DEPRECATION") listOf(d.vibrator)
                }.filter { it.hasVibrator() }.ifEmpty { if (prefs().phoneVibrate) listOfNotNull(phoneVibrator) else emptyList() }
            }
            slot == touchSlot && prefs().phoneVibrate -> listOfNotNull(phoneVibrator)
            else -> emptyList()
        }
        main.post {
            for ((i, v) in vibrators.withIndex()) {
                val amp = if (vibrators.size >= 2) (if (i == 0) large else small) else strength
                if (amp < 8) v.cancel()
                else if (v.hasAmplitudeControl()) v.vibrate(VibrationEffect.createOneShot(5000, amp.coerceIn(1, 255)))
                else v.vibrate(VibrationEffect.createOneShot(5000, VibrationEffect.DEFAULT_AMPLITUDE))
            }
        }
    }

    fun stopRumble() = main.post { pads.values.forEach { p -> rumble(p.slot, 0, 0, null) }; phoneVibrator?.cancel() }

    fun hasAny() = pads.isNotEmpty()

}
