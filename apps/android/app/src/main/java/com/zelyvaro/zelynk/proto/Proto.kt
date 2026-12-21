package com.zelyvaro.zelynk.proto

import org.json.JSONObject
import java.io.DataInputStream
import java.io.EOFException
import java.io.IOException
import java.io.InputStream
import java.nio.ByteBuffer
import java.nio.ByteOrder

/** Constantes du protocole ZeLynk v1 : identiques à core/protocol/Proto.cs (voir docs/protocol.md). */
object Proto {
    const val VERSION = 1
    const val TCP_PORT = 48100
    const val DISCOVERY_PORT = 48101
    const val MAX_FRAME = 16 * 1024 * 1024
    const val DISCOVERY_QUERY = "ZELYNK?1"
    const val AUTH_CONTEXT = "ZeLynk-auth-v1"
    const val PAIR_CONTEXT = "ZeLynk-pair-v1"
}

object Msg {
    const val HELLO = 0x01
    const val CHALLENGE = 0x02
    const val AUTH = 0x03
    const val PAIR_REQUEST = 0x04
    const val PAIR_RESULT = 0x05
    const val WELCOME = 0x06
    const val ERROR = 0x07
    const val START_STREAM = 0x10
    const val STREAM_INFO = 0x11
    const val VIDEO = 0x12
    const val AUDIO_INFO = 0x13
    const val AUDIO = 0x14
    const val STOP_STREAM = 0x15
    const val KEYFRAME_REQUEST = 0x16
    const val MOUSE_MOVE = 0x20
    const val MOUSE_ABS = 0x21
    const val MOUSE_BUTTON = 0x22
    const val WHEEL = 0x23
    const val KEY = 0x24
    const val TEXT = 0x25
    const val GAMEPAD = 0x26
    const val GAMEPAD_REMOVE = 0x27
    const val RUMBLE = 0x28
    const val RELEASE_ALL = 0x29
    const val PING = 0x30
    const val PONG = 0x31
    const val CLIENT_STATS = 0x32
    const val HOST_STATS = 0x33
    const val REQUEST = 0x40
    const val RESPONSE = 0x41
    const val EVENT = 0x42
    const val BLOB = 0x43
    const val FILE_CHUNK = 0x50
    const val BYE = 0x7F
}

class Frame(val type: Int, val payload: ByteArray) {
    val text: String get() = String(payload, Charsets.UTF_8)
    val json: JSONObject get() = try { JSONObject(text) } catch (e: Exception) { throw ProtocolException("JSON attendu") }
}

class ProtocolException(message: String) : IOException(message)

object FrameIO {
    /** Lit une trame ; renvoie null si le flux est terminé proprement. */
    fun read(input: DataInputStream): Frame? {
        val type = input.read()
        if (type < 0) return null
        val len = try { input.readInt() } catch (e: EOFException) { return null }
        if (len < 0 || len > Proto.MAX_FRAME) throw ProtocolException("Trame trop grande")
        val payload = ByteArray(len)
        if (len > 0) input.readFully(payload)
        return Frame(type, payload)
    }

    fun encode(type: Int, payload: ByteArray): ByteArray {
        val b = ByteBuffer.allocate(5 + payload.size).order(ByteOrder.BIG_ENDIAN)
        b.put(type.toByte()).putInt(payload.size).put(payload)
        return b.array()
    }

    fun encode(type: Int, json: JSONObject): ByteArray = encode(type, json.toString().toByteArray(Charsets.UTF_8))
}

/** Écriture binaire big-endian, comme BinWriter côté hôte. */
class Bin(capacity: Int = 16) {
    private var buf = ByteBuffer.allocate(capacity).order(ByteOrder.BIG_ENDIAN)
    private fun ensure(n: Int) {
        if (buf.remaining() >= n) return
        val nb = ByteBuffer.allocate(maxOf(buf.capacity() * 2, buf.position() + n)).order(ByteOrder.BIG_ENDIAN)
        buf.flip(); nb.put(buf); buf = nb
    }
    fun u8(v: Int) = apply { ensure(1); buf.put(v.toByte()) }
    fun i16(v: Int) = apply { ensure(2); buf.putShort(v.coerceIn(-32768, 32767).toShort()) }
    fun u16(v: Int) = apply { ensure(2); buf.putShort((v and 0xFFFF).toShort()) }
    fun i32(v: Int) = apply { ensure(4); buf.putInt(v) }
    fun i64(v: Long) = apply { ensure(8); buf.putLong(v) }
    fun bytes(v: ByteArray, off: Int = 0, len: Int = v.size) = apply { ensure(len); buf.put(v, off, len) }
    fun toArray(): ByteArray = buf.array().copyOf(buf.position())
}

class BinReader(private val d: ByteArray, private var p: Int = 0) {
    private fun need(n: Int) { if (p + n > d.size) throw ProtocolException("Trame tronquée") }
    fun u8(): Int { need(1); return d[p++].toInt() and 0xFF }
    fun i16(): Int { need(2); val v = ((d[p].toInt() shl 8) or (d[p + 1].toInt() and 0xFF)).toShort().toInt(); p += 2; return v }
    fun u16(): Int { need(2); val v = ((d[p].toInt() and 0xFF) shl 8) or (d[p + 1].toInt() and 0xFF); p += 2; return v }
    fun i64(): Long { need(8); val v = ByteBuffer.wrap(d, p, 8).order(ByteOrder.BIG_ENDIAN).long; p += 8; return v }
    val position: Int get() = p
    val remaining: Int get() = d.size - p
}

/** Lecture tolérante d'un JSONObject (les champs absents donnent la valeur par défaut). */
fun JSONObject.str(k: String, def: String = ""): String = if (has(k) && !isNull(k)) optString(k, def) else def
fun JSONObject.int(k: String, def: Int = 0): Int = if (has(k) && !isNull(k)) optInt(k, def) else def
fun JSONObject.bool(k: String, def: Boolean = false): Boolean = if (has(k) && !isNull(k)) optBoolean(k, def) else def
fun JSONObject.dbl(k: String): Double? = if (has(k) && !isNull(k)) optDouble(k).takeIf { !it.isNaN() } else null

fun InputStream.dataInput() = DataInputStream(this)
