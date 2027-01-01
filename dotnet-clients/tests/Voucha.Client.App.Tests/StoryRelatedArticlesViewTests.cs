using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class StoryRelatedArticlesViewTests
{
  [Fact]
  public async Task ExpandingPersonalizedStoryShowsOfficialAndFollowedArticlesOnce()
  {
    ConfigureResources();
    using var handler = new PersonalizedStoryHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiNewsFeedService(new VouchaApiClient(http));
    var page = await service.GetNewsFeedPageAsync(NewsFeedScope.YourFeed, cancellationToken: TestContext.Current.CancellationToken);
    var view = new StoryRelatedArticlesView { PrimaryItem = Assert.Single(page.Items) };
    var toggle = Find<Button>(view, "story-related-articles");
    Assert.Equal("2 related articles", toggle.Text);
    toggle.SendClicked();
    Assert.Equal(["Official", "Followed"], VisualTreeElements.Descendants<Label>(view)
        .Select(label => label.Text).Where(text => text is "Official" or "Followed"));
    Assert.Equal(1, handler.Requests);
  }

  private sealed class PersonalizedStoryHandler : HttpMessageHandler
  {
    public int Requests { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests++;
      const string body = """
          {"results":[{"id":"p","entity_id":"p","story_id":"s","delivery_type":"direct"}],
           "page_info":{"has_next_page":false},
           "story_expansions":{"s":{"item_ids":["o","p","f"]}},
           "story_member_pages":{"s":{"item_ids":["f"],"page_info":{"has_next_page":false}}},
           "rss_feed_items":{"p":{"id":"p","data":{"title":"Primary"}},"o":{"id":"o","data":{"title":"Official"}},"f":{"id":"f","data":{"title":"Followed"}}}}
          """;
      return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK) { Content = new StringContent(body) });
    }
  }

  [Fact]
  public async Task HiddenStoryPeersStayInPaginationStateButNotInTheExpandedView()
  {
    ConfigureResources();
    var hidden = Item("preview-hidden") with { IsHidden = true };
    var related = new StoryRelatedArticles("story", "primary", [hidden, Item("preview-visible")], new("after", true, null), UiLocalization.English)
    { IsExpanded = true };
    var primary = Item("primary") with { StoryId = "story", StoryArticles = related };
    var service = new Service(primary);
    var model = new NewsFeedsViewModel(service);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var view = new StoryRelatedArticlesView { PrimaryItem = primary };
    Task? pending = null;
    view.LoadMoreRequested += (_, _) => pending = model.LoadMoreStoryArticlesAsync(primary, TestContext.Current.CancellationToken);

    Assert.Equal(["preview-hidden", "preview-visible"], related.Items.Select(item => item.Id));
    Assert.Equal("1+ related articles", related.CountLabel);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Label>(view), label => label.Text == hidden.Title);
    Assert.Contains(VisualTreeElements.Descendants<Label>(view), label => label.Text == "preview-visible");

    Find<Button>(view, "story-load-more").SendClicked();
    service.Completion.SetResult(new([Item("page-hidden") with { IsHidden = true }, Item("page-visible")], new(null, false, null)));
    await Assert.IsAssignableFrom<Task>(pending);

    Assert.Equal(["preview-hidden", "preview-visible", "page-hidden", "page-visible"], related.Items.Select(item => item.Id));
    Assert.Equal("2 related articles", related.CountLabel);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Label>(view), label => label.Text is "preview-hidden" or "page-hidden");
    Assert.Contains(VisualTreeElements.Descendants<Label>(view), label => label.Text == "page-visible");
  }

  [Fact]
  public async Task RendersPreviewImmediatelyAndRetainsItThroughDelayFailureAndRetry()
  {
    ConfigureResources();
    var related = new StoryRelatedArticles("story", "primary", [Item("peer-3")], new("opaque", true, null), UiLocalization.English);
    var primary = Item("primary") with { StoryId = "story", StoryArticles = related };
    var service = new Service(primary);
    var model = new NewsFeedsViewModel(service);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var view = new StoryRelatedArticlesView { PrimaryItem = primary, CanVote = true, CanRelate = true };
    Task? pending = null;
    view.LoadMoreRequested += (_, _) => pending = model.LoadMoreStoryArticlesAsync(primary, TestContext.Current.CancellationToken);
    var toggle = Find<Button>(view, "story-related-articles");
    var loadMore = Find<Button>(view, "story-load-more");
    Assert.Equal("1+ related articles", toggle.Text);
    toggle.SendClicked();
    Assert.True(related.IsExpanded);
    Assert.Contains(VisualTreeElements.Descendants<Label>(view), label => label.Text == "peer-3");
    Assert.Equal(0, service.StoryRequests);
    Assert.Equal(180, Assert.Single(VisualTreeElements.Descendants<Image>(view)).HeightRequest);

    loadMore.SendClicked();
    Assert.True(related.IsLoading);
    Assert.False(loadMore.IsEnabled);
    Assert.Contains(VisualTreeElements.Descendants<Label>(view), label => label.Text == "peer-3");
    service.Completion.SetException(new HttpRequestException("Offline"));
    await Assert.IsAssignableFrom<Task>(pending);
    Assert.True(loadMore.IsEnabled);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeCommonRetry), loadMore.Text);
    Assert.Contains(VisualTreeElements.Descendants<Label>(view), label => label.Text == "peer-3");

    service.Completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    loadMore.SendClicked();
    service.Completion.SetResult(new([Item("peer-2")], new(null, false, null)));
    await Assert.IsAssignableFrom<Task>(pending);
    Assert.Equal(["peer-3", "peer-2"], related.Items.Select(item => item.Id));
    Assert.Equal("2 related articles", toggle.Text);
    Assert.False(loadMore.IsVisible);
    Assert.Contains(VisualTreeElements.Descendants<Label>(view), label => label.Text == "peer-2");
  }

  [Fact]
  public void ArticleActionsForwardTheActualPeerWithoutReplacingItsPrimary()
  {
    ConfigureResources();
    var peer = Item("peer");
    var primary = Item("primary") with { StoryArticles = new("story", "primary", [peer], new(null, false, null), UiLocalization.English) };
    var view = new StoryRelatedArticlesView { PrimaryItem = primary, CanRelate = true };
    object? clicked = null;
    view.SaveRequested += (sender, _) => clicked = ((Button)sender!).CommandParameter;
    var save = Assert.Single(VisualTreeElements.Descendants<Button>(view), button => button.Text == peer.SaveActionLabel);
    save.SendClicked();
    Assert.Same(peer, clicked);
    Assert.Same(primary, view.PrimaryItem);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task PendingReadDisablesEveryDeliveryOfThatItemUntilTheRequestCompletes(bool success)
  {
    ConfigureResources();
    var peer = Item("first");
    var related = new StoryRelatedArticles("story", "primary", [peer, Item("other")], new(null, false, null), UiLocalization.English)
    { IsExpanded = true };
    var primary = Item("primary") with { StoryArticles = related };
    var held = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new Service(primary) { Write = held.Task };
    using var model = new NewsFeedsViewModel(service);
    var session = new ViewerSession();
    var binding = new NewsFeedsPageBinding(model, session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var view = new StoryRelatedArticlesView { PrimaryItem = primary, ReadCommand = binding.ReadCommand };
    Button ReadButton(string id) => Assert.Single(VisualTreeElements.Descendants<Button>(view),
        button => button.Command == binding.ReadCommand && button.CommandParameter is NewsFeedItem item && item.Id == id);
    var opening = model.OpenSourceAsync(peer, session, () => Task.FromResult(true));
    Assert.False(ReadButton("first").IsEnabled);
    Assert.True(ReadButton("other").IsEnabled);
    Assert.False(binding.ReadCommand.CanExecute(peer with { DeliveryId = "another" }));
    if (success) held.SetResult();
    else held.SetException(new HttpRequestException());
    await opening;
    Assert.True(ReadButton("first").IsEnabled);
    Assert.Equal(success, related.Items[0].IsRead);
    Assert.True(binding.ReadCommand.CanExecute(peer with { DeliveryId = "another" }));
    session.Current = SessionSnapshot.Anonymous;
    Assert.False(binding.ReadCommand.CanExecute(peer));
  }

  [Fact]
  public async Task InlineStoryReadsOnlyAfterForwardIntentAndKeepsTheUndoButtonInPlace()
  {
    ConfigureResources();
    var peer = Item("first") with { InlineHtml = "<p>Full article</p><ul><li>Peer details</li></ul>" };
    var related = new StoryRelatedArticles("story", "primary", [peer], new(null, false, null), UiLocalization.English);
    var primary = Item("primary") with { StoryArticles = related };
    using var model = new NewsFeedsViewModel(new Service(primary));
    var session = new ViewerSession();
    var binding = new NewsFeedsPageBinding(model, session);
    Assert.True(binding.CanReadInline);
    Assert.False(binding.InlineReading);
    Assert.False(string.IsNullOrEmpty(binding.InlineLabel));
    model.BeginReading(session);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    binding.InlineReading = true;
    var boundPrimary = Assert.Single(binding.Items);
    Assert.True(model.QueueInlineRead(boundPrimary));
    await model.FlushInlineReadsAsync();
    Assert.True(boundPrimary.IsRead);
    Assert.False(model.QueueInlineRead(peer));
    related.IsExpanded = true;
    var view = new StoryRelatedArticlesView { Reader = binding, PrimaryItem = primary, ReadCommand = binding.ReadCommand };
    var marker = Assert.Single(VisualTreeElements.Descendants<NewsArticleBody>(view));
    var html = Assert.IsType<NativeHtmlContentView>(marker.Content);
    Assert.Equal(peer.InlineHtml, html.Html);
    Assert.Equal(2, Assert.IsType<VerticalStackLayout>(html.Content).Children.Count);
    Assert.False(marker.Crossed(-5, 10, 400, true));
    Assert.False(marker.Crossed(15, -20, 400, true));
    Assert.False(marker.Crossed(-5, 20, 400, false));
    Assert.False(marker.Crossed(15, -20, 400, true));
    Assert.False(marker.Crossed(-5, 1, 400, true));
    Assert.False(marker.Crossed(15, -20, 400, true));
    Assert.False(marker.Crossed(-685, 700, 400, true));
    Assert.False(marker.Crossed(15, -700, 400, true));
    Assert.True(marker.Crossed(-5, 20, 400, true));
    var read = Assert.Single(VisualTreeElements.Descendants<Button>(view), b => b.Command == binding.ReadCommand);
    Assert.True(model.QueueInlineRead(peer));
    Assert.False(read.IsEnabled);
    await model.FlushInlineReadsAsync();
    Assert.Equal("Mark unread", read.Text);
    Assert.True(read.IsEnabled);
    read.SendClicked();
    Assert.Equal("Mark read", read.Text);
    Assert.False(model.QueueInlineRead(peer));
    Assert.Same(read, Assert.Single(VisualTreeElements.Descendants<Button>(view), b => b.Command == binding.ReadCommand));
  }

  private sealed class ViewerSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; set; } = new(new User("viewer", "viewer"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private static void ConfigureResources()
  {
    DispatcherProvider.SetCurrent(new ImmediateTimerDispatcherProvider(ImmediateTimerStart.StopAfterTick));
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    _ = new Application { Resources =
    {
      ["Headline"] = new Style(typeof(Label)), ["Body"] = new Style(typeof(Label)),
      ["Eyebrow"] = new Style(typeof(Label)), ["Metadata"] = new Style(typeof(Label)),
      ["UiLocaleVersion"] = new UiLocaleVersion(controller),
      ["UiLocalizedValue"] = new UiLocalizedValueConverter(new UiLocalization(controller)),
    } };
  }

  private static NewsFeedItem Item(string id) => new(id, id, "Source", "Summary", null, DateTimeOffset.UnixEpoch);
  private static T Find<T>(Element root, string id) where T : Element => Assert.Single(VisualTreeElements.Descendants<T>(root), element => element.AutomationId == id);

  private sealed class Service(NewsFeedItem primary) : INewsFeedService, IStoryRelatedArticlesService, IInlineReadService
  {
    public TaskCompletionSource<NewsFeedPage> Completion { get; set; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public Task Write { get; init; } = Task.CompletedTask;
    public Task<IReadOnlyList<string>> MarkReadAsync(IReadOnlyList<string> ids, SessionSnapshot viewer) => Task.FromResult(ids);
    public int StoryRequests { get; private set; }
    public Task<NewsFeedPage> GetStoryRelatedArticlesPageAsync(string storyId, string primaryItemId, string? after, CancellationToken cancellationToken = default)
    { StoryRequests++; return Completion.Task; }
    public Task<IReadOnlyList<NewsFeedItem>> GetNewsFeedItemsAsync(NewsFeedScope scope, CancellationToken cancellationToken = default) => Task.FromResult<IReadOnlyList<NewsFeedItem>>([primary]);
    public Task<IReadOnlyList<NewsFeedItem>> GetNewsFeedItemsAsync(NewsFeedScope scope, NewsFeedSourceType sourceFeedType, CancellationToken cancellationToken = default) => GetNewsFeedItemsAsync(scope, cancellationToken);
    public Task SetSourceFollowAsync(string sourceId, bool following, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SetTopicFollowAsync(string topicId, bool following, CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SetReadAsync(string itemId, bool read, CancellationToken cancellationToken = default) => Write;
  }
}
