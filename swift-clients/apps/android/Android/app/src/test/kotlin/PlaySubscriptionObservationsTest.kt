package voucha.android

import com.android.billingclient.api.Purchase.PurchaseState
import org.junit.Assert.assertEquals
import org.junit.Assert.assertFalse
import org.junit.Assert.assertNull
import org.junit.Test

class PlaySubscriptionObservationsTest {
    private val product = "voucha.plus.monthly"
    private val catalog = setOf(product)

    private fun observation(
        state: Int = PurchaseState.PURCHASED,
        acknowledged: Boolean = true,
        token: String = "fixture-old",
        app: String = "ai.voucha.android",
        products: List<String> = listOf(product),
        update: PlayObservation.Replacement? = null,
    ) = PlayObservation.select(app, products, catalog, token, state, acknowledged, update)

    @Test fun replacementUsesOnlyNewEvidence() {
        val update = PlayObservation.Replacement(listOf(product), "fixture-new")
        val row = requireNotNull(observation(products = listOf("older-plan"), update = update))
        assertEquals("fixture-new", row.token)
        assertEquals(PlayObservation.Status.PENDING, row.status)
        assertFalse(row.toString().contains("fixture-new"))
        assertNull(observation(update = PlayObservation.Replacement(listOf(product), null)))
        assertNull(observation(update = PlayObservation.Replacement(listOf("other"), "fixture-new")))
    }

    @Test fun pendingAndFinishingAreDistinctFromAcknowledgedPurchases() {
        assertEquals(PlayObservation.Status.PENDING, observation(PurchaseState.PENDING)?.status)
        assertEquals(PlayObservation.Status.FINISHING, observation(acknowledged = false)?.status)
        assertEquals(PlayObservation.Status.PURCHASED, observation()?.status)
        assertEquals("fixture-old", observation(PurchaseState.PENDING)?.token)
    }

    @Test fun unknownOrIncompleteObservationsAreNotSubmitted() {
        assertNull(observation(app = "voucha.android"))
        assertNull(observation(token = "  "))
        assertNull(observation(products = emptyList()))
        assertNull(observation(products = listOf(product, "other")))
        assertNull(observation(PurchaseState.UNSPECIFIED_STATE))
    }
}
