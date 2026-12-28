package voucha.android

import androidx.test.platform.app.InstrumentationRegistry
import java.io.File
import java.io.IOException
import java.nio.file.Files
import java.util.Base64
import java.util.UUID
import org.json.JSONArray
import org.junit.Assert.assertEquals
import org.junit.Assert.assertSame
import org.junit.Assert.assertThrows
import org.junit.Assert.assertTrue
import org.junit.Test

class PendingTurnStoreFaultTest {
    private val owner = "synthetic-${UUID.randomUUID()}"
    private val conversation = "synthetic-conversation"
    private val body = Base64.getEncoder().encodeToString("synthetic reply".toByteArray())

    @Test fun saveFailureRequiresCheckedRetry() = withStore { store, directory ->
        for (fault in listOf(Fault.WRITE, Fault.RENAME)) {
            store.failAt(fault) { store.save(owner, conversation, body) }
            assertTrue(requireNotNull(directory.listFiles()).isEmpty())
            assertEmpty(store)
        }

        // Rename committed the record. Both initial save and idempotent retry must report sync errors.
        store.failAt(Fault.SYNC) { store.save(owner, conversation, body) }
        assertSaved(store)
        store.failAt(Fault.SYNC) { store.save(owner, conversation, body) }
        store.save(owner, conversation, body)
        assertSaved(store)
    }

    @Test fun deletionFailureRequiresCheckedRetry() = withStore { store, _ ->
        store.save(owner, conversation, body)
        store.failAt(Fault.DELETE) { store.delete(owner, conversation, body) }
        assertSaved(store)

        // Unlink committed. An absent file still needs its directory sync on retry.
        store.failAt(Fault.SYNC) { store.delete(owner, conversation, body) }
        assertEmpty(store)
        store.failAt(Fault.SYNC) { store.delete(owner, conversation, body) }
        store.delete(owner, conversation, body)
        assertEmpty(store)
    }

    @Test fun incompleteDiscardFencesRecordsUntilRetry() = withStore { store, directory ->
        store.save(owner, conversation, body)
        store.failAt(Fault.DELETE) { store.discardOwner(owner) }
        val reopened = PendingTurnStore { directory }
        assertThrows(IllegalStateException::class.java) { reopened.load(owner) }
        assertThrows(IllegalStateException::class.java) { reopened.save(owner, conversation, body) }
        assertThrows(IllegalStateException::class.java) { reopened.delete(owner, conversation, body) }
        reopened.discardOwner(owner)
        assertEmpty(reopened)
        assertTrue(requireNotNull(directory.listFiles()).isEmpty())
    }

    private fun assertEmpty(store: PendingTurnStore) {
        assertEquals(0, JSONArray(store.load(owner)).length())
    }

    private fun assertSaved(store: PendingTurnStore) {
        val records = JSONArray(store.load(owner))
        assertEquals(1, records.length())
        assertEquals(conversation, records.getJSONObject(0).getString("conversationID"))
        assertEquals(body, records.getJSONObject(0).getString("body"))
    }

    private fun withStore(test: (FaultStore, File) -> Unit) {
        val context = InstrumentationRegistry.getInstrumentation().targetContext
        val directory = Files.createTempDirectory(context.noBackupFilesDir.toPath(), "fault-test-").toFile()
        try {
            test(FaultStore(directory), directory)
        } finally {
            PendingTurnStore { directory }.discardOwner(owner)
            Files.delete(directory.toPath())
        }
    }

    private enum class Fault { WRITE, RENAME, DELETE, SYNC }

    private class FaultStore(directory: File) : PendingTurnStore({ directory }) {
        private var fault: Fault? = null
        private val failure = IOException("Injected pending turn storage failure")

        fun failAt(point: Fault, action: () -> Unit) {
            fault = point
            try {
                assertSame(failure, assertThrows(IOException::class.java) { action() })
            } finally {
                fault = null
            }
        }

        override fun writeAndSync(temp: File, bytes: ByteArray) {
            if (fault == Fault.WRITE) {
                temp.writeBytes(bytes.copyOf(bytes.size / 2))
                throw failure
            }
            super.writeAndSync(temp, bytes)
        }

        override fun rename(temp: File, file: File) {
            if (fault == Fault.RENAME) throw failure
            super.rename(temp, file)
        }

        override fun deleteFile(file: File) {
            if (fault == Fault.DELETE) throw failure
            super.deleteFile(file)
        }

        override fun syncDirectory(directory: File) {
            if (fault == Fault.SYNC) throw failure
            super.syncDirectory(directory)
        }
    }
}
