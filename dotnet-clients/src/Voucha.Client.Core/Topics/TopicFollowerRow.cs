using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.Core.Topics;

public sealed record TopicFollowerRow(
    string Id,
    UiText Name,
    string TargetPath,
    IUiLocalization Localization,
    TopicImagePlacement? ProfileImagePlacement)
{
  // Resolved on read, so the "Deleted user" fallback follows the current locale.
  public string DisplayName => Localization.Resolve(Name);

  internal static TopicFollowerRow From(PublicUser user, IUiLocalization localization) => new(
      user.Id,
      AccountNames.Label(user.DisplayAccount?.Name, user.VerifiedDisplayName, user.Username),
      NativeRoutePath.Entity("user", user.Username ?? user.Id),
      localization,
      user.ProfileImagePlacement);
}
