using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel
{
  // A message refresh may finish after a participant write without changing the selected thread.
  private long rosterRevision;
  private readonly HashSet<string> rosterChangesDuringInboxLoad = new(StringComparer.Ordinal);

  private void RecordRosterChange(string conversationId)
  {
    rosterRevision++;
    if (conversationLoading) rosterChangesDuringInboxLoad.Add(conversationId);
  }

  // The server admits at most 50 participant records, even when a page contains just one.
  private const int MaxParticipants = 50;

  private async Task<IReadOnlyList<DirectMessageParticipant>?> ReadCompleteRosterAsync(
      string conversationId, CancellationToken cancellationToken)
  {
    var generation = selectionGeneration;
    var revision = rosterRevision;
    var participants = new List<DirectMessageParticipant>();
    var positions = new Dictionary<string, int>(StringComparer.Ordinal);
    var cursors = new HashSet<string>(StringComparer.Ordinal);
    string? after = null;
    for (var index = 0; index < MaxParticipants; index++)
    {
      cancellationToken.ThrowIfCancellationRequested();
      var page = await messagesService.FetchDirectConversationParticipantsAsync(conversationId, after, cancellationToken)
          .ConfigureAwait(true);
      if (!isCurrentMember() || generation != selectionGeneration || revision != rosterRevision) return null;
      foreach (var participant in page.Results)
      {
        // An overlapping page can withdraw an avatar. Keep the position but refresh the row.
        if (positions.TryGetValue(participant.Id, out var position))
        {
          participants[position] = participant;
        }
        else
        {
          positions.Add(participant.Id, participants.Count);
          participants.Add(participant);
        }
      }
      if (participants.Count > MaxParticipants) break;
      if (!page.PageInfo.HasMorePages) return participants;

      after = page.PageInfo.EndCursor;
      if (string.IsNullOrEmpty(after) || !cursors.Add(after)) break;
    }
    // An incomplete read must never replace a known roster.
    throw new InvalidOperationException(localization.Localize(UiMessageKey.NativeDotnetCsharpActionFailed));
  }

  private void ApplyLoadedRoster(
      long revision, DirectConversation conversation, IReadOnlyList<DirectMessageParticipant>? roster)
  {
    if (revision != rosterRevision || roster is null) return;
    NeedsRecipientRefresh = false;
    ParticipantAddPolicy = conversation.ParticipantAddPolicy ?? "owner_only";
    Participants = ParticipantRows(roster);
  }

  private DirectMessageParticipantRow[] ParticipantRows(IReadOnlyList<DirectMessageParticipant> roster)
  {
    var isOwner = roster.Any(participant =>
        string.Equals(participant.UserId, currentUserId, StringComparison.Ordinal) &&
        string.Equals(participant.Role, "owner", StringComparison.Ordinal));
    return roster.Where(participant => participant.RemovedAt is null).Select(participant => ToRow(participant, isOwner)).ToArray();
  }

  private DirectMessageParticipantRow ToRow(
      DirectMessageParticipant participant,
      bool isOwner)
  {
    var canRemove = participant.UserId is not null &&
        ((isOwner && !string.Equals(
            participant.UserId,
            currentUserId,
            StringComparison.Ordinal)) ||
        (!isOwner && string.Equals(
            participant.UserId,
            currentUserId,
            StringComparison.Ordinal)));
    return new DirectMessageParticipantRow(
        participant.Id,
        participant.UserId,
        string.IsNullOrWhiteSpace(participant.Username)
            ? UiText.Localized(UiMessageKey.NativeDotnetDirectMessagesMember)
            : UiText.Verbatim(UiUserHandle.FromUsername(participant.Username).Value),
        participant.Role,
        participant.Role switch
        {
          "owner" => UiText.Localized(UiMessageKey.NativeDotnetDirectMessagesRoleOwner),
          "member" => UiText.Localized(UiMessageKey.NativeDotnetDirectMessagesRoleMember),
          _ => UiText.Verbatim(participant.Role),
        },
        canRemove,
        UiText.Localized(
            string.Equals(participant.UserId, currentUserId, StringComparison.Ordinal)
                ? UiMessageKey.NativeDotnetCsharpCommunitiesLeave
                : UiMessageKey.NativeDotnetCsharpCommunitiesRemove),
        localization,
        participant.ProfileImagePlacement)
    {
      Username = participant.Username,
    };
  }
}
