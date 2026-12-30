using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record StripePurchaseReview(
    [property: JsonPropertyName("id"), JsonRequired] string Id,
    [property: JsonPropertyName("membership_source_id"), JsonRequired] string MembershipSourceId,
    [property: JsonPropertyName("membership_provider_lineage_id"), JsonRequired] string MembershipProviderLineageId,
    [property: JsonPropertyName("membership_lineage_binding_id"), JsonRequired] string MembershipLineageBindingId,
    [property: JsonPropertyName("originating_invoice_id"), JsonRequired] string OriginatingInvoiceId,
    [property: JsonPropertyName("winning_source_kind"), JsonRequired] string WinningSourceKind,
    [property: JsonPropertyName("winning_plan"), JsonRequired] string WinningPlan,
    [property: JsonPropertyName("collision_at"), JsonRequired] DateTimeOffset CollisionAt,
    [property: JsonPropertyName("invoice_line_count"), JsonRequired] int InvoiceLineCount,
    [property: JsonPropertyName("mapped_membership_line_count"), JsonRequired] int MappedMembershipLineCount,
    [property: JsonPropertyName("created_at"), JsonRequired] DateTimeOffset CreatedAt);

public sealed record StripeReviewPage(
    [property: JsonPropertyName("results"), JsonRequired] IReadOnlyList<StripePurchaseReview> Results,
    [property: JsonPropertyName("page_info"), JsonRequired] PageInfo PageInfo);

public sealed record StripeReviewReceipt(
    [property: JsonPropertyName("disposed"), JsonRequired] bool Disposed,
    [property: JsonPropertyName("reversal_case_created"), JsonRequired] bool ReversalCaseCreated);

public sealed record StripeReversalCase(
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("stripe_price_id")] string StripePriceId,
    [property: JsonPropertyName("period_started_at")] string PeriodStartedAt,
    [property: JsonPropertyName("period_ends_at")] string PeriodEndsAt);

public static partial class VouchaApiEndpoints
{
  private const string StripeReviewsPath = "/api/v1/admin/membership-stripe-purchase-collision-reviews";

  public static ApiRequest StripeReviews(string? after = null) =>
      Get(StripeReviewsPath, Query(("limit", "25"), ("after", after)));

  public static ApiRequest StripeReview(string id) => Get($"{StripeReviewsPath}/{Path(id)}");

  public static ApiRequest DismissStripeReview(string id) =>
      new(HttpMethod.Post, $"{StripeReviewsPath}/{Path(id)}/disposition") { Body = new { } };

  public static ApiRequest CreateStripeReversalCase(string id, StripeReversalCase request) =>
      new(HttpMethod.Post, $"{StripeReviewsPath}/{Path(id)}/disposition") { Body = request };
}
