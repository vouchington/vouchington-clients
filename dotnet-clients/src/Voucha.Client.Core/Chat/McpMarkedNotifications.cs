using System.Text.Json;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Chat;

public sealed record McpMarkedNotifications(int Marked, bool Queued) : McpResultFact
{
  internal static McpMarkedNotifications? Read(JsonElement content) =>
      content.TryGetProperty("marked_read", out var number) && number.ValueKind == JsonValueKind.Number &&
      number.TryGetInt32(out var count) && count >= 0 && McpFactJson.Bool(content, "has_more", out var queued)
          ? new(count, queued) : null;

  internal override IReadOnlyList<string> Lines(IUiLocalization localization)
  {
    var label = localization.Localize(UiMessageKey.NativeMcpFactsNotificationsMarkedThisCall);
    var result = $"{label}: {localization.FormatNumber(Marked)}";
    return Queued ? [result, localization.Localize(UiMessageKey.NativeMcpFactsNotificationsContinuationQueued)] : [result];
  }
}
