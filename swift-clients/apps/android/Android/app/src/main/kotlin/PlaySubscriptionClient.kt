package voucha.android

import android.content.Context
import com.android.billingclient.api.BillingClient
import com.android.billingclient.api.BillingClientStateListener
import com.android.billingclient.api.BillingResult
import com.android.billingclient.api.PendingPurchasesParams
import com.android.billingclient.api.ProductDetails
import com.android.billingclient.api.Purchase
import com.android.billingclient.api.QueryProductDetailsParams

/** Catalog selection never falls back from an unavailable offer to a different price. */
internal data class PlayPlan(val product: String, val basePlan: String, val offer: String?) {
    init {
        require(product.isNotBlank() && basePlan.isNotBlank() && (offer == null || offer.isNotBlank()))
    }

    fun <T> select(items: List<T>, identity: (T) -> PlayPlan?): T? =
        items.singleOrNull { identity(it) == this }
}

internal class PlayPrice(val formattedPrice: String, val billingPeriod: String, val cycles: Int)

internal class PlaySubscriptionClient(
    context: Context,
    plans: Set<PlayPlan>,
    private val current: () -> Boolean,
    private val listenForUpdates: Boolean,
    private val report: (Int, List<PlayObservation>) -> Unit,
) : AutoCloseable {
    private val catalog = plans.toSet()
    private val observations = PlaySubscriptionObservations(catalog.map { it.product }.toSet()) { code, rows ->
        if (active()) report(code, rows)
    }
    private val client = BillingClient.newBuilder(context.applicationContext)
        .enablePendingPurchases(PendingPurchasesParams.newBuilder().enableOneTimeProducts().build())
        .enableAutoServiceReconnection()
        .setListener { result, purchases ->
            if (listenForUpdates && active()) handleUpdate(result, purchases)
        }
        .build()

    @Volatile private var closed = false
    private fun active() = !closed && current()

    fun start(ready: () -> Unit) {
        if (!active() || catalog.isEmpty()) return
        client.startConnection(object : BillingClientStateListener {
            override fun onBillingSetupFinished(result: BillingResult) {
                if (!active()) return
                if (result.responseCode == BillingClient.BillingResponseCode.OK) ready()
                else report(result.responseCode, emptyList())
            }

            override fun onBillingServiceDisconnected() {
                if (active()) report(BillingClient.BillingResponseCode.SERVICE_DISCONNECTED, emptyList())
            }
        })
    }

    fun restore() {
        if (active() && catalog.isNotEmpty()) observations.query(client)
    }

    private fun handleUpdate(result: BillingResult, purchases: MutableList<Purchase>?) {
        if (result.responseCode == BillingClient.BillingResponseCode.ITEM_ALREADY_OWNED) {
            restore()
            return
        }
        observations.onPurchasesUpdated(result, purchases)
    }

    /** Refresh before checkout. Never store offer tokens or ProductDetails in durable state. */
    fun prices(plan: PlayPlan, complete: (Int, List<PlayPrice>) -> Unit) {
        if (!active()) return
        if (plan !in catalog) {
            complete(BillingClient.BillingResponseCode.ITEM_UNAVAILABLE, emptyList())
            return
        }
        val item = QueryProductDetailsParams.Product.newBuilder()
            .setProductType(BillingClient.ProductType.SUBS)
            .setProductId(plan.product)
            .build()
        val request = QueryProductDetailsParams.newBuilder().setProductList(listOf(item)).build()
        client.queryProductDetailsAsync(request) { result, response ->
            if (!active()) return@queryProductDetailsAsync
            if (result.responseCode != BillingClient.BillingResponseCode.OK) {
                complete(result.responseCode, emptyList())
                return@queryProductDetailsAsync
            }
            val details = response.productDetailsList.singleOrNull {
                it.productId == plan.product && it.productType == BillingClient.ProductType.SUBS
            }
            val selected = details?.let { selectOffer(plan, it) }
            val prices = selected?.pricingPhases?.pricingPhaseList.orEmpty().map {
                PlayPrice(it.formattedPrice, it.billingPeriod, it.billingCycleCount)
            }
            if (prices.isEmpty()) complete(BillingClient.BillingResponseCode.ITEM_UNAVAILABLE, emptyList())
            else complete(result.responseCode, prices)
        }
    }

    private fun selectOffer(plan: PlayPlan, product: ProductDetails): ProductDetails.SubscriptionOfferDetails? =
        plan.select(product.subscriptionOfferDetails.orEmpty()) { item ->
            val offer = item.offerId
            if (item.basePlanId.isBlank() || (offer != null && offer.isBlank())) null
            else PlayPlan(product.productId, item.basePlanId, offer)
        }?.takeIf { it.offerToken.isNotBlank() }

    override fun close() {
        if (closed) return
        closed = true
        client.endConnection()
    }
}
