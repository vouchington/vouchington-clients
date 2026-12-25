using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Fact]
  public async Task ALocaleChangeRefreshesLinkedExperiencesUnderAnUnchangedPost()
  {
    var post = Post("root", null) with { PostType = "review" };
    var service = new ThreadService(new PostResponse(post), Response([]), Response([]));
    var binding = new PostDetailPageBinding(
        new CommentThreadViewModel(service, post.Id), new SessionStore(SessionSnapshot.Anonymous));
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    var changed = new List<string?>();
    binding.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

    binding.OnUiLocaleChanged();

    Assert.Contains(nameof(PostDetailPageBinding.ReviewLinkedExperiences), changed);
  }
}
