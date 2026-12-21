package com.zelyvaro.zelynk

import com.zelyvaro.zelynk.net.Crypto
import com.zelyvaro.zelynk.update.SemVer
import org.junit.Assert.assertEquals
import org.junit.Assert.assertTrue
import org.junit.Test

/** Mêmes vecteurs que tests/ZeLynk.Tests (CrossPlatformVectors) : le téléphone et le PC doivent calculer pareil. */
class CryptoVectorsTest {
    private val fp = ByteArray(32) { it.toByte() }
    private val pub = ByteArray(65) { it.toByte() }

    @Test fun verificationCode() = assertEquals("982 800", Crypto.verificationCode(fp, pub))

    @Test fun pinProof() = assertEquals(
        "2f581910ab90bd76c201d9ab317b0afa8cc8c4d0727a9f7da2cc9901e12ca899",
        Crypto.hex(Crypto.pinProof("123456", ByteArray(16), fp, pub)))

    @Test fun deviceId() = assertEquals("4bfd2c8b6f1eec7a2afe", Crypto.deviceIdFor(pub))

    @Test fun hexRoundTrip() = assertEquals("00ff10", Crypto.hex(Crypto.unhex("00FF10")!!))
}

class SemVerTest {
    @Test fun ordering() {
        val sorted = listOf("0.1.0-beta.1", "0.1.0-beta.2", "0.1.0-beta.10", "0.1.0", "0.1.1", "0.2.0", "1.0.0")
        for (i in 0 until sorted.size - 1) assertTrue("${sorted[i]} < ${sorted[i + 1]}", SemVer.compare(sorted[i], sorted[i + 1]) < 0)
        assertEquals(0, SemVer.compare("1.2.3", "1.2.3"))
        assertTrue(SemVer.compare("0.1.0+abc", "0.1.0") == 0)
    }
}
