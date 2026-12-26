using Microsoft.Maui;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Theory]
  [InlineData("pending_approval")]
  [InlineData("automod_held")]
  [InlineData(null)]
  public async Task AnUnpublishedPostOffersOnlyEditAndDelete(string? state)
  {
    var published = state is null;
    var post = Post("root", null) with { PostType = "discussion", CanDelete = true };
    var service = new ThreadService(new PostResponse(post, CommunityReviewState: state), Response([]), Response([]));
    var binding = new PostDetailPageBinding(
        new CommentThreadViewModel(service, post.Id, "author"),
        new SessionStore(new SessionSnapshot(new User("author", "author", Roles: []))));

    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);

    var row = binding.RootRow!;
    Assert.Equal(published, binding.ShowDiscussion);
    Assert.Equal(published, row.CanSave);
    Assert.Equal(published, row.CanReply);
    Assert.Equal(published, row.CanQuote);
    Assert.Equal(published, row.CanSharePermalink);
    Assert.True(row.CanEdit);
    Assert.True(row.CanDelete);
    if (!published) Assert.False(row.CanInteractWithVotes);
    Assert.Equal(!published, binding.HasCommunityReviewNotice);
    Assert.Equal(
        state switch { "pending_approval" => "Waiting for approval", "automod_held" => "Held by automod", _ => null },
        binding.CommunityReviewNoticeTitle);
    Assert.Equal(published, binding.CommunityReviewNoticeDescription is null);
  }

  [Theory]
  [InlineData("native.posts.author-community-review.community-rejected", "Rejected by this community", true)]
  [InlineData("native.posts.moderator-removed-community-post", "Removed from this community", false)]
  public async Task RejectedAndRemovedPostsStayReadableWithoutActions(string fixture, string title, bool hasReason)
  {
    PrepareCollapseResources();
    var reasonLabel = UiMessageKey.ModerationNoticesCommunityRejectedReasonLabel;
    Application.Current!.Resources[reasonLabel.Value] = UiLocalization.English.Localize(reasonLabel);
    var detail = JsonSerializer.Deserialize<PostResponse>(ApiFixtureLoader.LoadResponse(fixture), VouchaApiJson.Options)!;
    var post = detail.Post with { CanEditContent = true, CanDelete = true, CanLock = true };
    var viewer = hasReason ? post.CreatedById! : "community-moderator";
    var service = new ThreadService(detail with { Post = post }, Response([Post("reply", post.Id)]), Response([]));
    var binding = new PostDetailPageBinding(new CommentThreadViewModel(service, post.Id, viewer),
        new SessionStore(new(new User(viewer, viewer))));
    var page = new PostDetailPage { BindingContext = binding };
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);

    var notice = Assert.Single(page.GetVisualTreeDescendants().OfType<VerticalStackLayout>(),
        view => view.AutomationId == "community-review-notice");
    Assert.True(notice.IsVisible);
    var labels = notice.GetVisualTreeDescendants().OfType<Label>().Where(label => label.IsVisible).Select(label => label.Text).ToArray();
    Assert.Contains(title, labels);
    Assert.Equal(hasReason, labels.Contains("Reason from moderator:"));
    Assert.Equal(hasReason, labels.Contains("Off topic for this community."));
    var row = Assert.IsType<PostDetailPageRow>(binding.RootRow);
    Assert.True(row.ShowBodyContent);
    Assert.False(binding.ShowDiscussion);
    Assert.Empty(binding.CommentRows);
    Assert.False(row.CanInteractWithVotes);
    Assert.False(row.CanSave);
    Assert.False(row.CanSharePermalink);
    Assert.False(row.CanReport);
    Assert.False(row.CanReply);
    Assert.False(row.CanEdit);
    Assert.False(row.CanDelete);
    Assert.False(row.CanLock);
  }

  [Theory]
  [InlineData("community_removed", "<b>Keep & read</b>", true)]
  [InlineData("community_rejected", null, false)]
  [InlineData("community_rejected", "  ", false)]
  [InlineData("pending_approval", "stale", false)]
  public async Task OnlyReadOnlyPostsShowANonemptyReasonAsPlainText(string state, string? reason, bool visible)
  {
    PrepareCollapseResources();
    var root = Post("root", null);
    var detail = new PostResponse(root, CommunityReviewState: state, CommunityRejectionReason: reason);
    var service = new ThreadService(detail, Response([]), Response([]));
    var binding = new PostDetailPageBinding(new CommentThreadViewModel(service, root.Id, "author"),
        new SessionStore(new(new User("author", "author"))));
    var page = new PostDetailPage { BindingContext = binding };
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);

    var notice = Assert.Single(page.GetVisualTreeDescendants().OfType<VerticalStackLayout>(),
        view => view.AutomationId == "community-review-notice");
    var labels = notice.GetVisualTreeDescendants().OfType<Label>().Where(label => label.IsVisible).ToList();
    Assert.Equal(visible ? 4 : 2, labels.Count);
    if (visible)
    {
      var literal = Assert.Single(labels, label => label.Text == reason);
      Assert.Equal(TextType.Text, literal.TextType);
    }
  }
}
