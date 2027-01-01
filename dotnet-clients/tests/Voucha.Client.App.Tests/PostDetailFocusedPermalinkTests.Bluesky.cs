using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Theory]
  [InlineData(null, "everyone", true)]
  [InlineData("pending_approval", "everyone", false)]
  [InlineData(null, "users", false)]
  public async Task ShareOnBlueskyChecksCurrentPostAndViewerAtTheButton(string? state, string audience, bool available)
  {
    PrepareCollapseResources();
    var key = UiMessageKey.ExtractedPostsShareOnBlueskyMenuItemShareOnBluesky;
    Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var root = Post("root", null) with
    {
      Title = "A & B #1", Slug = "slug", ClearanceStatus = "approved", Privacy = "public", Broadcast = audience,
    };
    var service = new ThreadService(new PostResponse(root, CommunityReviewState: state), Response([]), Response([]));
    var session = new SessionStore(new(new User("author", "author")));
    var binding = new PostDetailPageBinding(new CommentThreadViewModel(service, root.Id, "author"), session);
    var page = new PostDetailPage { BindingContext = binding };
    var viewers = new MutableNavigationViewerProvider();
    var enabled = new NavigationViewer(true, [], new Dictionary<string, bool> { ["fediverse"] = true }, "author");
    var browser = new ComposerBrowser();
    page.AttachBluesky(viewers, browser, new Uri("https://web.test/"));
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    var button = Assert.Single(page.GetVisualTreeDescendants().OfType<Button>(), b => b.AutomationId == "post-share-bluesky");
    Assert.False(button.IsVisible);
    viewers.SetViewer(enabled);
    Assert.Equal(available, button.IsVisible);
    Assert.Equal("Share on Bluesky", button.Text);
    button.SendClicked();
    if (available)
    {
      var url = Assert.Single(browser.Opened);
      Assert.Equal("https://bsky.app/intent/compose?text=A%20%26%20B%20%231%0A%0Ahttps%3A%2F%2Fweb.test%2Fdiscussion%2Fslug",
          url.AbsoluteUri);
    }
    else Assert.Empty(browser.Opened);
    viewers.SetViewer(enabled with { FeatureFlags = null });
    Assert.False(button.IsVisible);
    button.SendClicked();
    viewers.SetViewer(enabled);
    session.SetCurrent(SessionSnapshot.Anonymous);
    button.SendClicked();
    page.DetachBluesky();
    viewers.SetViewer(enabled with { IdentityId = "other" });
    Assert.False(button.IsVisible);
    Assert.Equal(available ? 1 : 0, browser.Opened.Count);
  }

  private sealed class ComposerBrowser : INativeExternalBrowser
  {
    internal List<Uri> Opened { get; } = [];
    public Task<bool> OpenAsync(Uri uri, CancellationToken cancellationToken = default)
    {
      Opened.Add(uri);
      return Task.FromResult(true);
    }
  }
}
