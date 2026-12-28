package voucha.android

import android.graphics.Bitmap
import android.graphics.BitmapFactory
import android.graphics.Matrix
import android.media.ExifInterface
import android.util.Base64
import java.io.ByteArrayInputStream
import java.io.ByteArrayOutputStream
import java.io.IOException
import java.io.InputStream
import java.io.SequenceInputStream
import java.util.Collections
import org.json.JSONObject

private const val CHUNK_SIZE = 256 * 1024
private val supported = setOf("avif", "gif", "heic", "heif", "jpeg", "jpg", "png", "tiff", "webp")

/** Read once. Upload and thumbnail use the same bytes, even for a non-seekable provider. */
internal class AvatarSelection(private val limit: Int = 50 * 1024 * 1024) {
    private val chunks = mutableListOf<ByteArray>()
    private var length = 0
    var ready = false
        private set

    fun read(mime: String?, input: InputStream, cancelled: () -> Boolean): String {
        val type = mime?.lowercase()
        if (type == null || !type.startsWith("image/") || type.substringAfter('/') !in supported) {
            return status("unsupported")
        }
        while (length < limit) {
            val chunk = ByteArray(minOf(CHUNK_SIZE, limit - length))
            var used = 0
            while (used < chunk.size) {
                if (cancelled()) return status("cancelled")
                val read = input.read(chunk, used, chunk.size - used)
                if (read < 0) break
                if (read == 0) return status("failed")
                used += read
            }
            if (used > 0) {
                chunks.add(if (used == chunk.size) chunk else chunk.copyOf(used))
                length += used
            }
            if (used < chunk.size) break
        }
        if (cancelled()) return status("cancelled")
        if (length == limit && input.read() >= 0) return status("tooLarge")
        if (length == 0) return status("failed")
        val result = JSONObject().put("status", "selected").put("length", length).put("contentType", type)
        // Decode failure must leave upload bytes intact and use the localized fallback.
        val preview = try { thumbnail() } catch (_: RuntimeException) { null }
        preview?.let { result.put("preview", it) }
        ready = true
        return result.toString()
    }

    fun chunk(offset: Int): String {
        if (!ready || offset !in 0 until length) return ""
        val bytes = chunks[offset / CHUNK_SIZE]
        val start = offset % CHUNK_SIZE
        return Base64.encodeToString(bytes, start, bytes.size - start, Base64.NO_WRAP)
    }

    private fun stream() = SequenceInputStream(Collections.enumeration(chunks.map { ByteArrayInputStream(it) }))

    private fun thumbnail(): String? {
        val options = BitmapFactory.Options().apply {
            inJustDecodeBounds = true
            inSampleSize = 1
        }
        stream().use { BitmapFactory.decodeStream(it, null, options) }
        if (options.outWidth <= 0 || options.outHeight <= 0) return null
        var side = maxOf(options.outWidth, options.outHeight).toLong()
        while (side > 128) {
            options.inSampleSize *= 2
            side = (side + 1) / 2
        }
        options.inJustDecodeBounds = false
        val image = stream().use { BitmapFactory.decodeStream(it, null, options) } ?: return null
        try {
            if (maxOf(image.width, image.height) > 128) return null
            val oriented = orient(image)
            try {
                return encode(oriented)
            } finally {
                if (oriented !== image) oriented.recycle()
            }
        } finally {
            image.recycle()
        }
    }

    private fun orient(image: Bitmap): Bitmap {
        val orientation = try {
            stream().use { ExifInterface(it).getAttributeInt(ExifInterface.TAG_ORIENTATION, 1) }
        } catch (_: IOException) {
            return image
        }
        val matrix = Matrix()
        when (orientation) {
            ExifInterface.ORIENTATION_FLIP_HORIZONTAL -> matrix.setScale(-1f, 1f)
            ExifInterface.ORIENTATION_ROTATE_180 -> matrix.setRotate(180f)
            ExifInterface.ORIENTATION_FLIP_VERTICAL -> matrix.setScale(1f, -1f)
            ExifInterface.ORIENTATION_TRANSPOSE -> {
                matrix.setRotate(90f)
                matrix.postScale(-1f, 1f)
            }
            ExifInterface.ORIENTATION_ROTATE_90 -> matrix.setRotate(90f)
            ExifInterface.ORIENTATION_TRANSVERSE -> {
                matrix.setRotate(90f)
                matrix.postScale(1f, -1f)
            }
            ExifInterface.ORIENTATION_ROTATE_270 -> matrix.setRotate(270f)
            else -> return image
        }
        return Bitmap.createBitmap(image, 0, 0, image.width, image.height, matrix, false)
    }

    private fun encode(image: Bitmap): String? {
        val out = ByteArrayOutputStream()
        if (!image.compress(Bitmap.CompressFormat.PNG, 100, out) || out.size() > CHUNK_SIZE) return null
        return Base64.encodeToString(out.toByteArray(), Base64.NO_WRAP)
    }
}

internal fun status(value: String): String = JSONObject().put("status", value).toString()
