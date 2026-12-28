package voucha.android

import android.net.Uri
import android.os.CancellationSignal
import android.os.Handler
import android.os.Looper
import androidx.activity.ComponentActivity
import androidx.activity.result.contract.ActivityResultContracts
import java.io.InputStream
import java.util.UUID
import java.util.concurrent.CompletableFuture
import java.util.concurrent.atomic.AtomicBoolean
import java.util.concurrent.atomic.AtomicReference

/** One pending Android selection. Swift runs pick and chunk reads off the main thread. */
object AvatarPickerBridge {
    private val current = AtomicReference<AvatarPicker?>()

    internal fun attach(activity: ComponentActivity) {
        val resolver = activity.applicationContext.contentResolver
        lateinit var picker: AvatarPicker
        // Never restore another activity's pending URI into a new account's request.
        val launcher = activity.activityResultRegistry.register(
            "avatar-${UUID.randomUUID()}", activity, ActivityResultContracts.GetContent()
        ) { picker.receive(it) }
        picker = AvatarPicker(
            launch = { launcher.launch("image/*") },
            mime = { resolver.getType(it) },
            open = { uri, signal ->
                resolver.openAssetFileDescriptor(uri, "r", signal)?.let { descriptor ->
                    try {
                        descriptor.createInputStream()
                    } catch (error: Exception) {
                        descriptor.close()
                        throw error
                    }
                }
            },
        )
        current.getAndSet(picker)?.destroy()
        activity.lifecycle.addObserver(object : androidx.lifecycle.DefaultLifecycleObserver {
            override fun onDestroy(owner: androidx.lifecycle.LifecycleOwner) {
                current.compareAndSet(picker, null)
                picker.destroy()
            }
        })
    }

    @JvmStatic fun prepare(requestID: String) { current.get()?.prepare(requestID) }
    @JvmStatic fun pick(requestID: String): String = current.get()?.pick(requestID) ?: status("cancelled")
    @JvmStatic fun readChunk(requestID: String, offset: String): String =
        current.get()?.readChunk(requestID, offset) ?: ""
    @JvmStatic fun cancel(requestID: String) { current.get()?.cancel(requestID) }
    @JvmStatic fun finish(requestID: String) = cancel(requestID)
}

internal class AvatarPicker(
    private val launch: () -> Unit,
    private val mime: (Uri) -> String?,
    private val open: (Uri, CancellationSignal) -> InputStream?,
) {
    private class Request(val id: String) {
        val started = AtomicBoolean()
        val result = CompletableFuture<Uri?>()
        val cancellation = CancellationSignal()
        val stream = AtomicReference<InputStream?>()
        @Volatile var selection: AvatarSelection? = null
    }

    private val active = AtomicReference<Request?>()
    // Only main-thread callbacks touch the external launch. A cancelled activity result
    // still belongs to the original request, never to a later account's selection.
    private var launched: Request? = null

    fun prepare(id: String) {
        if (id.isNotBlank()) active.compareAndSet(null, Request(id))
    }

    fun receive(uri: Uri?) {
        val request = launched ?: return
        launched = null
        request.result.complete(uri)
    }

    fun pick(id: String): String {
        if (Looper.myLooper() == Looper.getMainLooper()) return status("failed")
        val request = active.get()?.takeIf { it.id == id } ?: return status("cancelled")
        if (!request.started.compareAndSet(false, true)) return status("failed")
        Handler(Looper.getMainLooper()).post {
            if (active.get() !== request || launched != null) {
                request.result.complete(null)
            } else {
                launched = request
                try {
                    launch()
                } catch (error: RuntimeException) {
                    launched = null
                    request.result.completeExceptionally(error)
                }
            }
        }
        fun cancelled() = active.get() !== request
        return try {
            val uri = request.result.get() ?: return status("cancelled")
            if (cancelled()) return status("cancelled")
            if (uri.scheme != "content") return status("unsupported")
            val type = mime(uri)
            if (cancelled()) return status("cancelled")
            val selection = AvatarSelection()
            val response = open(uri, request.cancellation)?.use { input ->
                request.stream.set(input)
                selection.read(type, input, ::cancelled)
            } ?: return status("failed")
            if (cancelled()) return status("cancelled")
            if (selection.ready) request.selection = selection
            response
        } catch (_: Exception) {
            status(if (cancelled()) "cancelled" else "failed")
        } finally {
            request.stream.set(null)
        }
    }

    fun readChunk(id: String, offset: String): String {
        val request = active.get()?.takeIf { it.id == id } ?: return ""
        return request.selection?.chunk(offset.toIntOrNull() ?: return "") ?: ""
    }

    fun cancel(id: String) {
        val request = active.get()?.takeIf { it.id == id } ?: return
        if (!active.compareAndSet(request, null)) return
        request.selection = null
        request.result.complete(null)
        CompletableFuture.runAsync {
            request.cancellation.cancel()
            request.stream.getAndSet(null)?.close()
        }
    }

    fun destroy() {
        active.get()?.let { cancel(it.id) }
        launched = null
    }
}
