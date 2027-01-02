using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  private const string LibraryPage = """
      {"results":[{"id":"list-1"}],"lists":{"list-1":{"id":"list-1","visibility":"public","owner_user_id":"other","name":"Reading"}},
       "unavailable_list_ids":[],"page_info":{"has_next_page":false}}
      """;

  [Fact]
  public async Task LibraryCompletionKeepsTheFocusedReadingMode()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var handler = new HeldLibrary();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new ListsViewModel(new VouchaApiClient(http));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    var loading = page.LoadFollowsAsync(session.Current);
    Assert.False(loading.IsCompleted);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    var toggle = Assert.Single(controls.Children.OfType<Button>());
    ((IButtonController)toggle).SendClicked();
    var mode = Assert.Single(VisualTreeElements.Descendants<CheckBox>(controls));
    ((IView)mode).IsFocused = true;
    mode.IsChecked = true;
    handler.Release.SetResult();
    await loading.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
    Assert.Same(toggle, controls.Children[0]);
    Assert.Same(mode, Assert.Single(VisualTreeElements.Descendants<CheckBox>(controls)));
    Assert.True(mode.IsFocused);
    Assert.True(mode.IsChecked);
  }

  private sealed class HeldLibrary : HttpMessageHandler
  {
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri!.AbsolutePath == "/api/v1/content-limits")
        return new HttpResponseMessage { Content = new StringContent("{}") };
      if (request.RequestUri.AbsolutePath == "/api/v1/lists/feed")
        return new HttpResponseMessage { Content = new StringContent(Fixture("native.followed-list-feed.default")) };
      await Release.Task.WaitAsync(TimeSpan.FromSeconds(10), cancellationToken);
      return new HttpResponseMessage { Content = new StringContent(LibraryPage) };
    }
  }

  [Fact]
  public async Task LoadedPostBylineTracksLanguageWithoutReloadingTheFeed()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var copy = UiCopy.PushLocalization(new UiLocalization(locale));
    using var version = new UiLocaleVersion(locale);
    Application.Current!.Resources["UiLocaleVersion"] = version;
    foreach (var key in UiMessageKey.All) Application.Current.Resources[key.Value] = UiLocalization.English.Localize(key);
    const string feed = """
        {"results":[{"id":"entry"}],"list_items":{
          "entry":{"id":"entry","item_type":"post","entity_id":"p","list_id":"list-1","list_name":"Reading","path":"/review/p"}},
        "posts":{"p":{"id":"p","title":"Travel","post_type":"review","created_by":{"id":"a","username":"Alex"}}},
        "rss_feed_items":{},"page_info":{"has_next_page":false}}
        """;
    using var model = new ListsViewModel(Client(LibraryPage, "{}", feed));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    ((IButtonController)Assert.Single(controls.Children.OfType<Button>())).SendClicked();
    string Byline() => Assert.Single(VisualTreeElements.Descendants<Label>(controls),
        label => label.Text?.Contains("Alex", StringComparison.Ordinal) == true).Text;
    Assert.Equal("Review by Alex", Byline());
    locale.ApplySavedLocale("fr");
    Assert.Equal("Avis par Alex", Byline());
  }

  [Fact]
  public async Task ArticleCardShowsVotesAndMyChoiceWithoutABookmarkSidecar()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    const string feed = """
        {"results":[{"id":"entry"}],"list_items":{
          "entry":{"id":"entry","item_type":"rss_feed_item","entity_id":"a","list_id":"list-1","list_name":"Reading","path":"/news?rss_item=a"}},
        "posts":{},"rss_feed_items":{"a":{"id":"a","data":{"title":"Article"}}},
        "rss_feed_item_elections":{"a":{"id":"a","votes_count_up":18,"votes_count_down":4}},
        "election_votes":{"a":{"entity_id":"a","choice":"like"}},"page_info":{"has_next_page":false}}
        """;
    using var model = new ListsViewModel(Client(LibraryPage, "{}", feed));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    ((IButtonController)Assert.Single(controls.Children.OfType<Button>())).SendClicked();
    Assert.Contains(controls.Children.OfType<Button>(), button => button.Text == "Article");
    var fields = VisualTreeElements.Descendants<Label>(controls).Select(label => label.Text).ToList();
    Assert.Contains("18", fields);
    Assert.Contains("4", fields);
    Assert.Contains(UiCopy.Localize(UiMessageKey.ExtractedVotesSemanticVoteLike), fields);
  }

  [Fact]
  public async Task FeedDisclosureSeparatesAttributionOpenAndMarkUnreadAndClearsAfterRemoval()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var model = new ListsViewModel(Client(LibraryPage, "{}", Fixture("native.followed-list-feed.default"), "{}", "{}"));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    Button Find(string name) => Assert.Single(controls.Children.OfType<Button>(), button => button.Text == name);
    var disclosure = UiCopy.Localize(UiMessageKey.NativeDotnetNewsFeedsYourFeed);
    var grid = page.FindByName<Grid>("ListsLayout");
    var library = page.FindByName<Grid>("LibraryControls");
    var toggle = Find(disclosure);
    Assert.True(library.IsVisible);
    Assert.Single(controls.Children);
    ((IView)toggle).IsFocused = true;
    ((IButtonController)toggle).SendClicked();
    Assert.True(toggle.IsFocused);
    Assert.False(library.IsVisible);
    Assert.True(grid.RowDefinitions[0].Height.IsStar);
    Assert.Same(toggle, Find(disclosure));
    Assert.True(Find("Reading").IsEnabled);
    Assert.True(Find("Saved article").IsEnabled);
    var article = Assert.Single(controls.Children.OfType<NativeHtmlContentView>());
    Assert.Equal("A short snippet", article.Fallback);
    Assert.Equal(3, article.MaxLines);
    var mode = Assert.Single(VisualTreeElements.Descendants<CheckBox>(controls));
    ((IView)mode).IsFocused = true;
    mode.IsChecked = true;
    Assert.True(mode.IsFocused);
    Assert.Same(mode, Assert.Single(VisualTreeElements.Descendants<CheckBox>(controls)));
    Assert.Equal(-1, Assert.Single(controls.Children.OfType<NativeHtmlContentView>()).MaxLines);
    Assert.Equal("✓", Assert.Single(controls.Children.OfType<Label>()).Text);
    var unread = UiCopy.Localize(UiMessageKey.SharedReadBookmarkMarkUnread);
    ((IButtonController)Find(unread)).SendClicked();
    Assert.DoesNotContain(controls.Children.OfType<Button>(), button => button.Text == unread);
    Assert.Same(Find("Saved article"), page.PendingFeedFocus);
    ((IButtonController)Find(disclosure)).SendClicked();
    Assert.Single(controls.Children);
    Assert.True(library.IsVisible);
    Assert.True(grid.RowDefinitions[1].Height.IsStar);
    Assert.Same(toggle, Find(disclosure));
    ((IButtonController)Find(disclosure)).SendClicked();
    Assert.True(Find("Saved article").IsEnabled);
    await page.ChangeAsync("list-1", false);
    Assert.Single(controls.Children);
    session.SetCurrentWithoutNotification(SessionSnapshot.Anonymous);
    await page.LoadFollowsAsync(session.Current);
    Assert.Empty(controls.Children);
  }

  [Theory]
  [InlineData(false, "1,000")]
  [InlineData(true, "1K+ comments")]
  public async Task PostCardShowsHydratedCommentsVotesAndMyChoiceWithoutShowingHiddenTitles(bool capped, string expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var feed = $$$$"""
        {"results":[{"id":"entry"},{"id":"hidden"}],"list_items":{
          "entry":{"id":"entry","item_type":"post","entity_id":"p","list_id":"list-1","list_name":"Reading","path":"/review/p"},
          "hidden":{"id":"hidden","item_type":"post","entity_id":"q","list_id":"list-1","list_name":"Reading","path":"/review/q"}},
        "posts":{"p":{"id":"p","title":"Travel","post_type":"review"},"q":{"id":"q","title":"Do not show","post_type":"review"}},
        "bookmarks":{"q":{"hide":true}},"rss_feed_items":{},"posts_metrics":{"p":{"count":{"descendants":1000},
        "count_capped":{"children":false,"descendants":{{{{(capped ? "true" : "false")}}}}},
        "bookmarks_capped":{"follow":false,"save":false}}},
        "post_elections":{"p":{"id":"p","votes_count_up":21,"votes_count_down":3}},
        "election_votes":{"p":{"entity_id":"p","choice":"like"}},"page_info":{"has_next_page":false}}
        """;
    using var model = new ListsViewModel(Client(LibraryPage, "{}", feed));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    ((IButtonController)Assert.Single(controls.Children.OfType<Button>())).SendClicked();
    Assert.Contains(controls.Children.OfType<Button>(), button => button.Text == "Travel");
    Assert.DoesNotContain(controls.Children.OfType<Button>(), button => button.Text == "Do not show");
    var fields = VisualTreeElements.Descendants<Label>(controls).Select(label => label.Text).ToList();
    Assert.Contains(expected, fields);
    Assert.Equal(!capped, fields.Contains(UiCopy.Localize(UiMessageKey.NativeSwiftCommentThreadComments)));
    Assert.Contains("21", fields);
    Assert.Contains("3", fields);
    Assert.Contains(UiCopy.Localize(UiMessageKey.ExtractedVotesSemanticVoteLike), fields);
  }

  [Fact]
  public async Task LoadMoreAppendsTheNextArticleWithoutReplacingReadingControls()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var first = Fixture("native.followed-list-feed.default")
        .Replace("\"end_cursor\": null", "\"end_cursor\": \"more\"", StringComparison.Ordinal)
        .Replace("\"has_next_page\": false", "\"has_next_page\": true", StringComparison.Ordinal);
    const string next = """
        {"results":[{"id":"next"}],"list_items":{
          "next":{"id":"next","item_type":"rss_feed_item","entity_id":"b","list_id":"list-1","list_name":"Reading","path":"/news?rss_item=b"}},
        "posts":{},"rss_feed_items":{"b":{"id":"b","data":{"title":"Next article"}}},"page_info":{"has_next_page":false}}
        """;
    using var model = new ListsViewModel(Client(LibraryPage, "{}", first, next));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    var toggle = Assert.Single(controls.Children.OfType<Button>());
    ((IButtonController)toggle).SendClicked();
    var mode = Assert.Single(VisualTreeElements.Descendants<CheckBox>(controls));
    mode.IsChecked = true;
    var more = Assert.Single(controls.Children.OfType<Button>(), button => button.Text == UiCopy.Localize(UiMessageKey.NativeSwiftCommonLoadMore));
    ((IButtonController)more).SendClicked();
    Assert.Same(toggle, controls.Children[0]);
    Assert.Same(mode, Assert.Single(VisualTreeElements.Descendants<CheckBox>(controls)));
    Assert.True(mode.IsChecked);
    Assert.DoesNotContain(more, controls.Children);
    var titles = controls.Children.OfType<Button>().Select(button => button.Text).ToList();
    Assert.Contains("Saved article", titles);
    Assert.Equal("Next article", titles.Last());
    Assert.Equal("Next article", page.PendingFeedFocus?.Text);
  }

  [Fact]
  public async Task MalformedPageShowsRetryAndTerminalEmptyDoesNotShowLoadMore()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var copy = UiCopy.PushLocalization(UiLocalization.English);
    foreach (var key in UiMessageKey.All) Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    using var model = new ListsViewModel(Client(LibraryPage, "{}", "{}",
        """{"results":[],"list_items":{},"posts":{},"rss_feed_items":{},"bookmarks":{},"page_info":{"has_next_page":false}}"""));
    var session = new MutableStaffSessionStore();
    var page = new ListsPage(model, session);
    await page.LoadFollowsAsync(session.Current);
    var controls = page.FindByName<VerticalStackLayout>("FollowedFeedControls");
    ((IButtonController)Assert.Single(controls.Children.OfType<Button>())).SendClicked();
    var retry = Assert.Single(controls.Children.OfType<Button>(), button => button.Text == UiCopy.Localize(UiMessageKey.NativeCommonRetry));
    ((IButtonController)retry).SendClicked();
    Assert.Single(controls.Children.OfType<Button>());
    Assert.Equal(UiCopy.Localize(UiMessageKey.NativeDotnetListsEmptyItems), Assert.Single(controls.Children.OfType<Label>()).Text);
  }
}
