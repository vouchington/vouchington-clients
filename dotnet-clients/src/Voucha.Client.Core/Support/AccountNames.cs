using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Support;

/// <summary>How screens name an account, matching the web. Account IDs only ever appear in link paths.</summary>
public static class AccountNames
{
  /// <summary>The first name the response includes, else "Deleted user".</summary>
  public static UiText Label(params string?[] names) =>
      First(names) ?? UiText.Localized(UiMessageKey.SharedUserDeletedUser);

  /// <summary>A roster entry: an account without a name is still a member; one missing from `users` is deleted.</summary>
  public static UiText Member(PublicUser? user) =>
      user is null
          ? Label()
          : First(user.Name, user.Username, user.DisplayAccount?.Name) ?? CommunityModmailNames.Member();

  private static UiText? First(params string?[] names) =>
      Array.Find(names, name => !string.IsNullOrWhiteSpace(name)) is { } name ? UiText.UserContent(name) : null;
}
