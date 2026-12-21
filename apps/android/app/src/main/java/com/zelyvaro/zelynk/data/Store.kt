package com.zelyvaro.zelynk.data

import android.content.Context
import android.content.SharedPreferences
import androidx.core.content.edit
import androidx.compose.runtime.mutableStateListOf
import androidx.compose.runtime.mutableStateOf
import org.json.JSONArray
import org.json.JSONObject

/** Un PC associé à ce téléphone. L'empreinte du certificat est épinglée : toute autre est refusée. */
data class KnownHost(
    val hostId: String,
    val name: String,
    val fingerprint: String,
    val deviceId: String,
    val addresses: List<String>,
    val macs: List<String> = emptyList(),
    val lastAddress: String = "",
    val lastUsed: Long = 0,
) {
    fun toJson() = JSONObject().apply {
        put("hostId", hostId); put("name", name); put("fp", fingerprint); put("deviceId", deviceId)
        put("addresses", JSONArray(addresses)); put("macs", JSONArray(macs)); put("lastAddress", lastAddress); put("lastUsed", lastUsed)
    }

    companion object {
        fun fromJson(o: JSONObject) = KnownHost(
            o.getString("hostId"), o.optString("name"), o.getString("fp"), o.getString("deviceId"),
            o.optJSONArray("addresses").strings(), o.optJSONArray("macs").strings(), o.optString("lastAddress"), o.optLong("lastUsed"),
        )
    }
}

fun JSONArray?.strings(): List<String> = if (this == null) emptyList() else List(length()) { optString(it) }.filter { it.isNotEmpty() }

/** Réglages de diffusion choisis sur le téléphone. */
data class StreamPrefs(
    val profile: String = "balanced",
    val width: Int = 1920,
    val height: Int = 1080,
    val fps: Int = 60,
    val bitrate: Int = 20000,
    val codec: String = "auto",
    val audio: Boolean = true,
    val auto: Boolean = true,
)

/** Profils prêts à l'emploi : (largeur, hauteur, images/s, débit kb/s, codecs préférés). 0 × 0 = définition du PC. */
object Profiles {
    data class P(val w: Int, val h: Int, val fps: Int, val kbps: Int, val codecs: List<String>)

    val all = linkedMapOf(
        "eco" to P(854, 480, 30, 1500, listOf("hevc", "h264")),
        "4g" to P(1280, 720, 30, 4000, listOf("hevc", "h264")),
        "wifi_weak" to P(1280, 720, 60, 6000, listOf("hevc", "h264")),
        "5g" to P(1920, 1080, 60, 15000, listOf("hevc", "h264")),
        "competitive" to P(1920, 1080, 120, 30000, listOf("h264", "hevc")),
        "balanced" to P(1920, 1080, 60, 20000, listOf("h264", "hevc")),
        "high" to P(2560, 1440, 60, 40000, listOf("hevc", "h264")),
        "max" to P(0, 0, 120, 80000, listOf("hevc", "av1", "h264")),
    )
    val ids = all.keys.toList() + "custom"
}

data class PadPrefs(
    val leftDeadzone: Float = 0.10f,
    val rightDeadzone: Float = 0.10f,
    val triggerDeadzone: Float = 0.05f,
    val swapAbxy: Boolean = false,
    val phoneVibrate: Boolean = true,
    val touchOpacity: Float = 0.55f,
    val touchLayout: String = "default",
    /** Réaffectation : bouton XInput reçu → bouton XInput envoyé (bits). */
    val remap: Map<Int, Int> = emptyMap(),
)

data class InputPrefs(
    val touchMode: String = "trackpad", // trackpad | direct
    val sensitivity: Float = 1.6f,
    val showStats: Boolean = false,
    val captureMouse: Boolean = true,
)

class Store(ctx: Context) {
    private val sp: SharedPreferences = ctx.getSharedPreferences("zelynk", Context.MODE_PRIVATE)

    val hosts = mutableStateListOf<KnownHost>().apply { addAll(loadHosts()) }
    private val _stream = mutableStateOf(loadStream())
    val stream get() = _stream.value
    private val _pad = mutableStateOf(loadPad())
    val pad get() = _pad.value
    private val _input = mutableStateOf(loadInput())
    val input get() = _input.value
    private val _theme = mutableStateOf(sp.getString("theme", "dark") ?: "dark")
    val theme get() = _theme.value
    private val _updateChannel = mutableStateOf(sp.getString("updateChannel", null) ?: if ('-' in com.zelyvaro.zelynk.BuildConfig.VERSION_NAME) "beta" else "stable")
    val updateChannel get() = _updateChannel.value
    private val _autoUpdate = mutableStateOf(sp.getBoolean("autoUpdate", true))
    val autoUpdate get() = _autoUpdate.value
    var skippedVersion: String
        get() = sp.getString("skippedVersion", "") ?: ""
        set(v) = sp.edit { putString("skippedVersion", v) }

