using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class ModerationActorLabelTests
{
  [Theory]
  [InlineData(false, null, null, "Unnamed user")]
  [InlineData(false, "Name", "handle", "Name")]
  [InlineData(false, " ", "handle", "handle")]
  [InlineData(true, "Name", "handle", "Deleted user")]
  [InlineData(null, null, null, "Deleted user")]
  public void ActorLabelRespectsExplicitDeletionAndLegacyRecords(
      bool? deleted, string? display, string? username, string expected)
  {
    var actor = new ModerationActorSummary("id", username, display, null, deleted);
    Assert.Equal(expected, UiLocalization.English.Resolve(AccountNames.ModerationActor(actor)));
  }
}
