using System.Text.Json;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Chat;

public sealed record McpDomainFact(string Hostname, int Upvotes, int Downvotes, decimal WeightedScore) : McpResultFact
{
  internal override IReadOnlyList<string> Lines(IUiLocalization localization) =>
  [
    localization.Localize(UiMessageKey.NativeMcpFactsDomainTitle),
    $"{localization.Localize(UiMessageKey.NativeMcpFactsDomainHostname)}: {localization.Resolve(UiText.UserContent(Hostname))}",
    $"{localization.Localize(UiMessageKey.NativeMcpFactsDomainUpvotes)}: {localization.FormatNumber(Upvotes)}",
    $"{localization.Localize(UiMessageKey.NativeMcpFactsDomainDownvotes)}: {localization.FormatNumber(Downvotes)}",
    $"{localization.Localize(UiMessageKey.NativeMcpFactsDomainWeightedScore)}: {localization.FormatNumber(WeightedScore)}",
  ];

  internal static McpDomainFact? Read(JsonElement content)
  {
    if (!McpFactJson.Text(content, "hostname", out var host) || host.Length is 0 or > 253 ||
        !host.Split('.').All(ValidLabel) ||
        !McpFactJson.Text(content, "hostname_id", out var id) || id.Length != 36 || !Guid.TryParseExact(id, "D", out _) ||
        !McpFactJson.Object(content, "domain_trust", out var trust) ||
        !Count(trust, "votes_count_up", out var up) || !Count(trust, "votes_count_down", out var down) ||
        !trust.TryGetProperty("votes_score_net", out var score) || score.ValueKind != JsonValueKind.Number ||
        !score.TryGetDecimal(out var weighted)) return null;
    return new(host, up, down, weighted);
  }

  private static bool ValidLabel(string label) =>
      label.Length is > 0 and <= 63 && label[0] != '-' && label[^1] != '-' &&
      label.All(character => char.IsAsciiLetterOrDigit(character) || character == '-');

  private static bool Count(JsonElement trust, string key, out int count)
  {
    count = 0;
    return trust.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Number &&
        value.TryGetInt32(out count) && count >= 0;
  }
}
