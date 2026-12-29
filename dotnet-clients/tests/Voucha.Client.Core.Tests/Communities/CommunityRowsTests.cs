using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityRowsTests
{
  [Fact]
  public void CommunityMemberRowNamesTheAccountAndNeverItsId()
  {
    var member = new CommunityMember("member-1", "community-1", "user-1", "moderator");

    var named = CommunityMemberRow.FromMember(member, new PublicUser("user-1", "tester", Name: "Test User"));
    var username = CommunityMemberRow.FromMember(member, new PublicUser("user-1", "tester"));
    var fallback = CommunityMemberRow.FromMember(member, null);

    Assert.Equal("Test User", named.DisplayName);
    Assert.Equal("tester", username.DisplayName);
    Assert.Equal("Unknown user", fallback.DisplayName);
    Assert.Equal("Unknown user", CommunityMemberRow.FromMember(member, new PublicUser("user-1", null)).DisplayName);
  }

  [Fact]
  public void CommunityMemberRowCarriesOnlyThePublicUsersCanonicalImagePlacement()
  {
    var placement = new TopicImagePlacement("image-1", "placement-1", 3);
    var row = CommunityMemberRow.FromMember(
        new CommunityMember("member-1", "community-1", "user-1", "moderator"),
        new PublicUser("user-1", "moderator", ProfileImagePlacement: placement));

    Assert.Equal("Moderator", row.Role);
    Assert.Equal(placement, row.ProfileImagePlacement);
    Assert.Null(CommunityMemberRow.FromMember(
        new CommunityMember("member-2", "community-1", "user-2", "member"),
        new PublicUser("user-2", "member", ProfileImageId: "legacy-only")).ProfileImagePlacement);
  }

  [Fact]
  public void CommunityPostSeriesOnlyLinksVisibleSiblings()
  {
    var post = new Post("one", "experience", "First", "Body", "author")
    {
      ExperienceSeriesPreview = [new("one", "First"), new("two", "Next")],
    };

    var latest = CommunityPostRow.FromPost(post, null).SeriesLatest;
    Assert.Equal("/experience/two", Assert.Single(latest, row => row.IsLink).Path);
    Assert.Empty(CommunityPostRow.FromPost(post with { DeletedAt = DateTimeOffset.UnixEpoch }, null).SeriesLatest);
    Assert.Empty(CommunityPostRow.FromPost(post with { PlaceholderState = "hidden" }, null).SeriesLatest);
    Assert.Empty(CommunityPostRow.FromPost(post with { ClearanceStatus = "rejected" }, null).SeriesLatest);
    Assert.Empty(CommunityPostRow.FromPost(post with { ExperienceSeriesPreview = [new("one", "First")] }, null).SeriesLatest);
  }

  [Fact]
  public void CommunityPostRowUsesTitleSlugAndIdFallbacks()
  {
    var titled = CommunityPostRow.FromPost(
        new Post("post-1", "discussion", "Title", "Body", "user-1"),
        new PostMetrics(null, "post-1", new PostMetricCounts(1)));
    var slugged = CommunityPostRow.FromPost(
        new Post("post-2", null, null, "Body", "user-1", Slug: "slug-title"),
        null);
    var fallback = CommunityPostRow.FromPost(
        new Post("post-3", null, null, "Body", "user-1"),
        null);

    Assert.Equal("Title", titled.Title);
    Assert.Equal("discussion", titled.ProtocolPostType);
    Assert.Equal("Discussion", titled.PostType);
    Assert.Equal(1, titled.ReplyCount);
    Assert.Equal("slug-title", slugged.Title);
    Assert.Equal("post", slugged.ProtocolPostType);
    Assert.Equal("Post", slugged.PostType);
    Assert.Equal("post-3", fallback.Title);
  }

  [Fact]
  public void CommunityPostRowUsesTheServerProvidedLinkEmbed()
  {
    var row = CommunityPostRow.FromPost(
        new Post("post-1", "link", "Title", null, "user-1"),
        null,
        new UrlEmbed(Title: "Provider title", SourceUrl: "https://example.com/source"));

    Assert.Equal("Provider title", row.EmbedPreview?.Title);
    Assert.Equal(new Uri("https://example.com/source"), row.EmbedPreview?.SourceUrl);
  }

  [Fact]
  public void CommunityPostRowOnlyAppliesLanguageToAnAuthoredTitle()
  {
    var authored = CommunityPostRow.FromPost(
        new Post("post-1", "discussion", "  عنوان  ", null, "user-1", DeclaredLanguage: "ar"), null);
    var fallback = CommunityPostRow.FromPost(
        new Post("post-2", "discussion", "  ", null, "user-1", Slug: "system-slug", DeclaredLanguage: "ar"), null);

    Assert.Equal("عنوان", authored.Title);
    Assert.Equal("RightToLeft", authored.TitleFlowDirection);
    Assert.Equal("system-slug", fallback.Title);
    Assert.Null(fallback.TitleFlowDirection);
  }

  [Fact]
  public void LocalizedManagementRowsResolveAgainAfterLocaleChanges()
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    var invite = new CommunityInvite(
        Id: "invite-1",
        CommunityId: "community-1",
        InvitedUserId: null,
        InvitedEmail: null,
        InvitedById: "moderator-1",
        AcceptedAt: null,
        AcceptedById: null,
        DeclinedAt: null,
        RevokedAt: null,
        CreatedAt: DateTimeOffset.UnixEpoch);
    var inviteRow = CommunityInviteRow.FromInvite(invite, new Dictionary<string, PublicUser>(), localization);
    var summaryRow = new CommunitySummaryRow(
        "summary-1",
        UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesPinnedPost),
        UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesOrder, ("value", 2)),
        null,
        localization);

    Assert.Equal("Deleted user", inviteRow.Recipient);
    Assert.Equal("Pinned post", summaryRow.Title);
    Assert.Equal("Order 2", summaryRow.Subtitle);

    controller.ApplySavedLocale("es");

    Assert.Equal("Usuario eliminado", inviteRow.Recipient);
    Assert.Equal("Publicación fijada", summaryRow.Title);
    Assert.Equal("Orden 2", summaryRow.Subtitle);
  }

  [Fact]
  public void MemberRolesAndPostTypesResolveAgainAfterLocaleChanges()
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    var member = CommunityMemberRow.FromMember(
        new CommunityMember("member-1", "community-1", "user-1", "owner"),
        new PublicUser("user-1", "owner"),
        localization);
    var post = CommunityPostRow.FromPost(
        new Post("post-1", "discussion", "Title", null, "user-1"),
        null,
        localization);

    Assert.Equal("owner", member.ProtocolRole);
    Assert.Equal("Owner", member.Role);
    Assert.Equal("discussion", post.ProtocolPostType);
    Assert.Equal("Discussion", post.PostType);

    controller.ApplySavedLocale("fr");

    Assert.Equal("Propriétaire", member.Role);
    Assert.Equal("Discussion", post.PostType);
  }

}
