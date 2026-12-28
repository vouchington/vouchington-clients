using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record EmptyJsonObjectBody;

public sealed record MembershipRefundBody(
    [property: JsonPropertyName("cancel")] bool Cancel,
    [property: JsonPropertyName("charge_id")] string ChargeId,
    [property: JsonPropertyName("idempotency_key")] string IdempotencyKey,
    [property: JsonPropertyName("invoice_id")] string InvoiceId,
    [property: JsonPropertyName("reason")] string Reason,
    [property: JsonPropertyName("user_id")] string UserId);
