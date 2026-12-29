using System.Net;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record MembershipRefundOperation(
    [property: JsonPropertyName("id"), JsonRequired] string Id,
    [property: JsonPropertyName("amount"), JsonRequired] Money Amount,
    [property: JsonPropertyName("requested_at"), JsonRequired] DateTimeOffset RequestedAt,
    [property: JsonPropertyName("stopped"), JsonRequired] bool Stopped,
    [property: JsonPropertyName("cancellation_pending"), JsonRequired] bool CancellationPending);

public sealed record RefundableCharge(
    [property: JsonPropertyName("charge_id")] string? ChargeId,
    [property: JsonPropertyName("invoice_id")] string InvoiceId,
    [property: JsonPropertyName("payment_intent_id")] string? PaymentIntentId,
    [property: JsonPropertyName("amount")] Money Amount,
    [property: JsonPropertyName("amount_refunded")] Money AmountRefunded,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonPropertyName("description")] string? Description);

public sealed record RefundableCharges(
    [property: JsonPropertyName("charges")] IReadOnlyList<RefundableCharge> Charges,
    [property: JsonPropertyName("operations"), JsonRequired] IReadOnlyList<MembershipRefundOperation> Operations,
    [property: JsonPropertyName("charges_error_code")] string? ChargesErrorCode = null);

public sealed record RefundResolution([property: JsonPropertyName("reason")] string Reason);

public static partial class VouchaApiEndpoints
{
  public static ApiRequest MembershipRefundableCharges(string userId) =>
      Get("/api/v1/memberships/refundable-charges", new Dictionary<string, string> { ["user_id"] = userId });

  public static ApiRequest ResolveMembershipRefund(string operationId, string reason) =>
      new(HttpMethod.Post, $"/api/v1/memberships/refund-operations/{Path(operationId)}/resolution")
      {
        Body = new RefundResolution(reason),
      };
}

public sealed partial class VouchaApiClient
{
  internal async Task ResolveMembershipRefundAsync(string operationId, string reason, long epoch, CancellationToken token)
  {
    var request = VouchaApiEndpoints.ResolveMembershipRefund(operationId, reason) with { ExpectedSessionEpoch = epoch };
    using var response = await SendMutationAsync(request, token).ConfigureAwait(false);
    if (!response.IsSuccessStatusCode)
    {
      var body = await ReadErrorBodyAsync(response.Content, token).ConfigureAwait(false);
      throw new VouchaApiException(response.StatusCode, body, response.Headers.RetryAfter?.Delta);
    }
    if (response.StatusCode != HttpStatusCode.NoContent)
      throw DecodeFailure(response, "unexpected refund resolution status");
  }
}
