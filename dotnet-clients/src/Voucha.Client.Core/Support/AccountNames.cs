using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Support;

/// <summary>How screens name an account, matching the web. Account IDs only ever appear in link paths.</summary>
public static class AccountNames
{
  public static UiText ModerationActor(ModerationActorSummary actor)
  {
    ArgumentNullException.ThrowIfNull(actor);
    if (actor.IsDeleted == true) return UiText.Localized(UiMessageKey.SharedUserDeletedUser);
    return Named(actor.VerifiedDisplayName, actor.Username) ?? UiText.Localized(
        actor.IsDeleted == false ? UiMessageKey.SharedUserUnnamedUser : UiMessageKey.SharedUserDeletedUser);
  }

  /// <summary>The first name the response includes, else "Deleted user".</summary>
  public static UiText Label(params string?[] names) =>
      First(names) ?? UiText.Localized(UiMessageKey.SharedUserDeletedUser);

  /// <summary>The first name the response includes, for places where the web shows no one without a name.</summary>
  public static UiText? Named(params string?[] names) => First(names);

  /// <summary>
  /// The byline of a thread post. The server withholds <c>created_by</c> for anonymous posts and deleted accounts.
  /// </summary>
  public static UiText Author(Post post)
  {
    ArgumentNullException.ThrowIfNull(post);
    if (post.CreatedBy is { } user) return Label(user.DisplayAccount?.Name, user.Username);
    return UiText.Localized(post.IsAnonymous == true
        ? UiMessageKey.NativeDotnetPostsAnonymous
        : UiMessageKey.NativeDotnetPostsDeleted);
  }

  /// <summary>A roster entry: an account without a name, or missing from `users`, is unknown.</summary>
  public static UiText Member(PublicUser? user) =>
      First(user?.Name, user?.Username, user?.DisplayAccount?.Name)
      ?? UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityMemberRowUnknownUser0bca6947);

  private static UiText? First(params string?[] names) =>
      Array.Find(names, name => !string.IsNullOrWhiteSpace(name)) is { } name ? UiText.UserContent(name) : null;
}
