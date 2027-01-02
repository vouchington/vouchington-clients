package voucha.android

import com.android.billingclient.api.BillingClient
import com.android.billingclient.api.BillingResult
import com.android.billingclient.api.Purchase
import com.android.billingclient.api.PurchasesUpdatedListener
import com.android.billingclient.api.QueryPurchasesParams

/** Only the token crosses the verification boundary. Status never grants a plan. */
internal class PlayObservation private constructor(val token: String, val status: Status) {
    enum class Status { PENDING, FINISHING, PURCHASED }

    class Replacement(val products: List<String>, val token: String?)

    companion object {
        fun read(purchase: Purchase, products: Set<String>): PlayObservation? {
            val update = purchase.pendingPurchaseUpdate
            return select(
                purchase.packageName,
                purchase.products,
                products,
                purchase.purchaseToken,
                purchase.purchaseState,
                purchase.isAcknowledged,
                update?.let { Replacement(it.products, it.purchaseToken) },
            )
        }

        fun select(
            application: String,
            observed: List<String>,
            catalog: Set<String>,
            token: String?,
            state: Int,
            acknowledged: Boolean,
            replacement: Replacement? = null,
        ): PlayObservation? {
            if (replacement != null) {
                return select(application, replacement.products, catalog, replacement.token, Purchase.PurchaseState.PENDING, false)
            }
            if (application != "ai.voucha.android" || token.isNullOrBlank()) return null
            if (observed.isEmpty() || !observed.all { it in catalog }) return null
            val status = when (state) {
                Purchase.PurchaseState.PENDING -> Status.PENDING
                Purchase.PurchaseState.PURCHASED -> if (acknowledged) Status.PURCHASED else Status.FINISHING
                else -> return null
            }
            return PlayObservation(token, status)
        }
    }
}

/** Use one instance per signed-in billing connection. The caller owns session fencing and delivery. */
internal class PlaySubscriptionObservations(
    products: Set<String>,
    private val report: (Int, List<PlayObservation>) -> Unit,
) : PurchasesUpdatedListener {
    private val catalog = products.toSet()

    fun query(client: BillingClient) {
        val request = QueryPurchasesParams.newBuilder()
            .setProductType(BillingClient.ProductType.SUBS)
            .build()
        client.queryPurchasesAsync(request) { result, purchases -> onPurchasesUpdated(result, purchases) }
    }

    override fun onPurchasesUpdated(result: BillingResult, purchases: MutableList<Purchase>?) {
        val rows = if (result.responseCode == BillingClient.BillingResponseCode.OK) {
            purchases.orEmpty().mapNotNull { PlayObservation.read(it, catalog) }
        } else {
            emptyList()
        }
        report(result.responseCode, rows)
    }
}
