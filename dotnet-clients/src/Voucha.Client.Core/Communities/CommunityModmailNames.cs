using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed record CommunityModmailPersonLabel(UiText Text, string? ProfilePath);

public sealed record CommunityModmailRowLinks(
    string? SubjectPath,
    CommunityModmailPersonLabel? Assignee,
    string ThreadPath,
    UiText ThreadLabel,
    UiText ThreadDescription);

public sealed record CommunityModmailThreadHeader(
    CommunityModmailPersonLabel Subject,
    CommunityModmailPersonLabel? Assignee);

/// <summary>How modmail names people, matching the web. Account IDs only ever appear in link paths.</summary>
public static class CommunityModmailNames
{
  public static CommunityModmailPersonLabel InboxSubject(CommunityModmailThread thread)
  {
    ArgumentNullException.ThrowIfNull(thread);
    return Subject(thread, UiMessageKey.ExtractedCommunitiesModmailInboxUserSubjectuserid8254fa04);
  }

  public static CommunityModmailPersonLabel? InboxAssignee(CommunityModmailThread thread)
  {
    ArgumentNullException.ThrowIfNull(thread);
    return Assignee(thread, UiMessageKey.ExtractedCommunitiesModmailInboxAssignedToAssignedmodid8de12935);
  }

  /// <summary>A moderator sees the member; a member sees the community instead of themselves.</summary>
  public static CommunityModmailThreadHeader Header(CommunityModmailThread thread, bool isModerator)
  {
    ArgumentNullException.ThrowIfNull(thread);
    return new(
        isModerator
            ? Subject(thread, UiMessageKey.ExtractedThreadidModmailThreadClientMemberSubjectuseridD67b2b8c)
            : new(UiText.UserContent(thread.CommunityName), null),
        Assignee(thread, UiMessageKey.ExtractedThreadidModmailThreadClientAssignedToAssignedmodid3baaa2ab));
  }

  private static CommunityModmailPersonLabel Subject(CommunityModmailThread thread, UiMessageKey format)
  {
    if (thread.SubjectUserId is not { } userId)
    {
      return new(UiText.Localized(UiMessageKey.ExtractedCommunitiesModmailInboxAnonymousRequest66f732e1), null);
    }

    // A member without a username is shown as just "Member", without the format around it.
    if (!thread.SubjectDeleted && thread.SubjectUsername is null)
    {
      return new(Member(), ProfilePath(userId));
    }

    return Person(userId, thread.SubjectUsername, thread.SubjectDeleted, format, "subjectUserId");
  }

  private static CommunityModmailPersonLabel? Assignee(CommunityModmailThread thread, UiMessageKey format) =>
      thread.AssignedModId is { } userId
          ? Person(userId, thread.AssignedModeratorUsername, thread.AssignedModeratorDeleted, format, "assignedModId")
          : null;

  private static CommunityModmailPersonLabel Person(
      string userId,
      string? username,
      bool deleted,
      UiMessageKey format,
      string placeholder)
  {
    var name = deleted
        ? UiText.Localized(UiMessageKey.SharedUserDeletedUser)
        : username is null ? Member() : UiText.UserContent(username);
    return new(UiText.Localized(format, (placeholder, name)), deleted ? null : ProfilePath(username ?? userId));
  }

  internal static UiText Member() =>
      UiText.Localized(UiMessageKey.ExtractedThreadidModmailThreadClientMember7c968fb7);

  internal static string ProfilePath(string idOrUsername) => $"/user/{idOrUsername}";
}
