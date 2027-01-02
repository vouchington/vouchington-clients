using System.Reflection;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Lists;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Search;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task OmnisearchRendersTheWordLimitFromTheServer()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var handler = new ResponseHandler(["""{"code":"NAME_SEARCH_TOO_LONG","limit":3}"""],
        System.Net.HttpStatusCode.UnprocessableEntity);
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });
    using var model = new OmnisearchViewModel(client) { Query = "one two three four" };
    var page = new OmnisearchPage(model, DispatchProxy.Create<ITurnstileTokenProvider, UnusedService>(),
        Recovery(locale), null);

    await model.SearchAsync(TestContext.Current.CancellationToken);

    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Use 3 words or fewer.");
  }

  [Fact]
  public async Task OmnisearchReportsOnlyChangesOfGroup()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var routes = new OmnisearchWebSearchRouteContextStore();
    using var model = new OmnisearchViewModel(Client(Fixture("native.search.combined")), routes);
    var signals = new CapturedFilters();
    var page = new OmnisearchPage(model, DispatchProxy.Create<ITurnstileTokenProvider, UnusedService>(),
        Recovery(locale), null, analytics: signals);
    var buttons = VisualTreeElements.Descendants<Button>(page)
        .Where(button => button.CommandParameter is CombinedSearchGroup)
        .ToDictionary(button => (CombinedSearchGroup)button.CommandParameter);
    Assert.Empty(signals.Filters);
    buttons[CombinedSearchGroup.Sources].SendClicked();
    buttons[CombinedSearchGroup.Sources].SendClicked();
    Assert.Single(signals.Filters);
    Assert.Equal(CommandTab.Sources, model.SelectedTab);
    buttons[CombinedSearchGroup.Lists].SendClicked();
    Assert.Equal(2, signals.Filters.Count);
    Assert.Equal(CommandTab.Lists, model.SelectedTab);
    var all = page.FindByName<Button>("SearchAll");
    var domains = page.FindByName<Button>("SearchDomains");
    all.SendClicked();
    Assert.Equal(CommandTab.All, model.SelectedTab);
    routes.Set(new(OmnisearchWebSearchSurface.Domains));
    await model.LoadRouteContextAsync(TestContext.Current.CancellationToken);
    domains.SendClicked();
    Assert.Equal(3, signals.Filters.Count);
    all.SendClicked();
    domains.SendClicked();
    Assert.Equal(CommandTab.Domains, model.SelectedTab);
    Assert.Equal(5, signals.Filters.Count);
    routes.Set(new(OmnisearchWebSearchSurface.Urls));
    await model.LoadRouteContextAsync(TestContext.Current.CancellationToken);
    all.SendClicked();
    Assert.Equal(6, signals.Filters.Count);
  }

  [Fact]
  public void WebSearchButtonAndContinuationDisplayBothPages()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var client = Client(
        """{"results":[{"url":{"id":"a","url":"https://example.test/a"}}],"page_info":{"has_next_page":true,"end_cursor":"more"}}""",
        """{"results":[{"url":{"id":"b","url":"https://example.test/b"}}],"page_info":{"has_next_page":false}}""");
    using var model = new OmnisearchViewModel(client) { Query = "test" };
    var page = new OmnisearchPage(model, DispatchProxy.Create<ITurnstileTokenProvider, UnusedService>(), Recovery(locale), null);
    var buttons = VisualTreeElements.Descendants<Button>(page).ToList();
    var more = Assert.Single(buttons, button => button.AutomationId == "web-page");
    Assert.False(more.IsVisible);
    Assert.Single(buttons, button => button.AutomationId == "search-web").SendClicked();
    Assert.True(more.IsVisible);
    Assert.Equal("Load more", more.Text);
    more.SendClicked();
    Assert.False(more.IsVisible);
    Assert.Equal(["https://example.test/a", "https://example.test/b"], Assert.Single(model.Groups).Rows.Select(row => row.Title));
  }

  [Fact]
  public async Task OmnisearchRendersOnlyAvailableGroupsAndOpensTheirNativePaths()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var viewer = new MutableNavigationViewerProvider();
    using var model = new OmnisearchViewModel(Client(Fixture("native.search.combined")), viewerProvider: viewer)
    {
      Query = "typed",
    };
    var paths = new List<string>();
    var page = new OmnisearchPage(model, DispatchProxy.Create<ITurnstileTokenProvider, UnusedService>(),
        Recovery(locale), null, openNativePath: path =>
        {
          paths.Add(path.Value);
          return Task.CompletedTask;
        });
    var buttons = VisualTreeElements.Descendants<Button>(page)
        .Where(button => button.CommandParameter is CombinedSearchGroup)
        .ToDictionary(button => (CombinedSearchGroup)button.CommandParameter);
    Assert.False(buttons[CombinedSearchGroup.People].IsVisible);
    Assert.True(buttons[CombinedSearchGroup.Sources].IsVisible);
    Assert.True(buttons[CombinedSearchGroup.Lists].IsVisible);

    viewer.SetViewer(new NavigationViewer(true, []));
    Assert.True(buttons[CombinedSearchGroup.People].IsVisible);
    await model.SearchAsync(TestContext.Current.CancellationToken);
    var collection = Assert.Single(VisualTreeElements.Descendants<CollectionView>(page),
        view => ReferenceEquals(view.ItemsSource, model.Groups));
    foreach (var group in model.Groups)
    {
      var content = Assert.IsType<VerticalStackLayout>(collection.ItemTemplate.CreateContent());
      content.BindingContext = group;
      Assert.Single(VisualTreeElements.Descendants<Button>(content)).SendClicked();
    }
    Assert.Equal(["/user/typed_ada", "/source/typed-news", "/list/70000000-0000-7000-8000-000000001102"], paths);
  }

  [Fact]
  public async Task PublicListSearchDetailShowsItemsWithoutOwnerControls()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    var list = JsonNode.Parse(Fixture("native.lists.default"))!["lists"]!["list-1"]!.DeepClone();
    list["visibility"] = "public";
    var client = Client(new JsonObject { ["list"] = list }.ToJsonString(), Fixture("native.list-items.default"));
    using var model = new ListsViewModel(client, publicListId: "list-1");
    var page = new ListsPage(model, new AnonymousSessionStore());

    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Reading Queue");
    var binding = Assert.IsType<ListsPageBinding>(page.BindingContext);
    Assert.False(binding.CanSaveSelectedList);
    Assert.False(binding.ShowsLibrary);
    Assert.Contains(VisualTreeElements.Descendants<CollectionView>(page),
        collection => collection.IsVisible && ReferenceEquals(collection.ItemsSource, model.Items));
  }
}
