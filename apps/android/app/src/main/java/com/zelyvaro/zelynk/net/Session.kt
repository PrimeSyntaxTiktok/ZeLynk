package com.zelyvaro.zelynk.net

import android.annotation.SuppressLint
import android.os.Build
import android.os.SystemClock
import android.util.Base64
import android.util.Log
import androidx.compose.runtime.getValue
import androidx.compose.runtime.mutableIntStateOf
import androidx.compose.runtime.mutableStateOf
import androidx.compose.runtime.setValue
import com.zelyvaro.zelynk.BuildConfig
import com.zelyvaro.zelynk.data.KnownHost
import com.zelyvaro.zelynk.data.Store
import com.zelyvaro.zelynk.data.strings
import com.zelyvaro.zelynk.proto.Bin
import com.zelyvaro.zelynk.proto.BinReader
import com.zelyvaro.zelynk.proto.Frame
import com.zelyvaro.zelynk.proto.FrameIO
import com.zelyvaro.zelynk.proto.Msg
import com.zelyvaro.zelynk.proto.Proto
import com.zelyvaro.zelynk.proto.bool
import com.zelyvaro.zelynk.proto.dataInput
import com.zelyvaro.zelynk.proto.int
import com.zelyvaro.zelynk.proto.str
import kotlinx.coroutines.CompletableDeferred
import kotlinx.coroutines.CoroutineScope
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.SupervisorJob
import kotlinx.coroutines.delay
import kotlinx.coroutines.flow.MutableSharedFlow
import kotlinx.coroutines.flow.asSharedFlow
import kotlinx.coroutines.launch
import kotlinx.coroutines.withContext
import kotlinx.coroutines.withTimeoutOrNull
import org.json.JSONArray
import org.json.JSONObject
import java.io.BufferedOutputStream
import java.io.DataInputStream
import java.io.IOException
import java.net.InetSocketAddress
import java.net.Socket
import java.security.SecureRandom
import java.security.cert.CertificateException
import java.security.cert.X509Certificate
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.LinkedBlockingDeque
import java.util.concurrent.TimeUnit
import java.util.concurrent.atomic.AtomicInteger
import javax.net.ssl.SSLContext
import javax.net.ssl.SSLSocket
import javax.net.ssl.X509TrustManager

data class Monitor(val index: Int, val name: String, val width: Int, val height: Int, val refresh: Int, val primary: Boolean)

data class Welcome(
    val hostId: String, val hostName: String, val version: String, val deviceId: String,
    val permissions: Map<String, Boolean>, val monitors: List<Monitor>, val codecs: List<String>,
    val gamepad: Boolean, val audio: Boolean, val endpoints: List<String>, val macs: List<String>,
) {
    fun can(p: String) = permissions[p] == true

    companion object {
        fun parse(o: JSONObject): Welcome {
            val perms = mutableMapOf<String, Boolean>()
            o.optJSONObject("permissions")?.let { p -> p.keys().forEach { perms[it] = p.optBoolean(it) } }
            val mons = o.optJSONArray("monitors")?.let { a ->
                List(a.length()) { i -> a.getJSONObject(i).let { m -> Monitor(m.int("index"), m.str("name"), m.int("width"), m.int("height"), m.int("refresh", 60), m.bool("primary")) } }
            } ?: emptyList()
            return Welcome(o.str("hostId"), o.str("hostName"), o.str("version"), o.str("deviceId"), perms, mons,
                o.optJSONArray("codecs").strings(), o.bool("gamepad"), o.bool("audio"), o.optJSONArray("endpoints").strings(), o.optJSONArray("macs").strings())
        }
    }
}

data class StreamInfo(val codec: String, val width: Int, val height: Int, val fps: Int, val bitrate: Int, val csd: ByteArray, val encoder: String, val monitor: Int, val monitorName: String)
data class AudioInfo(val codec: String, val rate: Int, val channels: Int, val frameMs: Int)

interface MediaSink {
    fun onStreamInfo(info: StreamInfo)
    fun onVideo(key: Boolean, ptsUs: Long, payload: ByteArray, offset: Int)
    fun onAudioInfo(info: AudioInfo)
    fun onAudio(payload: ByteArray, offset: Int)
}

