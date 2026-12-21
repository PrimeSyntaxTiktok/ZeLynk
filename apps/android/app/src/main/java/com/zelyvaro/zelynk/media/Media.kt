package com.zelyvaro.zelynk.media

import android.media.AudioAttributes
import android.media.AudioFormat
import android.media.AudioTrack
import android.media.MediaCodec
import android.media.MediaCodecInfo
import android.media.MediaCodecList
import android.media.MediaFormat
import android.os.Build
import android.os.SystemClock
import android.util.Log
import android.view.Surface
import com.zelyvaro.zelynk.net.AudioInfo
import com.zelyvaro.zelynk.net.MediaSink
import com.zelyvaro.zelynk.net.Session
import com.zelyvaro.zelynk.net.StreamInfo
import java.nio.ByteBuffer
import java.nio.ByteOrder
import java.util.concurrent.ArrayBlockingQueue
import java.util.concurrent.TimeUnit

/** Décodeurs matériels présents sur ce téléphone. */
object Codecs {
    fun mime(codec: String) = when (codec) { "hevc" -> MediaFormat.MIMETYPE_VIDEO_HEVC; "av1" -> "video/av01"; else -> MediaFormat.MIMETYPE_VIDEO_AVC }

    private val decoders: List<MediaCodecInfo> by lazy { MediaCodecList(MediaCodecList.REGULAR_CODECS).codecInfos.filter { !it.isEncoder } }

    private fun hardware(i: MediaCodecInfo) = if (Build.VERSION.SDK_INT >= 29) i.isHardwareAccelerated
        else !i.name.startsWith("OMX.google.") && !i.name.startsWith("c2.android.")

    fun find(codec: String, hardwareOnly: Boolean): MediaCodecInfo? {
        val m = mime(codec)
        val all = decoders.filter { i -> i.supportedTypes.any { it.equals(m, true) } }
        return all.firstOrNull { hardware(it) } ?: if (hardwareOnly) null else all.firstOrNull()
    }

    /** Codecs utilisables : HEVC et AV1 seulement avec un décodeur matériel (le logiciel ne tient pas le débit). */
    fun supported(): List<String> = buildList {
        if (find("hevc", true) != null) add("hevc")
        if (find("av1", true) != null) add("av1")
        if (find("h264", false) != null) add("h264")
    }

    fun supports(codec: String, w: Int, h: Int, fps: Int): Boolean {
        val i = find(codec, codec != "h264") ?: return false
        return try {
            val caps = i.getCapabilitiesForType(mime(codec)).videoCapabilities ?: return false
            caps.areSizeAndRateSupported(w, h, fps.toDouble()) || caps.isSizeSupported(w, h)
        } catch (e: Exception) { true }
    }

    fun lowLatency(codec: String): Boolean {
        if (Build.VERSION.SDK_INT < 30) return false
        val i = find(codec, false) ?: return false
        return try { i.getCapabilitiesForType(mime(codec)).isFeatureSupported(MediaCodecInfo.CodecCapabilities.FEATURE_LowLatency) } catch (e: Exception) { false }
    }
}

/**
 * Lecture du flux : vidéo décodée par MediaCodec directement sur la surface d'affichage (aucune copie),
 * audio Opus décodé par MediaCodec puis joué par un AudioTrack basse latence.
 */
class MediaPlayer(private val session: Session) : MediaSink {
    private class VFrame(val key: Boolean, val pts: Long, val data: ByteArray, val off: Int, val at: Long)

    private val vq = ArrayBlockingQueue<VFrame>(90)
    private val aq = ArrayBlockingQueue<ByteArray>(64)
    @Volatile private var surface: Surface? = null
    @Volatile private var info: StreamInfo? = null
    @Volatile private var audioInfo: AudioInfo? = null
    @Volatile private var running = true
    @Volatile private var reconfigure = false
    @Volatile private var newStream = false
    @Volatile var muted = false
    private var lastKeyRequest = 0L
    private val videoThread = Thread(::videoLoop, "zelynk-video").apply { priority = Thread.MAX_PRIORITY }
    private val audioThread = Thread(::audioLoop, "zelynk-audio").apply { priority = Thread.MAX_PRIORITY }

