package com.zelyvaro.zelynk.net

import android.os.Build
import android.security.keystore.KeyGenParameterSpec
import android.security.keystore.KeyProperties
import java.security.KeyPairGenerator
import java.security.KeyStore
import java.security.MessageDigest
import java.security.PrivateKey
import java.security.Signature
import java.security.spec.ECGenParameterSpec
import javax.crypto.Mac
import javax.crypto.spec.SecretKeySpec

/**
 * Identité de ce téléphone : une clé EC P-256 créée dans l'Android Keystore.
 * La clé privée ne quitte jamais le Keystore (matériel sécurisé quand il existe) ;
 * seul l'hôte associé connaît la clé publique.
 */
object DeviceIdentity {
    private const val ALIAS = "zelynk-device-v1"

    private val store: KeyStore get() = KeyStore.getInstance("AndroidKeyStore").apply { load(null) }

    @Synchronized
    private fun ensure() {
        if (store.containsAlias(ALIAS)) return
        val gen = KeyPairGenerator.getInstance(KeyProperties.KEY_ALGORITHM_EC, "AndroidKeyStore")
        val spec = KeyGenParameterSpec.Builder(ALIAS, KeyProperties.PURPOSE_SIGN or KeyProperties.PURPOSE_VERIFY)
            .setAlgorithmParameterSpec(ECGenParameterSpec("secp256r1"))
            .setDigests(KeyProperties.DIGEST_SHA256)
        gen.initialize(spec.build())
        gen.generateKeyPair()
    }

    /** Clé publique au format SubjectPublicKeyInfo (DER), comme l'attend l'hôte. */
    val publicKey: ByteArray
        get() { ensure(); return store.getCertificate(ALIAS).publicKey.encoded }

    /** Signature ECDSA SHA-256 au format DER (RFC 3279). */
    fun sign(data: ByteArray): ByteArray {
        ensure()
        val key = store.getKey(ALIAS, null) as PrivateKey
        return Signature.getInstance("SHA256withECDSA").run { initSign(key); update(data); sign() }
    }

    /** Efface la clé : toutes les associations deviennent invalides (utilisé par « Réinitialiser »). */
    fun reset() { if (store.containsAlias(ALIAS)) store.deleteEntry(ALIAS) }

    val deviceId: String get() = Crypto.deviceIdFor(publicKey)

    val model: String get() = listOf(Build.MANUFACTURER.replaceFirstChar { it.uppercase() }, Build.MODEL).distinct().joinToString(" ")
}

object Crypto {
    fun sha256(vararg parts: ByteArray): ByteArray = MessageDigest.getInstance("SHA-256").run { parts.forEach { update(it) }; digest() }

    fun concat(vararg parts: ByteArray): ByteArray {
        val out = ByteArray(parts.sumOf { it.size })
        var o = 0
        for (p in parts) { p.copyInto(out, o); o += p.size }
        return out
    }

    fun hex(b: ByteArray): String = b.joinToString("") { "%02x".format(it) }

    fun unhex(s: String): ByteArray? {
        val c = s.trim().lowercase()
        if (c.length % 2 != 0 || c.any { it !in "0123456789abcdef" }) return null
        return ByteArray(c.length / 2) { c.substring(it * 2, it * 2 + 2).toInt(16).toByte() }
    }

    /** Preuve de connaissance du code PIN : HMAC-SHA256(clé = PIN, nonce ‖ empreinte ‖ clé publique). */
    fun pinProof(pin: String, nonce: ByteArray, fp: ByteArray, pub: ByteArray): ByteArray =
        Mac.getInstance("HmacSHA256").run { init(SecretKeySpec(pin.toByteArray(Charsets.UTF_8), "HmacSHA256")); doFinal(concat(nonce, fp, pub)) }

    /** Code à comparer avec celui affiché sur le PC : différent si un intermédiaire s'est glissé. */
    fun verificationCode(fp: ByteArray, pub: ByteArray): String {
        val h = sha256("ZeLynk-verify-v1".toByteArray(Charsets.US_ASCII), fp, pub)
        val v = (((h[0].toLong() and 0xFF) shl 24) or ((h[1].toLong() and 0xFF) shl 16) or ((h[2].toLong() and 0xFF) shl 8) or (h[3].toLong() and 0xFF)) % 1_000_000
        val s = "%06d".format(v)
        return s.substring(0, 3) + " " + s.substring(3)
    }

    fun deviceIdFor(pub: ByteArray): String = hex(sha256(pub)).substring(0, 20)
}
