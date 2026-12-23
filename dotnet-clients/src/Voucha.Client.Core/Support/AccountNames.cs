using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Support;

/// <summary>How screens name an account, matching the web. Account IDs only ever appear in link paths.</summary>
public static class AccountNames
{
  /// <summary>The first name the response includes, else "Deleted user".</summary>
  public static UiText Label(params string?[] names) =>
      First(names) ?? UiText.Localized(UiMessageKey.SharedUserDeletedUser);

  /// <summary>A roster entry: an account without a name, or missing from `users`, is unknown.</summary>
  public static UiText Member(PublicUser? user) =>
      First(user?.Name, user?.Username, user?.DisplayAccount?.Name)
      ?? UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityMemberRowUnknownUser0bca6947);

  private static UiText? First(params string?[] names) =>
      Array.Find(names, name => !string.IsNullOrWhiteSpace(name)) is { } name ? UiText.UserContent(name) : null;
}