    init { videoThread.start(); audioThread.start() }

    fun setSurface(s: Surface?) { surface = s; reconfigure = true }

    override fun onStreamInfo(info: StreamInfo) { this.info = info; vq.clear(); newStream = true; reconfigure = true }

    override fun onVideo(key: Boolean, ptsUs: Long, payload: ByteArray, offset: Int) {
        val f = VFrame(key, ptsUs, payload, offset, SystemClock.elapsedRealtimeNanos())
        // Retard accumulé (réseau ou décodeur lent) : on vide la file et on repart sur une image clé.
        if (!key && vq.size > 8) {
            session.framesDropped += vq.size
            vq.clear()
            askKeyframe()
            return
        }
        if (!vq.offer(f)) { vq.clear(); askKeyframe() }
    }

    private fun askKeyframe() {
        val now = SystemClock.elapsedRealtime()
        if (now - lastKeyRequest > 1000) { lastKeyRequest = now; session.requestKeyframe() }
    }

    override fun onAudioInfo(info: AudioInfo) { audioInfo = info; aq.clear() }

    override fun onAudio(payload: ByteArray, offset: Int) {
        if (muted) return
        val pkt = payload.copyOfRange(offset, payload.size)
        if (!aq.offer(pkt)) { aq.poll(); aq.offer(pkt) }
    }

    fun release() {
        running = false
        videoThread.interrupt(); audioThread.interrupt()
    }

    // ----------------------------------------------------------------- vidéo

    private fun videoLoop() {
        var codec: MediaCodec? = null
        var waitKey = true
        val sent = HashMap<Long, Long>()
        val bi = MediaCodec.BufferInfo()
        var avg = 0.0
        while (running) {
            try {
                if (reconfigure) {
                    reconfigure = false
                    codec?.let { c -> try { c.stop() } catch (_: Exception) { }; c.release() }
                    codec = null
                    val s = surface; val inf = info
                    if (s != null && s.isValid && inf != null) {
                        codec = createDecoder(inf, s)
                        waitKey = true
                        sent.clear()
                        // Nouveau flux : il commence par une image clé. Nouvelle surface en cours de flux : on en redemande une.
                        if (!newStream) askKeyframe()
                        newStream = false
                    }
                }
                val c = codec
                val f = vq.poll(4, TimeUnit.MILLISECONDS)
                if (c == null) continue
                if (f != null) {
                    if (waitKey && !f.key) { session.framesDropped++ } else {
                        waitKey = false
                        val idx = c.dequeueInputBuffer(20_000)
                        if (idx >= 0) {
                            val buf = c.getInputBuffer(idx)!!
                            val len = f.data.size - f.off
                            if (len > buf.capacity()) {
                                c.queueInputBuffer(idx, 0, 0, f.pts, 0)
                                waitKey = true; askKeyframe()
                            } else {
                                buf.clear(); buf.put(f.data, f.off, len)
                                c.queueInputBuffer(idx, 0, len, f.pts, if (f.key) MediaCodec.BUFFER_FLAG_KEY_FRAME else 0)
                                sent[f.pts] = f.at
                                if (sent.size > 120) sent.clear()
                            }
                        } else {
                            session.framesDropped++
                        }
                    }
                }
                // Sortie : chaque image est affichée dès qu'elle est prête.
                while (true) {
                    val o = c.dequeueOutputBuffer(bi, 0)
                    if (o >= 0) {
                        c.releaseOutputBuffer(o, true)
                        session.framesDecoded++
                        sent.remove(bi.presentationTimeUs)?.let { t ->
                            val ms = (SystemClock.elapsedRealtimeNanos() - t) / 1e6
                            avg = if (avg == 0.0) ms else avg * 0.9 + ms * 0.1
                            session.decodeMs = avg
                        }
                    } else if (o == MediaCodec.INFO_TRY_AGAIN_LATER) break
                }
            } catch (e: InterruptedException) {
                break
            } catch (e: Exception) {
                Log.w(Session.TAG, "Décodeur vidéo : ${e.message}")
                reconfigure = true
                SystemClock.sleep(50)
            }
        }
        codec?.let { try { it.stop() } catch (_: Exception) { }; it.release() }
    }

