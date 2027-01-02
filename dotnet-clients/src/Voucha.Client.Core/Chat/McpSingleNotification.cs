using System.Text.Json;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Chat;

public sealed record McpSingleNotification(bool DeletionQueued) : McpResultFact
{
  internal static McpSingleNotification? Read(JsonElement args, JsonElement result, bool deletion)
  {
    if (result.GetPropertyCount() != 1 || !McpFactJson.Bool(result, "success", out var ok) || !ok) return null;
    var input = args;
    if (!deletion && (args.GetPropertyCount() != 2 || !McpFactJson.Object(args, "arguments", out input))) return null;
    return input.GetPropertyCount() == 1 && McpFactJson.Text(input, "notification_id", out var id) &&
        id.Length == 36 && Guid.TryParseExact(id, "D", out _) ? new(deletion) : null;
  }

  internal override IReadOnlyList<string> Lines(IUiLocalization localization) =>
      [localization.Localize(DeletionQueued ? UiMessageKey.NativeMcpFactsNotificationsDeletionQueued : UiMessageKey.NativeMcpFactsNotificationsRead)];
}
