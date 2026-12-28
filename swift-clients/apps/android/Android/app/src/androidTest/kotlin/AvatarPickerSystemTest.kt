package voucha.android

import android.accessibilityservice.AccessibilityService
import android.content.Intent
import android.content.IntentFilter
import android.os.Build
import android.view.accessibility.AccessibilityEvent
import androidx.test.platform.app.InstrumentationRegistry
import java.util.UUID
import java.util.concurrent.CompletableFuture
import java.util.concurrent.TimeUnit
import org.json.JSONObject
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertTrue
import org.junit.Test

/** Run on the disposable API 35 AVD before any account fixtures are installed. */
class AvatarPickerSystemTest {
    @Test fun systemBackCompletesTheAttachedPicker() {
        check(Build.VERSION.SDK_INT == 35 && Build.HARDWARE == "ranchu")
        check(InstrumentationRegistry.getArguments().getString("vouchaDisposableAvd") == "true")
        val instrumentation = InstrumentationRegistry.getInstrumentation()
        val context = instrumentation.targetContext
        val launch = requireNotNull(context.packageManager.getLaunchIntentForPackage(context.packageName))
        val activity = instrumentation.startActivitySync(launch.addFlags(Intent.FLAG_ACTIVITY_NEW_TASK))
        val request = UUID.randomUUID().toString()
        // Observe the production launch without intercepting it or manufacturing an activity result.
        val filter = IntentFilter(Intent.ACTION_GET_CONTENT).apply {
            addCategory(Intent.CATEGORY_OPENABLE)
            addDataType("image/*")
        }
        val monitor = instrumentation.addMonitor(filter, null, false)
        val automation = instrumentation.uiAutomation
        val result = CompletableFuture<String>()
        try {
            AvatarPickerBridge.prepare(request)
            automation.executeAndWaitForEvent({
                CompletableFuture.runAsync {
                    result.complete(AvatarPickerBridge.pick(request))
                }
            }, { event ->
                (event.eventType == AccessibilityEvent.TYPE_WINDOW_STATE_CHANGED ||
                    event.eventType == AccessibilityEvent.TYPE_WINDOW_CONTENT_CHANGED) &&
                    event.packageName?.toString() in pickerPackages &&
                    automation.rootInActiveWindow?.packageName?.toString() == event.packageName?.toString()
            }, 30_000)
            assertEquals(1, monitor.hits)
            assertFalse(result.isDone)
            assertTrue(automation.performGlobalAction(AccessibilityService.GLOBAL_ACTION_BACK))
            assertEquals("cancelled", JSONObject(result.get(15, TimeUnit.SECONDS)).getString("status"))
            assertEquals("", AvatarPickerBridge.readChunk(request, "0"))
            instrumentation.runOnMainSync {
                assertFalse(activity.isDestroyed || activity.isFinishing)
            }
        } finally {
            AvatarPickerBridge.finish(request)
            instrumentation.removeMonitor(monitor)
            instrumentation.runOnMainSync { activity.finish() }
        }
    }

    private val pickerPackages = setOf(
        "com.android.documentsui", "com.google.android.documentsui",
        "com.android.providers.media.module", "com.google.android.providers.media.module",
        "com.android.photopicker", "com.google.android.photopicker",
    )
}