/** Erreur lisible : le code est traduit par l'interface (strings err_*). */
class ZlError(val code: String, val detail: String = "") : Exception(code)

/** Ce que le téléphone sait de la cible avant de se connecter. */
data class Target(
    val endpoints: List<String>,
    val host: KnownHost? = null,
    val pin: String? = null,
    val expectedFp: String? = null,
    val viaQr: Boolean = false,
    val name: String = "",
)

enum class Phase { Idle, Connecting, AwaitingApproval, Connected, Reconnecting }

/**
 * Une connexion à un PC : TLS avec certificat épinglé, authentification par la clé de l'appareil,
 * puis échanges de trames. Une seule session active à la fois.
 */
class Session(private val store: Store, private val deviceName: () -> String) {
    private val scope = CoroutineScope(SupervisorJob() + Dispatchers.IO)

    var phase by mutableStateOf(Phase.Idle); private set
    var welcome by mutableStateOf<Welcome?>(null); private set
    var host by mutableStateOf<KnownHost?>(null); private set
    var address by mutableStateOf(""); private set
    var verificationCode by mutableStateOf<String?>(null); private set
    var streamInfo by mutableStateOf<StreamInfo?>(null); private set
    var streaming by mutableStateOf(false); private set
    var paused by mutableStateOf(false); private set
    var hostStats by mutableStateOf<JSONObject?>(null); private set
    var rttMs by mutableStateOf<Double?>(null); private set
    var lastError by mutableStateOf<ZlError?>(null)

    private val _events = MutableSharedFlow<Pair<String, String>>(extraBufferCapacity = 32)
    val events = _events.asSharedFlow()

    @Volatile var media: MediaSink? = null
    @Volatile var onRumble: ((slot: Int, large: Int, small: Int) -> Unit)? = null

    // Statistiques côté téléphone, remontées à l'hôte chaque seconde (ClientStats).
    @Volatile var decodeMs: Double = 0.0
    @Volatile var framesDecoded: Long = 0
    @Volatile var framesDropped: Long = 0
    @Volatile var bytesReceived: Long = 0
    var clientFps by mutableIntStateOf(0); private set
    var clientKbps by mutableIntStateOf(0); private set

    private var socket: SSLSocket? = null
    private var writer: Thread? = null
    private val queue = LinkedBlockingDeque<ByteArray>(4096)
    private val pending = ConcurrentHashMap<Int, CompletableDeferred<JSONObject>>()
    private val nextId = AtomicInteger(1)
    @Volatile private var closing = false
    private var lastTarget: Target? = null
    private var lastStart: JSONObject? = null
    private val clockStart = SystemClock.elapsedRealtimeNanos()
    private fun nowUs() = (SystemClock.elapsedRealtimeNanos() - clockStart) / 1000

    val connected: Boolean get() = phase == Phase.Connected

    // ------------------------------------------------------------------ connexion

    suspend fun connect(target: Target): Result<Welcome> = withContext(Dispatchers.IO) {
        disconnect(silent = true)
        closing = false
        lastTarget = target
        phase = Phase.Connecting
        lastError = null
        verificationCode = null
        val r = runCatching { open(target) }
        val err = r.exceptionOrNull() ?: return@withContext r
        phase = Phase.Idle
        val e = err as? ZlError ?: ZlError("unreachable", err.message ?: "")
        lastError = e
        Result.failure(e)
    }

    private fun open(target: Target): Welcome {
        val order = buildList {
            target.host?.lastAddress?.takeIf { it.isNotEmpty() }?.let { add(it) }
            addAll(target.endpoints)
            target.host?.addresses?.let { addAll(it) }
        }.distinct()
        if (order.isEmpty()) throw ZlError("no_address")
        var last: Exception = ZlError("unreachable")
        for (ep in order) {
            val (h, port) = Endpoints.parse(ep) ?: continue
            try {
                return handshake(h, port, Endpoints.format(h, port), target)
            } catch (e: ZlError) {
                // Une réponse de l'hôte (refus, code faux…) est définitive : inutile d'essayer les autres adresses.
                if (e.code != "unreachable" && e.code != "timeout") throw e
                last = e
            } catch (e: Exception) {
                Log.i(TAG, "Connexion à $ep impossible : ${e.message}")
                last = ZlError("unreachable", e.message ?: "")
            }
        }
        throw last
    }

