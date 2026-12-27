using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel
{
  private void MergeInboxPage(IReadOnlyList<DirectConversation> page, bool replaceRows)
  {
    // Keep changed titles (and tombstones for conversations we left), but merge newer activity.
    var incoming = page.Select(item => ToRow(item)).ToArray();
    var rows = new List<DirectConversationRow>();
    var seen = new HashSet<string>(StringComparer.Ordinal);
    foreach (var current in Conversations)
    {
      if (rosterChangesDuringInboxLoad.Contains(current.Id))
      {
        var match = incoming.FirstOrDefault(item => item.Id == current.Id);
        rows.Add(WithLatestActivity(current, match?.UpdatedAt));
      }
      else if (!replaceRows) rows.Add(current);
      else continue;
      seen.Add(current.Id);
    }
    rows.AddRange(incoming.Where(row => !rosterChangesDuringInboxLoad.Contains(row.Id) && seen.Add(row.Id)));
    Conversations = rows;
  }

  private static DirectConversationRow WithLatestActivity(DirectConversationRow row, DateTimeOffset? updatedAt) =>
      updatedAt is { } time && time > row.UpdatedAt ? row with { UpdatedAt = time } : row;

  private void BumpConversationInboxRowIfReloadFailed(string conversationId, DateTimeOffset updatedAt)
  {
    if (State == LoadState.Error)
    {
      BumpConversationInboxRow(conversationId, updatedAt);
    }
  }

  private void BumpConversationInboxRow(string conversationId, DateTimeOffset updatedAt)
  {
    var existing = Conversations.FirstOrDefault(conversation =>
        string.Equals(conversation.Id, conversationId, StringComparison.Ordinal));
    if (existing is null)
    {
      return;
    }

    UpsertConversationFallbackRow(existing with { UpdatedAt = updatedAt });
  }
}