    private fun loadHosts(): List<KnownHost> = try {
        val a = JSONArray(sp.getString("hosts", "[]"))
        List(a.length()) { KnownHost.fromJson(a.getJSONObject(it)) }
    } catch (e: Exception) { emptyList() }

    private fun saveHosts() = sp.edit { putString("hosts", JSONArray(hosts.map { it.toJson() }).toString()) }

    fun upsertHost(h: KnownHost) {
        val i = hosts.indexOfFirst { it.hostId == h.hostId }
        if (i >= 0) hosts[i] = h else hosts.add(h)
        saveHosts()
    }

    fun touchHost(hostId: String, address: String, name: String? = null, addresses: List<String>? = null, macs: List<String>? = null) {
        val i = hosts.indexOfFirst { it.hostId == hostId }
        if (i < 0) return
        val h = hosts[i]
        hosts[i] = h.copy(
            lastAddress = address, lastUsed = System.currentTimeMillis(), name = name ?: h.name,
            addresses = (listOf(address) + (addresses ?: emptyList()) + h.addresses).distinct().take(8),
            macs = macs ?: h.macs,
        )
        saveHosts()
    }

    fun removeHost(hostId: String) { hosts.removeAll { it.hostId == hostId }; saveHosts() }

    private fun loadStream(): StreamPrefs {
        val o = json("stream") ?: return StreamPrefs()
        return StreamPrefs(
            o.optString("profile", "balanced"), o.optInt("width", 1920), o.optInt("height", 1080), o.optInt("fps", 60),
            o.optInt("bitrate", 20000), o.optString("codec", "auto"), o.optBoolean("audio", true), o.optBoolean("auto", true),
        )
    }

    fun setStream(s: StreamPrefs) {
        _stream.value = s
        put("stream", JSONObject().put("profile", s.profile).put("width", s.width).put("height", s.height).put("fps", s.fps)
            .put("bitrate", s.bitrate).put("codec", s.codec).put("audio", s.audio).put("auto", s.auto))
    }

    private fun loadPad(): PadPrefs {
        val o = json("pad") ?: return PadPrefs()
        val remap = mutableMapOf<Int, Int>()
        o.optJSONObject("remap")?.let { r -> r.keys().forEach { k -> k.toIntOrNull()?.let { remap[it] = r.optInt(k) } } }
        return PadPrefs(
            o.optDouble("ldz", 0.10).toFloat(), o.optDouble("rdz", 0.10).toFloat(), o.optDouble("tdz", 0.05).toFloat(),
            o.optBoolean("swap", false), o.optBoolean("phoneVibrate", true), o.optDouble("opacity", 0.55).toFloat(),
            o.optString("layout", "default"), remap,
        )
    }

    fun setPad(p: PadPrefs) {
        _pad.value = p
        val r = JSONObject(); p.remap.forEach { (k, v) -> r.put(k.toString(), v) }
        put("pad", JSONObject().put("ldz", p.leftDeadzone.toDouble()).put("rdz", p.rightDeadzone.toDouble()).put("tdz", p.triggerDeadzone.toDouble())
            .put("swap", p.swapAbxy).put("phoneVibrate", p.phoneVibrate).put("opacity", p.touchOpacity.toDouble()).put("layout", p.touchLayout).put("remap", r))
    }

    private fun loadInput(): InputPrefs {
        val o = json("input") ?: return InputPrefs()
        return InputPrefs(o.optString("touchMode", "trackpad"), o.optDouble("sens", 1.6).toFloat(),
            o.optBoolean("stats", false), o.optBoolean("capture", true))
    }

    fun setInput(i: InputPrefs) {
        _input.value = i
        put("input", JSONObject().put("touchMode", i.touchMode).put("sens", i.sensitivity.toDouble())
            .put("stats", i.showStats).put("capture", i.captureMouse))
    }

    fun setTheme(t: String) { _theme.value = t; sp.edit { putString("theme", t) } }
    fun setUpdateChannel(c: String) { _updateChannel.value = c; sp.edit { putString("updateChannel", c) } }
    fun setAutoUpdate(v: Boolean) { _autoUpdate.value = v; sp.edit { putBoolean("autoUpdate", v) } }

    /** Dispositions de la manette tactile, enregistrées par nom (JSON). */
    fun layouts(): Map<String, String> {
        val o = json("layouts") ?: return emptyMap()
        return o.keys().asSequence().associateWith { o.optString(it) }
    }

    fun saveLayout(name: String, json: String) { val o = json("layouts") ?: JSONObject(); o.put(name, json); put("layouts", o) }
    fun deleteLayout(name: String) { val o = json("layouts") ?: return; o.remove(name); put("layouts", o) }

    private fun json(k: String): JSONObject? = sp.getString(k, null)?.let { try { JSONObject(it) } catch (e: Exception) { null } }
    private fun put(k: String, o: JSONObject) = sp.edit { putString(k, o.toString()) }

    fun clearAll() { sp.edit { clear() }; hosts.clear() }
}
