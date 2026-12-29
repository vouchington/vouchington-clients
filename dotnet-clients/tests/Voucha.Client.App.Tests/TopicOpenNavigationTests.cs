using System.Net;
using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicTopicImageRenderingTests
{
  [Theory]
  [InlineData("posts")]
  [InlineData("reviews")]
  [InlineData("experiences")]
  [InlineData("../settings")]
  public async Task ClickingOpenUsesTheLoadedTopicOrItsNativeDestination(string section)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var app = new TopicApplication();
    var locale = InstallPageResources(app);
    foreach (var key in UiMessageKey.All)
      app.Resources[key.Value] = UiLocalization.English.Localize(key);
    var shell = app.Root;
    ((Microsoft.Maui.IApplication)app).CreateWindow(null);
    Assert.Same(shell, Shell.Current);
    var session = new AnonymousSessionStore();
    var topic = TopicWithPlacement("loaded-id", "Test", null) with { Slug = "visible", DefaultSubpage = section };
    var service = Service([topic]);
    using var model = new TopicsViewModel(service);
    var config = new AppConfig(new Uri("https://api.test"));
    using var handler = new TopicPostsHandler();
    using var http = new HttpClient(handler) { BaseAddress = config.ApiBaseUrl };
    var api = new VouchaApiClient(http);
    using var posts = new PostsListViewModel(new ApiPostsService(api));
    using var provider = new ServiceCollection()
        .AddSingleton<PostsPage>(new AppearingPostsPage(posts, session, Recovery(locale)))
        .AddSingleton(DispatchProxy.Create<IProductSurfaceAnalytics, PublicEntityProvenanceRenderingTests.UnusedService>())
        .BuildServiceProvider();
    var page = new TopicsPage(model, session, null!, service, null!, api,
        Recovery(locale), provider, UiLocalization.English, locale, config);
    var navigation = new NavigationPage(page);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var collection = VisualTreeElements.Descendants<CollectionView>(page).Single();
    var template = Assert.IsType<Border>(collection.ItemTemplate.CreateContent());
    template.BindingContext = Assert.Single(Assert.IsType<TopicsPageBinding>(page.BindingContext).Items);
    var open = VisualTreeElements.Descendants<Button>(template).Single(button => button.AutomationId == "topic-open");
    open.SendClicked();

    var stack = navigation.Navigation.NavigationStack;
    if (section == "experiences")
    {
      Assert.Equal("/topic/visible/experiences", shell.LastOpenedPath);
      Assert.Same(page, Assert.Single(stack));
      return;
    }
    Assert.Null(shell.LastOpenedPath);
    var destination = Assert.Single(stack.Skip(1));
    if (section == "../settings")
    {
      var detail = Assert.IsType<TopicDetailPage>(destination);
      using var detailModel = Assert.IsType<TopicDetailViewModel>(detail.BindingContext);
      var requests = ((TopicServiceProxy)service).RequestedTopicIds;
      Assert.Empty(requests);
      void InvokeLifecycle(string method) =>
          typeof(TopicDetailPage).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic, Type.EmptyTypes)!
              .Invoke(detail, null);
      InvokeLifecycle("OnAppearing");
      try
      {
        Assert.Equal(topic.Id, Assert.Single(requests));
      }
      finally
      {
        InvokeLifecycle("OnDisappearing");
      }
      return;
    }
    var scoped = Assert.IsType<AppearingPostsPage>(destination);
    Assert.False(scoped.FindByName<Button>("FeedButton").IsVisible);
    scoped.Appear();
    var request = await handler.Request.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
    Assert.Equal("/api/v1/posts", request.AbsolutePath);
    var query = System.Web.HttpUtility.ParseQueryString(request.Query);
    Assert.Equal(section == "posts" ? topic.Id : null, query["topics"]);
    Assert.Equal(section == "reviews" ? topic.Id : null, query["review_topic"]);
    Assert.Equal(section == "reviews" ? "review" : null, query["post_types"]);
    Assert.Equal("new", query["sort"]);
  }

  private sealed class AppearingPostsPage(
      PostsListViewModel model,
      ISessionStore session,
      EmailVerificationRecoveryCoordinator recovery) : PostsPage(model, session, null!, recovery)
  {
    public void Appear() => OnAppearing();
  }

  private sealed class TopicApplication : Application, IDisposable
  {
    public AppShell Root { get; } = new();
    protected override Window CreateWindow(Microsoft.Maui.IActivationState? activationState) => new(Root);

    public void Dispose()
    {
      foreach (var window in Windows) window.Page = null;
    }
  }

  private sealed class TopicPostsHandler : HttpMessageHandler
  {
    public TaskCompletionSource<Uri> Request { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Request.TrySetResult(request.RequestUri!);
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent("""{"results":[],"posts":{},"users":{},"communities":{},"page_info":{"has_next_page":false}}"""),
      });
    }
  }
}
