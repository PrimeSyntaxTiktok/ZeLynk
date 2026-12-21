package com.zelyvaro.zelynk.update

import android.app.PendingIntent
import android.content.BroadcastReceiver
import android.content.Context
import android.content.Intent
import android.content.pm.PackageInstaller
import android.os.Build
import android.util.Base64
import android.util.Log
import com.zelyvaro.zelynk.BuildConfig
import kotlinx.coroutines.Dispatchers
import kotlinx.coroutines.withContext
import org.json.JSONArray
import java.io.File
import java.net.HttpURLConnection
import java.net.URL
import java.security.KeyFactory
import java.security.MessageDigest
import java.security.Signature
import java.security.spec.X509EncodedKeySpec

data class Release(val version: String, val tag: String, val notes: String, val prerelease: Boolean, val apkUrl: String, val sumsUrl: String, val sigUrl: String, val page: String)

class UpdateError(val code: String) : Exception(code)

/**
 * Mises à jour depuis les releases GitHub. La liste SHA256SUMS.txt doit porter une signature ECDSA
 * de la clé de publication ZeLynk (gardée hors du dépôt) ; l'empreinte du fichier APK doit y figurer.
 * Android vérifie en plus que l'APK est signé par la même clé que l'application installée.
 */
object Updater {
    const val REPO = "PrimeSyntaxTiktok/ZeLynk"
    const val APK = "ZeLynk-Android.apk"
    private const val PUBLIC_KEY =
        "MFkwEwYHKoZIzj0CAQYIKoZIzj0DAQcDQgAEbApmUsWIqIAIQUqBI46pqPLWguCxHzIDlc0b6Pa8Zfc5rPCW0BuZUz0g+hNRz3p19erxNc6Q4nKd8A78yXCZ4w=="

    private fun get(url: String, accept: String = "application/octet-stream"): HttpURLConnection =
        (URL(url).openConnection() as HttpURLConnection).apply {
            connectTimeout = 10000; readTimeout = 30000
            setRequestProperty("Accept", accept)
            setRequestProperty("User-Agent", "ZeLynk-Android/${BuildConfig.VERSION_NAME}")
            instanceFollowRedirects = true
        }

    suspend fun check(channel: String): Release? = withContext(Dispatchers.IO) {
        val c = get("https://api.github.com/repos/$REPO/releases?per_page=30", "application/vnd.github+json")
        if (c.responseCode == 404) return@withContext null
        if (c.responseCode != 200) throw UpdateError("network")
        val arr = JSONArray(c.inputStream.bufferedReader().use { it.readText() })
        val list = (0 until arr.length()).map { arr.getJSONObject(it) }.filter { !it.optBoolean("draft") }.mapNotNull { r ->
            val tag = r.optString("tag_name")
            val v = tag.removePrefix("v")
            val pre = r.optBoolean("prerelease")
            val label = v.substringAfter('-', "")
            val ok = when (channel) {
                "stable" -> !pre && label.isEmpty()
                "beta" -> !label.startsWith("nightly")
                else -> true
            }
            if (!ok) return@mapNotNull null
            val assets = r.optJSONArray("assets") ?: JSONArray()
            fun url(n: String) = (0 until assets.length()).map { assets.getJSONObject(it) }.firstOrNull { it.optString("name") == n }?.optString("browser_download_url")
            val apk = url(APK) ?: return@mapNotNull null
            Release(v, tag, r.optString("body"), pre, apk, url("SHA256SUMS.txt") ?: "", url("SHA256SUMS.txt.sig") ?: "", r.optString("html_url"))
        }
        list.filter { SemVer.compare(it.version, BuildConfig.VERSION_NAME) > 0 }.maxWithOrNull { a, b -> SemVer.compare(a.version, b.version) }
    }

    /** Télécharge et vérifie (signature de la liste, puis empreinte de l'APK). */
    suspend fun download(ctx: Context, r: Release, progress: (Float) -> Unit): File = withContext(Dispatchers.IO) {
        if (r.sumsUrl.isEmpty() || r.sigUrl.isEmpty()) throw UpdateError("unsigned")
        val sums = get(r.sumsUrl).inputStream.use { it.readBytes() }
        val sig = Base64.decode(String(get(r.sigUrl).inputStream.use { it.readBytes() }).trim(), Base64.DEFAULT)
        if (!verify(sums, sig)) throw UpdateError("signature")
        val expected = String(sums).lines().map { it.trim() }.firstOrNull { it.endsWith(" $APK") || it.endsWith("*$APK") }
            ?.substringBefore(' ')?.lowercase() ?: throw UpdateError("assets")
        val dir = File(ctx.cacheDir, "updates").apply { mkdirs() }
        dir.listFiles()?.forEach { it.delete() }
        val f = File(dir, "ZeLynk-${r.version}.apk")
        val c = get(r.apkUrl)
        val total = c.contentLengthLong
        val md = MessageDigest.getInstance("SHA-256")
        c.inputStream.use { ins ->
            f.outputStream().use { out ->
                val buf = ByteArray(128 * 1024)
                var done = 0L
                while (true) {
                    val n = ins.read(buf)
                    if (n < 0) break
                    out.write(buf, 0, n); md.update(buf, 0, n); done += n
                    if (total > 0) progress(done.toFloat() / total)
                }
            }
        }
        val got = md.digest().joinToString("") { "%02x".format(it) }
        if (got != expected) { f.delete(); throw UpdateError("hash") }
        f
    }

