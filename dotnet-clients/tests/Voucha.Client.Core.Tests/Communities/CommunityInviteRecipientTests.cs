using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;
using static Voucha.Client.Core.Tests.Communities.CommunityDetailViewModelCoverageFixtures;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityInviteRecipientTests
{
  public static TheoryData<string?, string?, string, string, string?> Recipients => new()
  {
    { "friend@example.test", "named", "friend@example.test", "friend@example.test", null },
    { null, "named", "@river", "@river", "/user/river" },
    { null, "unnamed", "Unknown user", "Usuario desconocido", "/user/unnamed" },
    { null, "gone", "Deleted user", "Usuario eliminado", null },
    { null, null, "Deleted user", "Usuario eliminado", null },
  };

  [Theory]
  [MemberData(nameof(Recipients))]
  public void RecipientIsNamedFromTheUsersSideload(
      string? email, string? userId, string english, string spanish, string? profilePath)
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));

    var row = CommunityInviteRow.FromInvite(Invite("invite-1", userId, email), Users(), new UiLocalization(controller));

    Assert.Equal(english, row.Recipient);
    Assert.Equal(profilePath, row.ProfilePath);
    controller.ApplySavedLocale("es");
    Assert.Equal(spanish, row.Recipient);
  }

  [Theory]
  [InlineData("pending", "Pending", "Pendiente")]
  [InlineData("accepted", "Accepted", "Aceptado")]
  [InlineData("declined", "Declined", "Rechazado")]
  [InlineData("revoked", "Revoked", "Revocado")]
  [InlineData("unrecognized", "unrecognized", "unrecognized")]
  public void StatusIsTranslatedAndAnUnknownOneKeepsTheProtocolValue(
      string status, string english, string spanish)
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    var invite = Invite("invite-1", null, "friend@example.test");
    var row = CommunityInviteRow.FromInvite(invite, Users(), localization) with { Status = status };

    Assert.Equal(english, localization.Resolve(row.StatusText));
    controller.ApplySavedLocale("es");
    Assert.Equal(spanish, localization.Resolve(row.StatusText));
  }

  [Fact]
  public async Task DeclinedInviteRowShowsTheTranslatedStatus()
  {
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(hasMembership: true, hasPendingApplication: false));
    service.InvitesResponses.Clear();
    var declined = Invite("invite-1", null, "friend@example.test") with { DeclinedAt = DateTimeOffset.UnixEpoch };
    service.InvitesResponses.Enqueue(new(
        [new EntityReference(null, null, declined.Id, null, null, null, null, null, null, null, null)],
        new PageInfo(null, false, null),
        new Dictionary<string, CommunityInvite> { [declined.Id] = declined },
        new Dictionary<string, PublicUser>()));
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var viewModel = new CommunityDetailViewModel(
        service, new TestSessionStore(SessionSnapshotForTests.Authenticated), localization: new UiLocalization(controller));

    await viewModel.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Invites, TestContext.Current.CancellationToken);

    var row = Assert.Single(viewModel.Invites);
    Assert.Equal("Declined", row.Subtitle);
    controller.ApplySavedLocale("es");
    Assert.Equal("Rechazado", row.Subtitle);
  }

  [Fact]
  public async Task FirstAndLaterPagesNameEveryKindOfRecipient()
  {
    var service = new ScriptedCommunitiesService();
    SeedLoadResponseSet(service, CreateDetailResponse(hasMembership: true, hasPendingApplication: false));
    service.InvitesResponses.Clear();
    service.InvitesResponses.Enqueue(Page("first", "next-page"));
    service.InvitesResponses.Enqueue(Page("later", null));
    var viewModel = new CommunityDetailViewModel(service, new TestSessionStore(SessionSnapshotForTests.Authenticated));

    await viewModel.LoadSurfaceAsync("community-1", CommunityDetailSurfaceSection.Invites, TestContext.Current.CancellationToken);
    await viewModel.LoadMoreCommunityListAsync(TestContext.Current.CancellationToken);

    Assert.Equal(
        new[] { "first", "later" }.SelectMany(prefix => new (string, string?)[]
        {
          ($"{prefix}@example.test", null),
          ($"@{prefix}-river", $"/user/{prefix}-river"),
          ("Unknown user", $"/user/{prefix}-unnamed"),
          ("Deleted user", null),
          ("Deleted user", null),
        }),
        viewModel.Invites.Select(row => (row.Title, row.TitleLinkPath)));
  }

  private static Dictionary<string, PublicUser> Users() => new()
  {
    ["named"] = new PublicUser("named", "river"),
    ["unnamed"] = new PublicUser("unnamed", null),
  };

  private static CommunityInvite Invite(string id, string? userId, string? email) =>
      new(id, "community-1", userId, email, "moderator-1", null, null, null, null, DateTimeOffset.UnixEpoch);

  private static CommunityInvitesResponse Page(string prefix, string? nextCursor)
  {
    CommunityInvite[] invites =
    [
      Invite($"{prefix}-email", null, $"{prefix}@example.test"),
      Invite($"{prefix}-named", $"{prefix}-named", null),
      Invite($"{prefix}-unnamed", $"{prefix}-unnamed", null),
      Invite($"{prefix}-missing", $"{prefix}-gone", null),
      Invite($"{prefix}-nobody", null, null),
    ];
    return new(
        invites.Select(invite => new EntityReference(null, null, invite.Id, null, null, null, null, null, null, null, null)).ToArray(),
        new PageInfo(nextCursor, nextCursor is not null, null),
        invites.ToDictionary(invite => invite.Id),
        new Dictionary<string, PublicUser>
        {
          [$"{prefix}-named"] = new($"{prefix}-named", $"{prefix}-river"),
          [$"{prefix}-unnamed"] = new($"{prefix}-unnamed", null),
        });
  }
}