    private fun createDecoder(inf: StreamInfo, s: Surface): MediaCodec {
        val mime = Codecs.mime(inf.codec)
        val fmt = MediaFormat.createVideoFormat(mime, inf.width, inf.height)
        when (inf.codec) {
            "h264" -> {
                val nals = splitAnnexB(inf.csd)
                val sps = nals.firstOrNull { (it[it.indexOfStart()] .toInt() and 0x1F) == 7 }
                val pps = nals.firstOrNull { (it[it.indexOfStart()].toInt() and 0x1F) == 8 }
                if (sps != null && pps != null) {
                    fmt.setByteBuffer("csd-0", ByteBuffer.wrap(sps)); fmt.setByteBuffer("csd-1", ByteBuffer.wrap(pps))
                } else fmt.setByteBuffer("csd-0", ByteBuffer.wrap(inf.csd))
            }
            else -> if (inf.csd.isNotEmpty()) fmt.setByteBuffer("csd-0", ByteBuffer.wrap(inf.csd))
        }
        fmt.setInteger(MediaFormat.KEY_MAX_INPUT_SIZE, maxOf(inf.width * inf.height, 1 shl 20))
        if (Build.VERSION.SDK_INT >= 30 && Codecs.lowLatency(inf.codec)) fmt.setInteger(MediaFormat.KEY_LOW_LATENCY, 1)
        fmt.setInteger(MediaFormat.KEY_PRIORITY, 0)
        val c = MediaCodec.createDecoderByType(mime)
        // Clés propres aux fabricants pour le mode faible latence (ignorées ailleurs).
        val n = c.name.lowercase()
        when {
            n.contains("qti") || n.contains("qcom") -> fmt.setInteger("vendor.qti-ext-dec-low-latency.enable", 1)
            n.contains("exynos") -> fmt.setInteger("vendor.rtc-ext-dec-low-latency.enable", 1)
            n.contains("hisi") -> fmt.setInteger("vendor.hisi-ext-low-latency-video-dec.video-scene-for-low-latency-req", 1)
        }
        c.configure(fmt, s, null, 0)
        c.setVideoScalingMode(MediaCodec.VIDEO_SCALING_MODE_SCALE_TO_FIT)
        c.start()
        Log.i(Session.TAG, "Décodeur ${c.name} : ${inf.codec} ${inf.width}×${inf.height}@${inf.fps}")
        return c
    }

    private fun ByteArray.indexOfStart(): Int = if (size > 4 && this[2].toInt() == 1) 3 else 4

    private fun splitAnnexB(b: ByteArray): List<ByteArray> {
        val starts = mutableListOf<Int>()
        var i = 0
        while (i + 3 < b.size) {
            if (b[i].toInt() == 0 && b[i + 1].toInt() == 0 && (b[i + 2].toInt() == 1 || (b[i + 2].toInt() == 0 && b[i + 3].toInt() == 1))) {
                starts.add(i); i += 3
            } else i++
        }
        return starts.mapIndexed { k, s -> b.copyOfRange(s, if (k + 1 < starts.size) starts[k + 1] else b.size) }
    }

    // ----------------------------------------------------------------- audio

