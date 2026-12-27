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

  private void ApplyLoadedRoster(
      long revision, DirectConversation conversation, DirectMessageParticipantsResponse page)
  {
    if (revision != rosterRevision) return;
    ParticipantAddPolicy = conversation.ParticipantAddPolicy ?? "owner_only";
    Participants = ParticipantRows(page.Results);
  }

  private DirectMessageParticipantRow[] ParticipantRows(IReadOnlyList<DirectMessageParticipant> roster)
  {
    var isOwner = roster.Any(participant =>
        string.Equals(participant.UserId, currentUserId, StringComparison.Ordinal) &&
        string.Equals(participant.Role, "owner", StringComparison.Ordinal));
    return roster.Select(participant => ToRow(participant, isOwner)).ToArray();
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
