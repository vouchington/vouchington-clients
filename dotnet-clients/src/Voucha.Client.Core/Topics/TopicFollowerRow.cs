using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.Core.Topics;

public sealed record TopicFollowerRow(string Id, string DisplayName, string TargetPath)
{
  internal static TopicFollowerRow From(PublicUser user, IUiLocalization localization) => new(
      user.Id,
      localization.Resolve(AccountNames.Label(user.DisplayAccount?.Name, user.VerifiedDisplayName, user.Username)),
      NativeRoutePath.Entity("user", user.Username ?? user.Id));
}