    private fun handshake(h: String, port: Int, ep: String, target: Target): Welcome {
        val raw = Socket()
        raw.tcpNoDelay = true
        raw.receiveBufferSize = 4 * 1024 * 1024
        raw.connect(InetSocketAddress(h, port), 3500)
        var seenFp: ByteArray? = null
        val pinned = (target.host?.fingerprint ?: target.expectedFp)?.lowercase()
        // Épinglage du certificat du PC (empreinte SHA-256 enregistrée à l'association) : plus strict qu'une AC.
        val tm = @SuppressLint("CustomX509TrustManager") object : X509TrustManager {
            override fun checkClientTrusted(chain: Array<out X509Certificate>?, authType: String?) = throw CertificateException()
            override fun checkServerTrusted(chain: Array<out X509Certificate>, authType: String?) {
                val fp = Crypto.sha256(chain[0].encoded)
                seenFp = fp
                // Sans empreinte connue (code saisi à la main), la sécurité repose sur le code de
                // vérification affiché des deux côtés et sur l'approbation sur le PC.
                if (pinned != null && Crypto.hex(fp) != pinned) throw CertificateException("fingerprint")
            }
            override fun getAcceptedIssuers(): Array<X509Certificate> = emptyArray()
        }
        val ctx = SSLContext.getInstance("TLS").apply { init(null, arrayOf(tm), SecureRandom()) }
        val ssl = try {
            (ctx.socketFactory.createSocket(raw, h, port, true) as SSLSocket).apply {
                soTimeout = 15000
                enabledProtocols = supportedProtocols.filter { it == "TLSv1.3" || it == "TLSv1.2" }.toTypedArray()
                startHandshake()
            }
        } catch (e: Exception) {
            raw.close()
            if (seenFp != null && pinned != null && Crypto.hex(seenFp) != pinned) throw ZlError("fingerprint")
            throw ZlError("unreachable", e.message ?: "")
        }
        val fp = seenFp ?: run { ssl.close(); throw ZlError("unreachable") }
        val input = ssl.inputStream.dataInput()
        val out = BufferedOutputStream(ssl.outputStream, 64 * 1024)
        fun send(type: Int, o: JSONObject) { out.write(FrameIO.encode(type, o)); out.flush() }
        fun expect(): Frame = FrameIO.read(input) ?: throw ZlError("closed")

        try {
            send(Msg.HELLO, JSONObject().put("proto", Proto.VERSION).put("version", BuildConfig.VERSION_NAME)
                .put("name", deviceName()).put("model", DeviceIdentity.model).put("os", "Android ${Build.VERSION.RELEASE}"))
            val ch = expect()
            if (ch.type == Msg.ERROR) throw ZlError(ch.json.str("code", "protocol"))
            if (ch.type != Msg.CHALLENGE) throw ZlError("protocol")
            val c = ch.json
            val nonce = Base64.decode(c.str("nonce"), Base64.DEFAULT)
            val hostId = c.str("hostId")
            val pub = DeviceIdentity.publicKey

            val known = target.host ?: store.hosts.firstOrNull { it.hostId == hostId && it.fingerprint == Crypto.hex(fp) }
            if (known != null && target.pin == null) {
                val sig = DeviceIdentity.sign(Crypto.concat(Proto.AUTH_CONTEXT.toByteArray(Charsets.US_ASCII), nonce, fp))
                send(Msg.AUTH, JSONObject().put("deviceId", known.deviceId).put("sig", b64(sig)))
            } else {
                val pin = target.pin ?: throw ZlError("not_paired")
                if (!c.bool("pairing")) throw ZlError("pairing_closed")
                val sig = DeviceIdentity.sign(Crypto.concat(Proto.PAIR_CONTEXT.toByteArray(Charsets.US_ASCII), nonce, fp, pub))
                verificationCode = Crypto.verificationCode(fp, pub)
                send(Msg.PAIR_REQUEST, JSONObject().put("name", deviceName()).put("model", DeviceIdentity.model)
                    .put("os", "Android ${Build.VERSION.RELEASE}").put("type", "phone").put("publicKey", b64(pub))
                    .put("sig", b64(sig)).put("pinProof", b64(Crypto.pinProof(pin, nonce, fp, pub))).put("qr", target.viaQr))
                ssl.soTimeout = 140_000 // l'approbation sur le PC peut prendre jusqu'à 2 minutes
                while (true) {
                    val f = expect()
                    when (f.type) {
                        Msg.EVENT -> if (f.json.str("ev") == "pairingPending") phase = Phase.AwaitingApproval
                        Msg.ERROR -> throw ZlError(f.json.str("code", "protocol"))
                        Msg.PAIR_RESULT -> {
                            val r = f.json
                            if (!r.bool("ok")) throw ZlError("refused")
                            store.upsertHost(KnownHost(hostId, c.str("hostName", target.name), Crypto.hex(fp), r.str("deviceId"), listOf(ep), lastAddress = ep, lastUsed = System.currentTimeMillis()))
                            break
                        }
                        else -> throw ZlError("protocol")
                    }
                }
                ssl.soTimeout = 15000
            }

            val w = expect()
            if (w.type == Msg.ERROR) {
                val code = w.json.str("code", "protocol")
                throw ZlError(code)
            }
            if (w.type != Msg.WELCOME) throw ZlError("protocol")
            val welcome = Welcome.parse(w.json)
            ssl.soTimeout = 0
            store.touchHost(hostId, ep, welcome.hostName, welcome.endpoints, welcome.macs.takeIf { it.isNotEmpty() })
            this.host = store.hosts.firstOrNull { it.hostId == hostId }
            this.welcome = welcome
            this.address = ep
            this.socket = ssl
            phase = Phase.Connected
            startIo(ssl, input, out)
            return welcome
        } catch (e: ZlError) {
            try { ssl.close() } catch (_: Exception) { }
            throw e
        } catch (e: java.net.SocketTimeoutException) {
            try { ssl.close() } catch (_: Exception) { }
            throw ZlError("timeout")
        } catch (e: IOException) {
            try { ssl.close() } catch (_: Exception) { }
            throw ZlError("unreachable", e.message ?: "")
        }
    }

