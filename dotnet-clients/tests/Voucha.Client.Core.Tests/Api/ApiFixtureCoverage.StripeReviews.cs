using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  public static Dictionary<string, ApiRequest> WithStripeReviewEndpoints(this Dictionary<string, ApiRequest> registry)
  {
    const string id = "70000000-0000-7000-8000-000000008411";
    const string cursor = "eyJpZCI6IjcwMDAwMDAwLTAwMDAtNzAwMC04MDAwLTAwMDAwMDAwODQxMSIsInNjb3BlIjoic3RyaXBlLXB1cmNoYXNlLWNvbGxpc2lvbi1yZXZpZXdzOmlkLWRlc2MifQ";
    registry["native.admin.stripe-reviews.page"] = VouchaApiEndpoints.StripeReviews();
    registry["native.admin.stripe-reviews.after"] = VouchaApiEndpoints.StripeReviews(cursor);
    registry["native.admin.stripe-reviews.detail"] = VouchaApiEndpoints.StripeReview(id);
    registry["native.admin.stripe-reviews.dismiss"] = VouchaApiEndpoints.DismissStripeReview(id);
    registry["native.admin.stripe-reviews.reversal"] = VouchaApiEndpoints.CreateStripeReversalCase(id,
        new StripeReversalCase(new Money(1250, "usd"), "price_fixture_pro", "2026-11-01T00:00:00Z", "2026-12-01T00:00:00Z"));
    return registry;
  }
}
