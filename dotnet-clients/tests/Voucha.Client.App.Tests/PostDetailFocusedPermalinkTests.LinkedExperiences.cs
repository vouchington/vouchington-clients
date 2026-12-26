using System.Text.Json;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Tests.Api;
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
    var response = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.review-linked-experiences"), VouchaApiJson.Options)!;
    var service = new ThreadService(response, Response([]), Response([]));
    var binding = new PostDetailPageBinding(
        new CommentThreadViewModel(service, response.Post.Id), new SessionStore(SessionSnapshot.Anonymous));
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    Assert.Equal(2, binding.ReviewLinkedExperiences!.Count);
    var changed = new List<string?>();
    binding.PropertyChanged += (_, args) => changed.Add(args.PropertyName);

    binding.OnUiLocaleChanged();

    Assert.Contains(nameof(PostDetailPageBinding.ReviewLinkedExperiences), changed);
  }
}
