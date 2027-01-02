package voucha.android

import android.content.Context
import android.os.Handler
import android.os.Looper
import com.android.billingclient.api.BillingClient
import java.util.concurrent.CompletableFuture
import java.util.concurrent.ConcurrentHashMap
import java.util.concurrent.TimeUnit
import org.json.JSONArray
import org.json.JSONObject

/** One explicit request. Swift waits off the UI thread and cancels by request ID. */
object PlayRestoreBridge {
    private lateinit var application: Context
    private val requests = ConcurrentHashMap<String, CompletableFuture<String>>()

    internal fun attach(context: Context) {
        application = context.applicationContext
    }

    fun prepare(id: String) {
        check(requests.putIfAbsent(id, CompletableFuture()) == null)
    }

    fun finish(id: String) {
        requests.remove(id)?.cancel(false)
    }

    fun query(id: String, encoded: String): String {
        val request = checkNotNull(requests[id])
        val input = JSONArray(encoded)
        val plans = (0 until input.length()).map { index ->
            val row = input.getJSONObject(index)
            require(row.getString("environment") == "test" && row.getString("application") == "ai.voucha.android")
            PlayPlan(row.getString("product"), row.getString("basePlan"), null)
        }.toSet()
        require(plans.isNotEmpty())
        val handler = Handler(Looper.getMainLooper())
        check(handler.post {
            if (request.isDone) return@post
            try {
                val client = PlaySubscriptionClient(application, plans, { !request.isDone }, listenForUpdates = false) { code, rows ->
                    if (code == BillingClient.BillingResponseCode.OK) {
                        val result = JSONArray()
                        rows.forEach { row ->
                            result.put(JSONObject().put("token", row.token).put("status", row.status.name))
                        }
                        request.complete(result.toString())
                    } else {
                        request.completeExceptionally(IllegalStateException("Play query failed"))
                    }
                }
                request.whenComplete { _, _ -> handler.post { client.close() } }
                client.start { client.restore() }
            } catch (_: Exception) {
                request.completeExceptionally(IllegalStateException("Play unavailable"))
            }
        })
        try {
            return request.get(30, TimeUnit.SECONDS)
        } finally {
            finish(id)
        }
    }
}
