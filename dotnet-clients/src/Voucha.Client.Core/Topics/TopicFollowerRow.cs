using Voucha.Client.Core.Api;
using Voucha.Client.Core.Navigation;

namespace Voucha.Client.Core.Topics;

public sealed record TopicFollowerRow(string Id, string DisplayName, string TargetPath)
{
  internal static TopicFollowerRow From(PublicUser user) => new(
      user.Id,
      user.DisplayAccount?.Name ?? user.VerifiedDisplayName ?? user.Username ?? user.Id,
      NativeRoutePath.Entity("user", user.Username ?? user.Id));
}