    fun verify(data: ByteArray, sig: ByteArray): Boolean = try {
        val key = KeyFactory.getInstance("EC").generatePublic(X509EncodedKeySpec(Base64.decode(PUBLIC_KEY, Base64.DEFAULT)))
        Signature.getInstance("SHA256withECDSA").run { initVerify(key); update(data); verify(sig) }
    } catch (e: Exception) { false }

    fun canInstall(ctx: Context) = ctx.packageManager.canRequestPackageInstalls()

    /** Installation par PackageInstaller : Android demande la confirmation à l'utilisateur. */
    fun install(ctx: Context, apk: File) {
        val pi = ctx.packageManager.packageInstaller
        val params = PackageInstaller.SessionParams(PackageInstaller.SessionParams.MODE_FULL_INSTALL).apply {
            setAppPackageName(ctx.packageName)
            if (Build.VERSION.SDK_INT >= 31) setRequireUserAction(PackageInstaller.SessionParams.USER_ACTION_NOT_REQUIRED)
        }
        val id = pi.createSession(params)
        pi.openSession(id).use { s ->
            s.openWrite("zelynk.apk", 0, apk.length()).use { out -> apk.inputStream().use { it.copyTo(out) }; s.fsync(out) }
            val intent = Intent(ctx, InstallReceiver::class.java)
            val flags = PendingIntent.FLAG_UPDATE_CURRENT or (if (Build.VERSION.SDK_INT >= 31) PendingIntent.FLAG_MUTABLE else 0)
            s.commit(PendingIntent.getBroadcast(ctx, id, intent, flags).intentSender)
        }
    }
}

class InstallReceiver : BroadcastReceiver() {
    override fun onReceive(context: Context, intent: Intent) {
        when (intent.getIntExtra(PackageInstaller.EXTRA_STATUS, PackageInstaller.STATUS_FAILURE)) {
            PackageInstaller.STATUS_PENDING_USER_ACTION -> {
                @Suppress("DEPRECATION")
                val confirm = if (Build.VERSION.SDK_INT >= 33) intent.getParcelableExtra(Intent.EXTRA_INTENT, Intent::class.java) else intent.getParcelableExtra(Intent.EXTRA_INTENT)
                confirm?.let { context.startActivity(it.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK)) }
            }
            PackageInstaller.STATUS_SUCCESS -> Unit
            else -> Log.w("ZeLynk", "Installation refusée : ${intent.getStringExtra(PackageInstaller.EXTRA_STATUS_MESSAGE)}")
        }
    }
}

object SemVer {
    private fun parse(v: String): Pair<List<Int>, String> {
        val core = v.substringBefore('-').substringBefore('+')
        val nums = core.split('.').map { it.toIntOrNull() ?: 0 } + listOf(0, 0, 0)
        return nums.take(3) to v.substringBefore('+').substringAfter('-', "")
    }

    fun compare(a: String, b: String): Int {
        val (na, la) = parse(a); val (nb, lb) = parse(b)
        for (i in 0..2) if (na[i] != nb[i]) return na[i].compareTo(nb[i])
        if (la.isEmpty() && lb.isEmpty()) return 0
        if (la.isEmpty()) return 1
        if (lb.isEmpty()) return -1
        val pa = la.split('.'); val pb = lb.split('.')
        for (i in 0 until maxOf(pa.size, pb.size)) {
            if (i >= pa.size) return -1
            if (i >= pb.size) return 1
            val x = pa[i]; val y = pb[i]
            val xi = x.toIntOrNull(); val yi = y.toIntOrNull()
            val c = when {
                xi != null && yi != null -> xi.compareTo(yi)
                xi != null -> -1
                yi != null -> 1
                else -> x.compareTo(y)
            }
            if (c != 0) return c
        }
        return 0
    }
}
