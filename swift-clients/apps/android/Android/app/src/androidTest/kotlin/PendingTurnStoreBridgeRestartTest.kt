package voucha.android

import android.content.pm.PackageManager
import android.net.Uri
import android.os.Bundle
import androidx.test.ext.junit.runners.AndroidJUnit4
import androidx.test.platform.app.InstrumentationRegistry
import java.nio.charset.StandardCharsets
import java.security.KeyStore
import java.security.MessageDigest
import java.util.Base64
import java.util.Locale
import org.json.JSONArray
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test
import org.junit.runner.RunWith

/** The host force-stops the target app between these separate instrumentation launches. */
@RunWith(AndroidJUnit4::class)
class PendingTurnStoreBridgeRestartTest {
    private val ownerA: String get() = ownerKey("synthetic-owner-a")
    private val ownerB: String get() = ownerKey("synthetic-owner-b")

    @Test fun seedCheckedOwnerRecords() {
        PendingTurnStoreBridge.save(ownerA, conversationA, bodyA)
        PendingTurnStoreBridge.save(ownerB, conversationB, bodyB)
        assertRecord(ownerA, conversationA, bodyA)
        assertRecord(ownerB, conversationB, bodyB)

        val context = InstrumentationRegistry.getInstrumentation().targetContext
        val records = context.noBackupFilesDir.listFiles().orEmpty().filter {
            it.name.startsWith("voucha-pending-v1-") && it.name.endsWith(".bin")
        }
        assertEquals(2, records.size)
        for (record in records) {
            val ciphertext = String(record.readBytes(), StandardCharsets.UTF_8)
            assertFalse(ciphertext.contains(bodyA))
            assertFalse(ciphertext.contains(bodyB))
            assertFalse(ciphertext.contains("synthetic assistant response"))
        }
    }

    @Test fun readExactRecordsAfterRestart() {
        assertRecord(ownerA, conversationA, bodyA)
        assertRecord(ownerB, conversationB, bodyB)
        // A repeated checked save of the same bytes is safe after a lost acknowledgement.
        PendingTurnStoreBridge.save(ownerA, conversationA, bodyA)
        assertRecord(ownerA, conversationA, bodyA)
    }

    @Test fun deleteOnlyMatchingOwnerRecord() {
        try {
            PendingTurnStoreBridge.delete(ownerA, conversationA, bodyB)
            throw AssertionError("Mismatched pending body was deleted")
        } catch (_: IllegalStateException) {
            assertRecord(ownerA, conversationA, bodyA)
        }
        PendingTurnStoreBridge.delete(ownerA, conversationA, bodyA)
        assertEmpty(ownerA)
        assertRecord(ownerB, conversationB, bodyB)
    }

    @Test fun readTargetedDeletionAfterRestart() {
        assertEmpty(ownerA)
        // A directory sync failure can arrive after the file was removed; retry remains safe.
        PendingTurnStoreBridge.delete(ownerA, conversationA, bodyA)
        assertEmpty(ownerA)
        assertRecord(ownerB, conversationB, bodyB)
    }

    @Test fun loseOwnerKeyBeforeRestart() {
        PendingTurnStoreBridge.save(ownerA, conversationA, bodyA)
        assertRecord(ownerA, conversationA, bodyA)
        assertRecord(ownerB, conversationB, bodyB)

        // Remove only the synthetic owner's real Android Keystore entry, leaving the file intact.
        val store = KeyStore.getInstance("AndroidKeyStore")
        store.load(null)
        assertTrue(store.containsAlias(ownerAlias()))
        store.deleteEntry(ownerAlias())
        assertFalse(store.containsAlias(ownerAlias()))
    }

    @Test fun requireDiscardAfterKeyLoss() {
        val store = KeyStore.getInstance("AndroidKeyStore")
        store.load(null)
        assertFalse(store.containsAlias(ownerAlias()))
        assertThrows(IllegalStateException::class.java) { PendingTurnStoreBridge.load(ownerA) }
        assertThrows(IllegalStateException::class.java) {
            PendingTurnStoreBridge.save(ownerA, conversationA, bodyA)
        }
        // Saving to a different conversation must not silently mint a replacement key either.
        assertThrows(IllegalStateException::class.java) {
            PendingTurnStoreBridge.save(ownerA, conversationB, bodyB)
        }
        assertThrows(IllegalStateException::class.java) {
            PendingTurnStoreBridge.delete(ownerA, conversationA, bodyA)
        }
        assertFalse(store.containsAlias(ownerAlias()))
        assertThrows(IllegalStateException::class.java) { PendingTurnStoreBridge.load(ownerA) }
        assertRecord(ownerB, conversationB, bodyB)

        PendingTurnStoreBridge.discardOwner(ownerA)
        assertEmpty(ownerA)
        PendingTurnStoreBridge.save(ownerA, conversationA, bodyA)
        assertRecord(ownerA, conversationA, bodyA)
        assertRecord(ownerB, conversationB, bodyB)
    }

    @Test fun saveCapacitySample() {
        val owner = ownerKey("synthetic-capacity-owner")
        assertEmpty(owner)
        for ((conversation, bytes) in capacitySample()) {
            PendingTurnStoreBridge.save(owner, conversation, Base64.getEncoder().encodeToString(bytes))
        }
    }