    private fun b64(b: ByteArray) = Base64.encodeToString(b, Base64.NO_WRAP)

    private fun startIo(ssl: SSLSocket, input: DataInputStream, out: BufferedOutputStream) {
        queue.clear()
        writer = Thread({
            try {
                while (!closing) {
                    val b = queue.poll(500, TimeUnit.MILLISECONDS) ?: continue
                    out.write(b)
                    var more = queue.poll()
                    while (more != null) { out.write(more); more = queue.poll() }
                    out.flush()
                }
            } catch (_: Exception) { }
        }, "zelynk-writer").apply { priority = Thread.MAX_PRIORITY; start() }

        Thread({
            var reason = "closed"
            try {
                while (!closing) {
                    val f = FrameIO.read(input) ?: break
                    if (f.type == Msg.BYE) { reason = try { f.json.str("reason", "closed") } catch (_: Exception) { "closed" }; break }
                    handle(f)
                }
            } catch (e: Exception) {
                if (!closing) Log.i(TAG, "Lecture interrompue : ${e.message}")
                reason = "lost"
            }
            onClosed(ssl, reason)
        }, "zelynk-reader").apply { priority = Thread.MAX_PRIORITY; start() }

        scope.launch { tickLoop(ssl) }
    }

    private suspend fun tickLoop(ssl: SSLSocket) {
        var lastFrames = framesDecoded
        var lastBytes = bytesReceived
        while (socket === ssl && !closing) {
            delay(1000)
            send(Msg.PING, Bin().i64(nowUs()).toArray())
            val fr = framesDecoded; val by = bytesReceived
            clientFps = (fr - lastFrames).toInt(); clientKbps = ((by - lastBytes) * 8 / 1000).toInt()
            lastFrames = fr; lastBytes = by
            if (streaming) {
                send(Msg.CLIENT_STATS, JSONObject().put("fps", clientFps).put("kbps", clientKbps).put("decodeMs", Math.round(decodeMs * 10) / 10.0)
                    .put("dropped", framesDropped).put("rtt", rttMs ?: JSONObject.NULL))
            }
        }
    }

