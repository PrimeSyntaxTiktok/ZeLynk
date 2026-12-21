package com.zelyvaro.zelynk

import android.app.Application
import android.os.Build
import android.provider.Settings
import com.zelyvaro.zelynk.data.Store
import com.zelyvaro.zelynk.input.Pads
import com.zelyvaro.zelynk.net.Session

class ZeLynkApp : Application() {
    lateinit var store: Store
        private set
    lateinit var session: Session
        private set
    lateinit var pads: Pads
        private set

    override fun onCreate() {
        super.onCreate()
        I = this
        store = Store(this)
        session = Session(store) { deviceName() }
        pads = Pads(this) { store.pad }
    }

    /** Nom affiché sur le PC : celui choisi dans les réglages Android, sinon le modèle. */
    fun deviceName(): String {
        val n = try { Settings.Global.getString(contentResolver, Settings.Global.DEVICE_NAME) } catch (e: Exception) { null }
        return n?.takeIf { it.isNotBlank() } ?: Build.MODEL
    }

    companion object {
        lateinit var I: ZeLynkApp
            private set
    }
}