    @Test fun measureCapacityAfterRestart() {
        val owner = ownerKey("synthetic-capacity-owner")
        val expected = capacitySample().toMutableMap()
        val restored = JSONArray(PendingTurnStoreBridge.load(owner))
        assertEquals(expected.size, restored.length())
        var total = 0
        for (index in 0 until restored.length()) {
            val entry = restored.getJSONObject(index)
            val original = requireNotNull(expected.remove(entry.getString("conversationID")))
            val actual = Base64.getDecoder().decode(entry.getString("body"))
            assertEquals(sampleBytes, actual.size)
            assertTrue(original.contentEquals(actual))
            total += actual.size
        }
        assertTrue(expected.isEmpty())

        val instrumentation = InstrumentationRegistry.getInstrumentation()
        val prefix = ownerPrefix(owner)
        val sizes = requireNotNull(instrumentation.targetContext.noBackupFilesDir.listFiles())
            .filter { it.isFile && it.name.startsWith(prefix) && it.name.endsWith(".bin") }
            .map { it.length() }.sorted()
        assertEquals(restored.length(), sizes.size)
        assertTrue(sizes.all { it > sampleBytes })
        PendingTurnStoreBridge.discardOwner(owner)
        assertEmpty(owner)
        assertRecord(ownerA, conversationA, bodyA)
        assertRecord(ownerB, conversationB, bodyB)
        // Only the byte counts go to the host. Keep the serialized turns and paths on the emulator.
        instrumentation.sendStatus(2, Bundle().apply {
            putString("pendingTurnSample", "restored=$total encrypted=${sizes.joinToString(",")}")
        })
    }

    // Fixed-size UTF-8 samples exercise the actual base64 and encrypted envelope overhead.
    private fun capacitySample(): Map<String, ByteArray> = listOf(1, 2).associate { index ->
        val conversation = "0198ffff-0000-7000-8000-00000000000$index"
        val body = JSONObject()
            .put("message", "Summarize the monthly transit expenses for route $index.")
            .put("user_message_id", "0198ffff-0000-7001-8000-00000000000$index")
            .put("assistant_message_id", "0198ffff-0000-7002-8000-00000000000$index")
            .put("model_provider", "android_aicore")
            .put("model_name", "android-aicore-system")
            .put("assistant_content", "")
        val line = "路線$index の利用記録を月別に集計し、平日と休日の交通費を比較しました。"
        val suffix = "End of route $index."
        val available = sampleBytes - body.toString().toByteArray().size - suffix.toByteArray().size
        val width = line.toByteArray().size
        val reply = line.repeat(available / width) + " ".repeat(available % width) + suffix
        val bytes = body.put("assistant_content", reply).toString().toByteArray()
        assertEquals(sampleBytes, bytes.size)
        conversation to bytes
    }

    private fun ownerAlias(): String = ownerPrefix(ownerA) + "key"

    private fun ownerPrefix(owner: String): String {
        val digest = MessageDigest.getInstance("SHA-256").digest(owner.toByteArray(StandardCharsets.UTF_8))
        return "voucha-pending-v1-" + digest.joinToString("") { "%02x".format(it) } + "-"
    }

    private fun ownerKey(userID: String): String {
        val context = InstrumentationRegistry.getInstrumentation().targetContext
        val metadata = context.packageManager.getApplicationInfo(
            context.packageName,
            PackageManager.GET_META_DATA,
        ).metaData
        val baseURL = Uri.parse(requireNotNull(metadata.getString("ai.voucha.VOUCHA_API_BASE_URL")))
        val scheme = requireNotNull(baseURL.scheme).lowercase(Locale.ROOT)
        require(scheme == "https" || scheme == "http")
        val host = requireNotNull(baseURL.host).lowercase(Locale.ROOT)
        val port = if (baseURL.port >= 0) baseURL.port else if (scheme == "https") 443 else 80
        require(port in 1..65535)
        val origin = "voucha.session.cookies.$scheme://$host:$port"
        val path = baseURL.encodedPath.orEmpty()
        val basePath = if (path == "/") "" else path.removeSuffix("/")
        return "voucha.pending.turn.v1.${part(origin)}:${part(basePath)}:${part(userID)}"
    }

    private fun part(value: String): String = "${value.toByteArray(StandardCharsets.UTF_8).size}:$value"

    private fun assertRecord(ownerID: String, conversationID: String, body: String) {
        val records = JSONArray(PendingTurnStoreBridge.load(ownerID))
        assertEquals(1, records.length())
        val record = records.getJSONObject(0)
        assertEquals(conversationID, record.getString("conversationID"))
        assertEquals(body, record.getString("body"))
        assertEquals(syntheticJSON(body), String(Base64.getDecoder().decode(body), StandardCharsets.UTF_8))
    }

    private fun assertEmpty(ownerID: String) {
        assertEquals(0, JSONArray(PendingTurnStoreBridge.load(ownerID)).length())
    }

    private fun syntheticJSON(body: String): String = if (body == bodyA) jsonA else jsonB

    companion object {
        private const val sampleBytes = 128 * 1024
        private const val conversationA = "synthetic-conversation-a"
        private const val conversationB = "synthetic-conversation-b"
        private const val jsonA = """{"message":"synthetic request A","user_message_id":"synthetic-user-a",""" +
            """"assistant_message_id":"synthetic-assistant-a","assistant_content":"synthetic assistant response A",""" +
            """"model_provider":"android_aicore","model_name":"android-aicore-system"}"""
        private const val jsonB = """{"message":"synthetic request B","user_message_id":"synthetic-user-b",""" +
            """"assistant_message_id":"synthetic-assistant-b","assistant_content":"synthetic assistant response B",""" +
            """"model_provider":"android_aicore","model_name":"android-aicore-system"}"""
        private val bodyA = Base64.getEncoder().encodeToString(jsonA.toByteArray(StandardCharsets.UTF_8))
        private val bodyB = Base64.getEncoder().encodeToString(jsonB.toByteArray(StandardCharsets.UTF_8))
    }
}
