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
}
