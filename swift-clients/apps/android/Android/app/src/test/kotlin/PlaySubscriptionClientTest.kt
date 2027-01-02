package voucha.android

import org.junit.Assert.assertSame
import org.junit.Assert.assertNull
import org.junit.Assert.assertThrows
import org.junit.Test

class PlaySubscriptionClientTest {
    private val monthly = PlayPlan("voucha.plus.monthly", "monthly", null)
    private val discount = monthly.copy(offer = "intro")
    private val other = monthly.copy(product = "voucha.pro.monthly")

    @Test fun exactPlanAndOfferOnly() {
        val annual = monthly.copy(basePlan = "annual")
        val rows = listOf(other, annual, discount, monthly)
        assertSame(monthly, monthly.select(rows) { it })
        assertSame(discount, discount.select(rows) { it })
        assertNull(monthly.select(rows.dropLast(1)) { it })
        assertNull(discount.select(listOf(monthly)) { it })
        assertNull(monthly.select(rows + monthly) { it })
    }

    @Test fun incompleteLaunchIsRejected() {
        assertThrows(IllegalArgumentException::class.java) { monthly.copy(offer = " ") }
        assertThrows(IllegalArgumentException::class.java) { monthly.copy(product = "") }
        assertThrows(IllegalArgumentException::class.java) { monthly.copy(basePlan = "") }
    }
}
