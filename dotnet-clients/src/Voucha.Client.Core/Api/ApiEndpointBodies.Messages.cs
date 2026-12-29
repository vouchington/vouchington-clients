using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record CreateDirectConversationBody(
    [property: JsonPropertyName("user_ids")] IReadOnlyList<string> UserIds);

public sealed record SendDirectMessageBody(
    [property: JsonPropertyName("text")] string Text,
    [property: JsonPropertyName("expected_recipient_ids"), JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    IReadOnlyList<string>? ExpectedRecipientIds = null);

public sealed record AddDirectConversationParticipantBody(
    [property: JsonPropertyName("user_id")] string UserId);

public sealed record UpdateDirectConversationParticipantPolicyBody(
    [property: JsonPropertyName("participant_add_policy")] string ParticipantAddPolicy);