    private fun audioLoop() {
        var codec: MediaCodec? = null
        var track: AudioTrack? = null
        var current: AudioInfo? = null
        val bi = MediaCodec.BufferInfo()
        var pcm = ByteArray(0)
        var written = 0L
        while (running) {
            try {
                val want = audioInfo
                if (want != current) {
                    codec?.let { try { it.stop() } catch (_: Exception) { }; it.release() }
                    track?.let { try { it.stop() } catch (_: Exception) { }; it.release() }
                    codec = null; track = null; current = want; written = 0
                    if (want != null && want.codec == "opus") {
                        codec = opusDecoder(want)
                        track = audioTrack(want)
                    }
                }
                val pkt = aq.poll(20, TimeUnit.MILLISECONDS) ?: continue
                val c = codec ?: continue
                val t = track ?: continue
                val idx = c.dequeueInputBuffer(10_000)
                if (idx >= 0) {
                    c.getInputBuffer(idx)!!.apply { clear(); put(pkt) }
                    c.queueInputBuffer(idx, 0, pkt.size, 0, 0)
                }
                while (true) {
                    val o = c.dequeueOutputBuffer(bi, 0)
                    if (o < 0) break
                    val buf = c.getOutputBuffer(o)!!
                    if (pcm.size < bi.size) pcm = ByteArray(bi.size)
                    buf.position(bi.offset); buf.get(pcm, 0, bi.size)
                    c.releaseOutputBuffer(o, false)
                    // Plus de 80 ms en attente dans l'AudioTrack : on saute ce paquet pour rattraper le direct.
                    val frameBytes = 2 * (current?.channels ?: 2)
                    val queued = written / frameBytes - t.playbackHeadPosition.toLong()
                    if (queued > (current?.rate ?: 48000) * 80 / 1000) continue
                    t.write(pcm, 0, bi.size)
                    written += bi.size
                }
            } catch (e: InterruptedException) {
                break
            } catch (e: Exception) {
                Log.w(Session.TAG, "Audio : ${e.message}")
                current = null
                SystemClock.sleep(100)
            }
        }
        codec?.let { try { it.stop() } catch (_: Exception) { }; it.release() }
        track?.let { try { it.stop() } catch (_: Exception) { }; it.release() }
    }

    private fun opusDecoder(a: AudioInfo): MediaCodec {
        val fmt = MediaFormat.createAudioFormat(MediaFormat.MIMETYPE_AUDIO_OPUS, a.rate, a.channels)
        // En-tête OpusHead (RFC 7845) + délais exigés par MediaCodec.
        val head = ByteBuffer.allocate(19).order(ByteOrder.LITTLE_ENDIAN)
        head.put("OpusHead".toByteArray(Charsets.US_ASCII)).put(1).put(a.channels.toByte()).putShort(0).putInt(a.rate).putShort(0).put(0)
        head.flip()
        fmt.setByteBuffer("csd-0", head)
        fmt.setByteBuffer("csd-1", ByteBuffer.allocate(8).order(ByteOrder.nativeOrder()).putLong(0).apply { flip() })
        fmt.setByteBuffer("csd-2", ByteBuffer.allocate(8).order(ByteOrder.nativeOrder()).putLong(80_000_000).apply { flip() })
        return MediaCodec.createDecoderByType(MediaFormat.MIMETYPE_AUDIO_OPUS).apply { configure(fmt, null, null, 0); start() }
    }

    private fun audioTrack(a: AudioInfo): AudioTrack {
        val mask = if (a.channels == 1) AudioFormat.CHANNEL_OUT_MONO else AudioFormat.CHANNEL_OUT_STEREO
        val min = AudioTrack.getMinBufferSize(a.rate, mask, AudioFormat.ENCODING_PCM_16BIT)
        val t = AudioTrack.Builder()
            .setAudioAttributes(AudioAttributes.Builder().setUsage(AudioAttributes.USAGE_GAME).setContentType(AudioAttributes.CONTENT_TYPE_MOVIE).build())
            .setAudioFormat(AudioFormat.Builder().setEncoding(AudioFormat.ENCODING_PCM_16BIT).setSampleRate(a.rate).setChannelMask(mask).build())
            .setBufferSizeInBytes(maxOf(min, a.rate * 2 * a.channels / 20))
            .setTransferMode(AudioTrack.MODE_STREAM)
            .setPerformanceMode(AudioTrack.PERFORMANCE_MODE_LOW_LATENCY)
            .build()
        t.play()
        return t
    }
}
