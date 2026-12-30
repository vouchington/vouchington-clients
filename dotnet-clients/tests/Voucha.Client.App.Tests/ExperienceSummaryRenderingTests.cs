using System.Reflection;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ExperienceSummaryRenderingTests
{
  private const string Summary = "Bank account · Apply";

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void FeedAndProfileCardsShowTheSummaryOnlyWithTheBody(bool profile)
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var page = profile ? (ContentPage)new ProfilePage() : new PostsPage();
    var collection = Named<CollectionView>(page, "authored-post-collection");
    var card = Assert.IsAssignableFrom<View>(collection.ItemTemplate.CreateContent());
    var label = Named<Label>(card, "experience-summary");
    var post = Report("bank_account");
    var rejected = post with { ClearanceStatus = "rejected" };

    foreach (var (shown, viewer, staff, visible) in new[]
    {
      (post, "other", false, true),
      (rejected, "author", false, false),
      (rejected, "other", false, false),
      (rejected, "other", true, true),
      (post with { DeletedAt = DateTimeOffset.UnixEpoch }, "other", false, false),
      (post with { PlaceholderState = "unmoderated" }, "other", false, false),
      (Report(null), "other", false, false),
    })
    {
      card.BindingContext = PostRows.From(shown, null, null, null) with { ViewerId = viewer, IsStaffViewer = staff };
      Assert.Equal(visible, label.IsVisible);
      Assert.Equal(visible ? Summary : null, label.Text);
    }
  }

  [Fact]
  public void DetailShowsTheSummaryOnlyWithTheBody()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var page = new PostDetailPage();
    var binding = new PostDetailPageBinding(
        new CommentThreadViewModel(
            DispatchProxy.Create<ICommentThreadService, AccountTypeAuthorRenderingTests.ThrowingProxy>(), "post"),
        new AnonymousSessionStore());
    var root = typeof(PostDetailPageBinding).GetProperty(nameof(PostDetailPageBinding.RootRow))!;
    var row = DetailRow(Report("bank_account"));
    root.SetValue(binding, row);
    page.BindingContext = binding;
    var label = Named<Label>(page, "experience-summary");
    Assert.True(label.IsVisible);
    Assert.Equal(Summary, label.Text);
    Assert.Equal("Private body", row.BodyText);

    var rejected = row with { Post = row.Post with { ClearanceStatus = "rejected" } };
    foreach (var (next, visible) in new[]
    {
      (rejected with { ViewerId = "author" }, false),
      (rejected with { ViewerId = "other" }, false),
      (rejected with { ViewerId = "other", IsStaffViewer = true }, true),
      (row with { Post = row.Post with { DeletedAt = DateTimeOffset.UnixEpoch } }, false),
      (row with { Post = row.Post with { PlaceholderState = "unmoderated" } }, false),
      (row with { IsCollapsed = true }, false),
      (row with { Depth = 1 }, false),
      (DetailRow(Report(null)), true),
    })
    {
      root.SetValue(binding, next);
      Assert.Equal(visible, label.IsVisible);
    }
  }

  [Fact]
  public void ProofBadgeTracksTheServerFlagAcrossReusedCardsAndThreadDetail()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var cards = new ContentPage[] { new ProfilePage(), new PostsPage() }
        .Select(page => Named<CollectionView>(page, "authored-post-collection"))
        .Select(collection => Assert.IsAssignableFrom<View>(collection.ItemTemplate.CreateContent())).ToList();
    var page = new PostDetailPage();
    var binding = new PostDetailPageBinding(
        new CommentThreadViewModel(
            DispatchProxy.Create<ICommentThreadService, AccountTypeAuthorRenderingTests.ThrowingProxy>(), "post"),
        new AnonymousSessionStore());
    var root = typeof(PostDetailPageBinding).GetProperty(nameof(PostDetailPageBinding.RootRow))!;
    page.BindingContext = binding;
    var verified = FixturePost("native.posts.review-linked-experiences");
    var unverified = FixturePost("native.posts.review-editable-experiences");
    Assert.True(verified.ProofVerified);
    Assert.False(unverified.ProofVerified);
    var label = UiLocalization.English.Localize(UiMessageKey.SharedProofVerified);
    foreach (var (post, visible) in new[]
    {
      (verified, true),
      (unverified, false),
      (verified, true),
      (Report(null), false),
      (verified with { PlaceholderState = "unmoderated" }, false),
      (verified with { DeletedAt = DateTimeOffset.UnixEpoch }, false),
    })
    {
      foreach (var card in cards)
      {
        card.BindingContext = PostRows.From(post, null, null, null);
        AssertBadge(card, visible);
      }
      root.SetValue(binding, DetailRow(post));
      AssertBadge(page, visible);
      Assert.Equal(visible ? label : null, CommunityPostRow.FromPost(post, null, localization: UiLocalization.English).ProofVerifiedLabel);
    }

    void AssertBadge(Element element, bool visible)
    {
      var badge = Named<Label>(element, "proof-verified");
      Assert.Equal(visible, badge.IsVisible);
      Assert.Equal(visible ? label : null, badge.Text);
    }

    static Post FixturePost(string fixture) => JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse(fixture), VouchaApiJson.Options)!.Post;
  }

  private static T Named<T>(Element root, string id) where T : VisualElement =>
      Assert.Single(root.GetVisualTreeDescendants().OfType<T>(), element => element.AutomationId == id);

  private static Post Report(string? template) =>
      new Post("post", "experience", "Report", "Private body", "author")
      {
        ExperienceTemplateKey = template,
        StructuredData = new ExperienceDetails("apply", OutcomeText: template is null ? "Kept" : null),
      };

  private static PostDetailPageRow DetailRow(Post post) =>
      new(post, "experience", "post", 0, false, false, false,
          false, false, false, false, false, false, false, false, false, false,
          null, null, null, null, UiLocalization.English);
}
