using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityBanRowStateTests
{
  // Offsets are seconds from the injected clock; null means the field is unset.
  [Theory]
  [InlineData(null, null, "active", "Active", "Activo")]
  [InlineData(null, 1, "active", "Active", "Activo")]
  [InlineData(null, 0, "expired", "Expired", "Vencido")]
  [InlineData(null, -1, "expired", "Expired", "Vencido")]
  [InlineData(-1, null, "lifted", "Lifted", "Levantado")]
  [InlineData(-1, 1, "lifted", "Lifted", "Levantado")]
  [InlineData(-2, -1, "lifted", "Lifted", "Levantado")]
  public void BanHasOneTranslatedStateAndOnlyAnActiveOneCanBeLifted(
      int? liftedAfter, int? expiresAfter, string status, string english, string spanish)
  {
    var clock = new ConfirmationClock();
    var now = clock.GetUtcNow();
    var ban = new CommunityBan(
        "ban-1", "case-1", "community-1", "user-1", null, null,
        expiresAfter is { } expires ? now.AddSeconds(expires) : null, now, now,
        liftedAfter is { } lifted ? now.AddSeconds(lifted) : null, null);
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);

    var row = CommunityBanRow.FromBan(ban, new Dictionary<string, PublicUser>(), localization, clock);

    Assert.Equal(status, row.Status);
    Assert.Equal(status == "active", row.CanLift);
    Assert.Equal(english, localization.Resolve(row.StatusText));
    controller.ApplySavedLocale("es");
    Assert.Equal(spanish, localization.Resolve(row.StatusText));
  }
}
