using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>Why a post waiting for approval was held by automod.</summary>
/// <param name="RuleId">The rule, or null once it is hard-deleted.</param>
/// <param name="RuleText">What a person wrote for the rule.</param>
public sealed record CommunityAutomodHold(
    [property: JsonPropertyName("rule_id"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? RuleId,
    [property: JsonPropertyName("rule_text"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? RuleText);
