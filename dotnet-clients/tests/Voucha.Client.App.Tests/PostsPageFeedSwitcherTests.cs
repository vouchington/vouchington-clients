using System.Net;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task PostFeedSwitcherIsNamedShowsItsSelectionAndLoadsTheChosenFeed()
  {
    using var harness = new FeedHarness();
    harness.Page.ConfigureFeed(PostFeed.FromPath("/feed/posts/friends"));
    var picker = harness.Find<Picker>("post-feed-picker");

    Assert.True(picker.IsVisible);
    Assert.Equal(["Following", "People", "Topics", "Communities"], picker.ItemsSource.Cast<string>());
    Assert.Equal("People", picker.SelectedItem);
    Assert.Equal(harness.Text(UiMessageKey.ExtractedFeedFeedSubFilterTabsFeedFilters57702fa5),
        SemanticProperties.GetDescription(picker));

    await harness.ActAsync(() => picker.SelectedIndex = 2);

    Assert.StartsWith("/api/v1/feeds/posts/follow_topics?", harness.Handler.Paths[^1], StringComparison.Ordinal);
    Assert.False(harness.Find<VisualElement>("post-feed-communities-header").IsVisible);
  }

  [Theory]
  [InlineData("/feed/posts", "any")]
  [InlineData("/feed/posts/friends", "follow_users")]
  [InlineData("/feed/posts/communities", "follow_communities")]
  [InlineData("/feed/posts/topics", "follow_topics")]
  public async Task PostFeedLinkOpensTheFeedSelected(string path, string feedType)
  {
    using var harness = new FeedHarness();

    await harness.ActAsync(() => _ = harness.Page.ApplyFeedModeAsync(PostFeed.FromPath(path)));

    Assert.StartsWith($"/api/v1/feeds/posts/{feedType}?", Assert.Single(harness.Handler.Paths), StringComparison.Ordinal);
    Assert.Equal(PostFeed.All.ToList().IndexOf(PostFeed.FromPath(path)), harness.Find<Picker>("post-feed-picker").SelectedIndex);
  }

  [Fact]
  public async Task CommunitiesFeedShowsItsEmptyStateAndBrowseLinkOnlyWhenThereAreNoMorePages()
  {
    using var harness = new FeedHarness();
    await harness.ActAsync(() => _ = harness.Page.ApplyFeedModeAsync(PostFeed.Communities));
    var binding = Assert.IsType<PostsPageBinding>(harness.Page.BindingContext);

    Assert.True(harness.Find<VisualElement>("post-feed-communities-header").IsVisible);
    Assert.Equal(harness.Text(UiMessageKey.NativeDotnetCsharpCommunitiesCommunityPosts), harness.Page.Title);
    Assert.True(binding.ShowsNoCommunityPosts);
    Assert.False(binding.ShowsNoPosts);

    harness.Handler.HasNextPage = true;
    await harness.ActAsync(() => _ = harness.Page.ApplyFeedModeAsync(PostFeed.Communities));

    Assert.False(binding.ShowsNoCommunityPosts);
    Assert.False(binding.ShowsNoPosts);
  }

  [Fact]
  public async Task PostFeedDropsAnEarlierAccountsListWhenTheAccountChanges()
  {
    using var harness = new FeedHarness();
    harness.Handler.HasNextPage = true;
    await harness.ActAsync(() => _ = harness.Page.ApplyFeedModeAsync(PostFeed.People));
    var model = harness.Model;

    harness.Session.Account = "second";
    var binding = Assert.IsType<PostsPageBinding>(harness.Page.BindingContext);
    harness.Handler.Hold = new TaskCompletionSource();
    var earlierRequests = harness.Handler.Paths.Count;
    var refresh = binding.RefreshAfterSessionChangedAsync();

    Assert.Empty(model.Items);
    Assert.False(model.HasError);
    harness.Handler.Hold.SetResult();
    await refresh;
    Assert.DoesNotContain("after=", harness.Handler.Paths[earlierRequests], StringComparison.Ordinal);
  }

  private sealed class FeedHarness : IDisposable
  {
    private readonly UiLocaleController locale = new(new StubDeviceLanguageProvider("en"));
    private readonly UiLocalization localization;
    private readonly IDisposable copy;

    public FeedHarness()
    {
      PrepareHackerNewsFilters();
      localization = new UiLocalization(locale);
      copy = UiCopy.PushLocalization(localization);
      var client = new VouchaApiClient(new HttpClient(Handler) { BaseAddress = new Uri("https://api.test") });
      Model = new PostsListViewModel(new ApiPostsService(client), localization, locale);
      Page = new PostsPage(Model, Session, null!, Recovery(locale));
    }

    public FeedHandler Handler { get; } = new();

    public AccountSession Session { get; } = new();

    public PostsListViewModel Model { get; }

    public PostsPage Page { get; }

    public string Text(UiMessageKey key) => localization.Localize(key);

    public T Find<T>(string automationId) where T : VisualElement =>
        Assert.Single(VisualTreeElements.Descendants<T>(Page), element => element.AutomationId == automationId);

    public Task ActAsync(Action action) => ActAndLoadAsync(action, Model, () => Model.IsLoading);

    public void Dispose()
    {
      Model.Dispose();
      copy.Dispose();
      locale.Dispose();
    }
  }

  private sealed class FeedHandler : HttpMessageHandler
  {
    public bool HasNextPage { get; set; }

    public TaskCompletionSource? Hold { get; set; }

    public List<string> Paths { get; } = [];

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Paths.Add(request.RequestUri!.PathAndQuery);
      // Complete off the caller's stack so the page observes a real load, as it does on a device.
      await Task.Yield();
      if (Hold is { } hold) await hold.Task;
      // A new cursor each time, so the list follows empty pages up to its cap and keeps more to load.
      var page = HasNextPage
          ? $$"""{"has_next_page":true,"end_cursor":"cursor-{{Paths.Count}}"}"""
          : """{"has_next_page":false}""";
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent($$"""{"results":[],"posts":{},"users":{},"communities":{},"page_info":{{page}}}"""),
      };
    }
  }

  private sealed class AccountSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public string Account { get; set; } = "first";
    public SessionSnapshot Current => new(new User(Account, Account));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
