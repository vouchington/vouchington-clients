using System.Text.Json;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Chat;

/// <summary>Only the count belongs to the receipt. Notification bodies and actor maps stay out.</summary>
internal sealed record McpUnreadFact(UiCappedCount Count) : McpResultFact
{
  internal override IReadOnlyList<string> Lines(IUiLocalization localization) =>
      [localization.Localize(UiMessageKey.NativeMcpFactsNotificationsUnread),
       new UiLocalizedValueFormatter(localization).Format(Count, "cappedCount")];

  internal static McpUnreadFact? Read(JsonElement content) =>
      content.TryGetProperty("unread_count", out var value) && value.ValueKind == JsonValueKind.Number &&
      value.TryGetInt32(out var count) && count >= 0 &&
      McpFactJson.Bool(content, "unread_count_capped", out var capped)
          ? new McpUnreadFact(new UiCappedCount(count, capped))
          : null;
}
