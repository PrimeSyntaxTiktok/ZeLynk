package com.zelyvaro.zelynk.net

import com.zelyvaro.zelynk.proto.Proto
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONObject
import java.net.DatagramPacket
import java.net.DatagramSocket
import java.net.Inet4Address
import java.net.InetAddress
import java.net.InetSocketAddress
import java.net.NetworkInterface
import java.net.SocketTimeoutException

data class FoundHost(val hostId: String, val name: String, val address: String, val port: Int, val version: String, val pairing: Boolean) {
    val endpoint: String get() = "$address:$port"
}

/** Recherche des PC ZeLynk sur le réseau local (diffusion UDP sur le port 48101). */
object Discovery {
    suspend fun scan(timeoutMs: Int = 1500): List<FoundHost> = withContext(Dispatchers.IO) {
        val found = linkedMapOf<String, FoundHost>()
        DatagramSocket().use { s ->
            s.broadcast = true
            s.soTimeout = 250
            val q = Proto.DISCOVERY_QUERY.toByteArray(Charsets.US_ASCII)
            val targets = broadcastAddresses() + InetAddress.getByName("255.255.255.255")
            val end = System.currentTimeMillis() + timeoutMs
            var nextSend = 0L
            val buf = ByteArray(2048)
            while (System.currentTimeMillis() < end) {
                if (System.currentTimeMillis() >= nextSend) {
                    for (t in targets.distinct()) try { s.send(DatagramPacket(q, q.size, t, Proto.DISCOVERY_PORT)) } catch (_: Exception) { }
                    nextSend = System.currentTimeMillis() + 500
                }
                try {
                    val p = DatagramPacket(buf, buf.size)
                    s.receive(p)
                    val o = JSONObject(String(p.data, 0, p.length, Charsets.UTF_8))
                    if (o.optInt("zelynk") != Proto.VERSION) continue
                    val addr = p.address.hostAddress ?: continue
                    val id = o.optString("id")
                    if (id.isEmpty()) continue
                    found[id] = FoundHost(id, o.optString("name", addr), addr, o.optInt("port", Proto.TCP_PORT), o.optString("version"), o.optBoolean("pairing"))
                } catch (_: SocketTimeoutException) {
                } catch (_: Exception) { }
            }
        }
        found.values.toList()
    }

    private fun broadcastAddresses(): List<InetAddress> = try {
        NetworkInterface.getNetworkInterfaces().toList().filter { it.isUp && !it.isLoopback }
            .flatMap { it.interfaceAddresses }.filter { it.address is Inet4Address }.mapNotNull { it.broadcast }
    } catch (e: Exception) { emptyList() }

    /** Réveil à distance (Wake-on-LAN) : paquet magique vers les adresses de diffusion locales. */
    suspend fun wake(macs: List<String>, lastAddress: String): Int = withContext(Dispatchers.IO) {
        var sent = 0
        DatagramSocket().use { s ->
            s.broadcast = true
            for (mac in macs) {
                val m = mac.replace(":", "").replace("-", "")
                if (m.length != 12) continue
                val bytes = ByteArray(6) { m.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
                val pkt = ByteArray(6 + 16 * 6)
                for (i in 0 until 6) pkt[i] = 0xFF.toByte()
                for (i in 0 until 16) bytes.copyInto(pkt, 6 + i * 6)
                val targets = broadcastAddresses() + InetAddress.getByName("255.255.255.255") +
                    listOfNotNull(Endpoints.parse(lastAddress)?.let { try { InetAddress.getByName(it.first) } catch (e: Exception) { null } })
                for (t in targets.distinct()) for (port in intArrayOf(9, 7)) try {
                    s.send(DatagramPacket(pkt, pkt.size, InetSocketAddress(t, port))); sent++
                } catch (_: Exception) { }
            }
        }
        sent
    }
}

object Endpoints {
    /** « 192.168.1.10:48100 », « [2a01::1]:48100 », « pc.exemple.fr » → (hôte, port). */
    fun parse(s: String, defaultPort: Int = Proto.TCP_PORT): Pair<String, Int>? {
        val t = s.trim()
        if (t.isEmpty()) return null
        if (t.startsWith("[")) {
            val close = t.indexOf(']')
            if (close < 0) return null
            val host = t.substring(1, close)
            val port = t.substring(close + 1).removePrefix(":").toIntOrNull() ?: defaultPort
            return host to port
        }
        val colons = t.count { it == ':' }
        if (colons > 1) return t to defaultPort // IPv6 sans crochets
        val i = t.lastIndexOf(':')
        if (i < 0) return t to defaultPort
        val port = t.substring(i + 1).toIntOrNull() ?: return null
        if (port !in 1..65535) return null
        return t.substring(0, i) to port
    }

    fun format(host: String, port: Int) = if (host.contains(':')) "[$host]:$port" else "$host:$port"
}