    private fun handle(f: Frame) {
        when (f.type) {
            Msg.VIDEO -> {
                bytesReceived += f.payload.size
                if (f.payload.size > 9) media?.onVideo(f.payload[0].toInt() and 1 == 1, BinReader(f.payload, 1).i64(), f.payload, 9)
            }
            Msg.AUDIO -> { bytesReceived += f.payload.size; if (f.payload.size > 8) media?.onAudio(f.payload, 8) }
            Msg.STREAM_INFO -> {
                val o = f.json
                val info = StreamInfo(o.str("codec"), o.int("width"), o.int("height"), o.int("fps"), o.int("bitrate"),
                    Base64.decode(o.str("csd"), Base64.DEFAULT), o.str("encoder"), o.int("monitor"), o.str("monitorName"))
                streamInfo = info
                streaming = true
                media?.onStreamInfo(info)
            }
            Msg.AUDIO_INFO -> f.json.let { media?.onAudioInfo(AudioInfo(it.str("codec"), it.int("rate", 48000), it.int("channels", 2), it.int("frameMs", 10))) }
            Msg.RUMBLE -> BinReader(f.payload).let { onRumble?.invoke(it.u8(), it.u8(), it.u8()) }
            Msg.PING -> send(Msg.PONG, f.payload)
            Msg.PONG -> if (f.payload.size >= 8) rttMs = (nowUs() - BinReader(f.payload).i64()) / 1000.0
            Msg.HOST_STATS -> hostStats = f.json
            Msg.RESPONSE -> f.json.let { pending.remove(it.int("id"))?.complete(it) }
            Msg.EVENT -> {
                val o = f.json
                val ev = o.str("ev")
                when (ev) {
                    "paused" -> paused = true
                    "resumed" -> paused = false
                    "streamError" -> streaming = false
                }
                _events.tryEmit(ev to o.str("detail"))
            }
            else -> Unit // types inconnus ignorés (versions futures)
        }
    }

    private fun onClosed(ssl: SSLSocket, reason: String) {
        if (socket !== ssl) return
        try { ssl.close() } catch (_: Exception) { }
        socket = null
        pending.values.forEach { it.completeExceptionally(ZlError("closed")) }
        pending.clear()
        val wasStreaming = streaming
        streaming = false
        if (closing) return
        val target = lastTarget
        // Coupure réseau (changement Wi-Fi ↔ 4G…) : nouvelles tentatives automatiques.
        if (reason == "lost" && target != null && host != null) {
            phase = Phase.Reconnecting
            scope.launch {
                for (attempt in 1..5) {
                    delay(1000L * attempt)
                    if (closing) return@launch
                    val t = target.copy(host = store.hosts.firstOrNull { it.hostId == host?.hostId } ?: target.host, pin = null)
                    val ok = runCatching { open(t) }.isSuccess
                    if (ok) {
                        if (wasStreaming) lastStart?.let { send(Msg.START_STREAM, it) }
                        _events.tryEmit("reconnected" to "")
                        return@launch
                    }
                }
                phase = Phase.Idle
                lastError = ZlError("lost")
                _events.tryEmit("closed" to "lost")
            }
        } else {
            phase = Phase.Idle
            if (reason != "closed") lastError = ZlError(if (reason == "revoked") "revoked" else reason)
            _events.tryEmit("closed" to reason)
        }
    }

    fun disconnect(silent: Boolean = false) {
        val s = socket
        closing = true
        if (s != null) {
            send(Msg.RELEASE_ALL, ByteArray(0))
            send(Msg.BYE, JSONObject().put("reason", "user"))
            Thread.sleep(80)
            try { s.close() } catch (_: Exception) { }
        }
        socket = null
        streaming = false
        streamInfo = null
        paused = false
        hostStats = null
        rttMs = null
        if (!silent) { welcome = null; phase = Phase.Idle }
    }

    // ------------------------------------------------------------------ envoi

    fun send(type: Int, payload: ByteArray) {
        if (socket == null) return
        if (!queue.offer(FrameIO.encode(type, payload))) Log.w(TAG, "File d'envoi pleine")
    }

    fun send(type: Int, o: JSONObject) = send(type, o.toString().toByteArray(Charsets.UTF_8))

