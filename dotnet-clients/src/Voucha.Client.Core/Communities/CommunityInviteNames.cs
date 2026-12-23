using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

/// <summary>Who an invite row names, matching the web. Account IDs only ever appear in link paths.</summary>
internal static class CommunityInviteNames
{
  public static (UiText Text, string? ProfilePath) Recipient(
      CommunityInvite invite,
      IReadOnlyDictionary<string, PublicUser> users)
  {
    if (invite.InvitedEmail is { } email)
    {
      return (UiText.Verbatim(email), null);
    }

    if (invite.InvitedUserId is not { } userId || !users.TryGetValue(userId, out var user))
    {
      return (UiText.Localized(UiMessageKey.SharedUserDeletedUser), null);
    }

    return user.Username is { } username
        ? (UiText.UserContent($"@{username}"), CommunityModmailNames.ProfilePath(username))
        : (UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityMemberRowUnknownUser0bca6947),
            CommunityModmailNames.ProfilePath(userId));
  }
}
