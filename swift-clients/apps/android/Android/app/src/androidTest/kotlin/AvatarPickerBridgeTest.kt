package voucha.android

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Color
import android.net.Uri
import android.util.Base64
import androidx.test.platform.app.InstrumentationRegistry
import java.io.ByteArrayOutputStream
import java.util.concurrent.CompletableFuture
import java.util.concurrent.CountDownLatch
import java.util.concurrent.TimeUnit
import org.json.JSONObject
import org.junit.Assert.assertArrayEquals
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

class AvatarPickerBridgeTest {
    private val uri = Uri.parse("content://synthetic/avatar")

    @Test fun selectedBytesAndBoundedThumbnail() {
        val image = Bitmap.createBitmap(512, 256, Bitmap.Config.ARGB_8888)
        image.eraseColor(Color.BLUE)
        val output = ByteArrayOutputStream()
        assertTrue(image.compress(Bitmap.CompressFormat.PNG, 100, output))
        image.recycle()
        val bytes = output.toByteArray()
        lateinit var picker: AvatarPicker
        picker = AvatarPicker({ picker.receive(uri) }, { "image/png" }, { _, _ -> bytes.inputStream() })
        picker.prepare("current")
        val result = JSONObject(picker.pick("current"))
        assertEquals("selected", result.getString("status"))
        assertEquals("image/png", result.getString("contentType"))
        assertEquals(bytes.size, result.getInt("length"))
        val png = Base64.decode(result.getString("preview"), Base64.DEFAULT)
        assertTrue(png.size <= 256 * 1024)
        val preview = requireNotNull(BitmapFactory.decodeByteArray(png, 0, png.size))
        assertEquals(128, preview.width)
        assertEquals(64, preview.height)
        assertEquals(Color.BLUE, preview.getPixel(0, 0))
        preview.recycle()
        assertEquals("", picker.readChunk("other", "0"))
        assertArrayEquals(bytes, Base64.decode(picker.readChunk("current", "0"), Base64.DEFAULT))
        picker.cancel("current")
        assertEquals("", picker.readChunk("current", "0"))
    }

    @Test fun invalidAndOversizedSelections() {
        val limit = 256 * 1024 + 23
        val bytes = ByteArray(limit) { (it % 127).toByte() }
        val selection = AvatarSelection(limit)
        val result = JSONObject(selection.read("image/jpeg", bytes.inputStream()) { false })
        assertEquals("selected", result.getString("status"))
        assertFalse(result.has("preview"))
        val first = Base64.decode(selection.chunk(0), Base64.DEFAULT)
        assertEquals(256 * 1024, first.size)
        assertArrayEquals(bytes, first + Base64.decode(selection.chunk(first.size), Base64.DEFAULT))
        assertEquals("", selection.chunk(limit))

        val oversized = AvatarSelection(limit - 1)
        assertEquals("tooLarge", JSONObject(oversized.read("image/jpeg", bytes.inputStream()) { false }).getString("status"))
        assertEquals("", oversized.chunk(0))
        val unsupported = AvatarSelection().read("application/pdf", bytes.inputStream()) { false }
        assertEquals("unsupported", JSONObject(unsupported).getString("status"))
    }

    @Test fun cancelAndDetachDiscardLateResults() {
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        val launched = CountDownLatch(1)
        val relaunched = CountDownLatch(1)
        val picker = AvatarPicker({
            if (launched.count > 0) launched.countDown() else relaunched.countDown()
        }, { "image/png" }, { _, _ -> error("Stale provider read") })
        picker.prepare("old")
        val first = CompletableFuture.supplyAsync { picker.pick("old") }
        assertTrue(launched.await(5, TimeUnit.SECONDS))
        picker.cancel("old")
        assertEquals("cancelled", JSONObject(first.get(5, TimeUnit.SECONDS)).getString("status"))
        picker.prepare("new")
        instrumentation.runOnMainSync { picker.receive(uri) }
        val next = CompletableFuture.supplyAsync { picker.pick("new") }
        assertTrue(relaunched.await(5, TimeUnit.SECONDS))
        instrumentation.runOnMainSync { picker.destroy() }
        assertEquals("cancelled", JSONObject(next.get(5, TimeUnit.SECONDS)).getString("status"))
        assertEquals("", picker.readChunk("new", "0"))
    }
}