    suspend fun request(op: String, args: JSONObject = JSONObject(), timeoutMs: Long = 20000): JSONObject {
        if (socket == null) throw ZlError("closed")
        val id = nextId.getAndIncrement()
        val d = CompletableDeferred<JSONObject>()
        pending[id] = d
        send(Msg.REQUEST, JSONObject().put("id", id).put("op", op).put("args", args))
        val r = withTimeoutOrNull(timeoutMs) { d.await() } ?: run { pending.remove(id); throw ZlError("timeout") }
        if (!r.optBoolean("ok")) throw ZlError(r.optString("error", "failed"))
        return r
    }

    fun startStream(o: JSONObject) {
        lastStart = o
        streamInfo = null
        framesDecoded = 0; framesDropped = 0
        send(Msg.START_STREAM, o)
    }

    fun stopStream() {
        lastStart = null
        streaming = false
        streamInfo = null
        send(Msg.RELEASE_ALL, ByteArray(0))
        send(Msg.STOP_STREAM, ByteArray(0))
    }

    fun requestKeyframe() = send(Msg.KEYFRAME_REQUEST, ByteArray(0))

    // Entrées
    fun mouseMove(dx: Int, dy: Int) = send(Msg.MOUSE_MOVE, Bin(4).i16(dx).i16(dy).toArray())
    fun mouseAbs(nx: Float, ny: Float) = send(Msg.MOUSE_ABS, Bin(4).u16((nx.coerceIn(0f, 1f) * 65535).toInt()).u16((ny.coerceIn(0f, 1f) * 65535).toInt()).toArray())
    fun mouseButton(btn: Int, down: Boolean) = send(Msg.MOUSE_BUTTON, Bin(2).u8(btn).u8(if (down) 1 else 0).toArray())
    fun wheel(v: Int, h: Int = 0) = send(Msg.WHEEL, Bin(4).i16(v).i16(h).toArray())
    fun key(scan: Int, down: Boolean) = send(Msg.KEY, Bin(3).u16(scan).u8(if (down) 1 else 0).toArray())
    fun text(s: String) { if (s.isNotEmpty()) send(Msg.TEXT, s.toByteArray(Charsets.UTF_8)) }
    fun releaseAll() = send(Msg.RELEASE_ALL, ByteArray(0))
    fun gamepad(slot: Int, buttons: Int, lt: Int, rt: Int, lx: Int, ly: Int, rx: Int, ry: Int) =
        send(Msg.GAMEPAD, Bin(14).u8(slot).u16(buttons).u8(lt).u8(rt).i16(lx).i16(ly).i16(rx).i16(ry).toArray())
    fun gamepadRemove(slot: Int) = send(Msg.GAMEPAD_REMOVE, Bin(1).u8(slot).toArray())

    /** Envoi d'un fichier par blocs de 256 Ko, vérifié par SHA-256 côté PC. */
    suspend fun sendFile(name: String, size: Long, open: () -> java.io.InputStream, progress: (Float) -> Unit): String {
        val begin = request("file.begin", JSONObject().put("name", name).put("size", size))
        val transfer = begin.optInt("data")
        val md = java.security.MessageDigest.getInstance("SHA-256")
        var sent = 0L
        withContext(Dispatchers.IO) {
            open().use { ins ->
                val buf = ByteArray(256 * 1024)
                while (true) {
                    val n = ins.read(buf)
                    if (n <= 0) break
                    md.update(buf, 0, n)
                    while (queue.size > 64) delay(5) // ne pas noyer la file : les entrées restent prioritaires
                    send(Msg.FILE_CHUNK, Bin(4 + n).i32(transfer).bytes(buf, 0, n).toArray())
                    sent += n
                    progress(if (size > 0) sent.toFloat() / size else 0f)
                }
            }
        }
        val end = request("file.end", JSONObject().put("transfer", transfer).put("sha256", Crypto.hex(md.digest())), 120000)
        return end.optString("data")
    }

    fun monitorsFor(w: Welcome?) = w?.monitors ?: emptyList()

    companion object {
        const val TAG = "ZeLynk"
    }
}

fun JSONArray.objects(): List<JSONObject> = List(length()) { getJSONObject(it) }
