package com.zelyvaro.zelynk

import android.content.Intent
import android.net.Uri
import android.os.Build
import android.os.Bundle
import android.view.KeyEvent
import android.view.MotionEvent
import android.view.WindowManager
import androidx.activity.compose.BackHandler
import androidx.activity.compose.setContent
import androidx.activity.enableEdgeToEdge
import androidx.appcompat.app.AppCompatActivity
import androidx.compose.animation.AnimatedContent
import androidx.compose.animation.fadeIn
import androidx.compose.animation.fadeOut
import androidx.compose.animation.togetherWith
import androidx.compose.foundation.background
import androidx.compose.foundation.layout.Box
import androidx.compose.foundation.layout.fillMaxSize
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.ui.Modifier
import androidx.core.view.WindowCompat
import androidx.core.view.WindowInsetsCompat
import androidx.core.view.WindowInsetsControllerCompat
import com.zelyvaro.zelynk.net.Target
import com.zelyvaro.zelynk.ui.HomeScreen
import com.zelyvaro.zelynk.ui.HostScreen
import com.zelyvaro.zelynk.ui.LayoutEditorScreen
import com.zelyvaro.zelynk.ui.PadTestScreen
import com.zelyvaro.zelynk.ui.PairScreen
import com.zelyvaro.zelynk.ui.ScanScreen
import com.zelyvaro.zelynk.ui.SettingsScreen
import com.zelyvaro.zelynk.ui.StreamScreen
import com.zelyvaro.zelynk.ui.Z
import com.zelyvaro.zelynk.ui.ZeLynkTheme

sealed interface Screen {
    data object Home : Screen
    data class Pair(val target: Target) : Screen
    data object Scan : Screen
    data object Host : Screen
    data class Stream(val mode: String, val monitor: Int = -1, val window: Long = 0, val profile: String? = null, val layout: String? = null) : Screen
    data object Settings : Screen
    data object PadTest : Screen
    data object LayoutEditor : Screen
}

object Nav {
    val stack = mutableStateListOf<Screen>(Screen.Home)
    val current: Screen get() = stack.last()
    fun go(s: Screen) { stack.add(s) }
    fun replace(s: Screen) { stack.removeAt(stack.lastIndex); stack.add(s) }
    fun back(): Boolean { if (stack.size <= 1) return false; stack.removeAt(stack.lastIndex); return true }
    fun home() { stack.clear(); stack.add(Screen.Home) }
    fun reset(vararg s: Screen) { stack.clear(); stack.addAll(s) }
}

class MainActivity : AppCompatActivity() {
    /** Gestionnaires installés par l'écran de diffusion (clavier, souris, manettes). */
    var keyHandler: ((KeyEvent) -> Boolean)? = null
    var motionHandler: ((MotionEvent) -> Boolean)? = null

    override fun onCreate(savedInstanceState: Bundle?) {
        setTheme(R.style.Theme_ZeLynk)
        super.onCreate(savedInstanceState)
        enableEdgeToEdge()
        handleIntent(intent)
        val app = ZeLynkApp.I
        setContent {
            ZeLynkTheme(app.store.theme) {
                val screen = Nav.current
                BackHandler(enabled = Nav.stack.size > 1) { Nav.back() }
                Box(Modifier.fillMaxSize().background(Z.bg)) {
                    AnimatedContent(screen, transitionSpec = { fadeIn() togetherWith fadeOut() }, label = "nav") { s ->
                        when (s) {
                            Screen.Home -> HomeScreen()
                            is Screen.Pair -> PairScreen(s.target)
                            Screen.Scan -> ScanScreen()
                            Screen.Host -> HostScreen()
                            is Screen.Stream -> StreamScreen(s, this@MainActivity)
                            Screen.Settings -> SettingsScreen(this@MainActivity)
                            Screen.PadTest -> PadTestScreen()
                            Screen.LayoutEditor -> LayoutEditorScreen()
                        }
                    }
                }
            }
        }
    }

    override fun onNewIntent(intent: Intent) {
        super.onNewIntent(intent)
        handleIntent(intent)
    }

    /** Lien zelynk://pair… (QR code lu par l'appareil photo du téléphone). */
    private fun handleIntent(i: Intent?) {
        val uri = i?.data ?: return
        parsePairUri(uri)?.let { Nav.go(Screen.Pair(it)) }
    }

    /** Fréquence de l'écran du téléphone (limite des images par seconde demandées). */
    fun refreshHz(): Int {
        val d = if (Build.VERSION.SDK_INT >= 30) display else @Suppress("DEPRECATION") windowManager.defaultDisplay
        return (d?.refreshRate ?: 60f).toInt()
    }

    fun immersive(on: Boolean) {
        val c = WindowInsetsControllerCompat(window, window.decorView)
        if (on) {
            c.systemBarsBehavior = WindowInsetsControllerCompat.BEHAVIOR_SHOW_TRANSIENT_BARS_BY_SWIPE
            c.hide(WindowInsetsCompat.Type.systemBars())
            window.addFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
            if (android.os.Build.VERSION.SDK_INT >= 28) window.attributes = window.attributes.apply {
                layoutInDisplayCutoutMode = WindowManager.LayoutParams.LAYOUT_IN_DISPLAY_CUTOUT_MODE_SHORT_EDGES
            }
        } else {
            c.show(WindowInsetsCompat.Type.systemBars())
            window.clearFlags(WindowManager.LayoutParams.FLAG_KEEP_SCREEN_ON)
        }
        WindowCompat.setDecorFitsSystemWindows(window, false)
    }

    override fun dispatchKeyEvent(event: KeyEvent): Boolean {
        // Les manettes physiques passent toujours par Pads (test de manette, diffusion).
        if (ZeLynkApp.I.pads.onKey(event)) return true
        if (keyHandler?.invoke(event) == true) return true
        return super.dispatchKeyEvent(event)
    }

    override fun dispatchGenericMotionEvent(ev: MotionEvent): Boolean {
        if (ZeLynkApp.I.pads.onMotion(ev)) return true
        if (motionHandler?.invoke(ev) == true) return true
        return super.dispatchGenericMotionEvent(ev)
    }
}

fun parsePairUri(uri: Uri): Target? {
    if (uri.scheme != "zelynk" || uri.host != "pair") return null
    val fp = uri.getQueryParameter("fp") ?: return null
    val pin = uri.getQueryParameter("c") ?: return null
    val addrs = uri.getQueryParameter("a")?.split(',')?.map { it.trim() }?.filter { it.isNotEmpty() } ?: emptyList()
    if (addrs.isEmpty() || fp.length != 64) return null
    return Target(addrs, pin = pin, expectedFp = fp.lowercase(), viaQr = true, name = uri.getQueryParameter("n") ?: "")
}
