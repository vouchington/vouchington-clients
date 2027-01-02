using System.Net;
using System.Threading.Channels;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class NotificationBadgeTests
{
  [Fact]
  public async Task InboxShowsCappedCountUntilNewerObservation()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var version = new UiLocaleVersion(controller);
    var localization = InstallResources(controller, version);
    using var http = new HttpClient(new UnreadHandler()) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new NotificationsViewModel(new ApiNotificationsService(client), localization, controller);
    var page = new NotificationsPage(model, new AppShell(), client, new Core.Tests.Support.ConfirmationSessionStore(),
        NullLogger<NotificationsPage>.Instance);
    using var stop = CancellationTokenSource.CreateLinkedTokenSource(TestContext.Current.CancellationToken);
    var ticks = 0;
    await model.PollUnreadAsync(stop.Token, (duration, token) =>
    {
      Assert.Equal(TimeSpan.FromSeconds(47), duration);
      ticks++;
      if (ticks == 1)
      {
        var badge = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.Text == "12,345+");
        controller.ApplySavedLocale("es");
        Assert.Equal("12.345+", badge.Text);
      }
      Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == (ticks < 3 ? "12.345+" : "8"));
      if (ticks == 3) stop.Cancel();
      return Task.CompletedTask;
    });
    Assert.Equal(3, ticks);
  }

  [Fact]
  public async Task EachAppearanceStartsOneUnreadRequestAndLeavingCancelsIt()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var version = new UiLocaleVersion(controller);
    var localization = InstallResources(controller, version);
    using var handler = new HeldUnreadHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new NotificationsViewModel(new ApiNotificationsService(client), localization, controller);
    var page = new LifecyclePage(model, client);
    var token = TestContext.Current.CancellationToken;
    for (var visit = 1; visit <= 2; visit++)
    {
      page.Appear();
      var stopped = await handler.Started.Reader.ReadAsync(token).AsTask().WaitAsync(TimeSpan.FromSeconds(5), token);
      Assert.False(stopped.IsCompleted);
      Assert.Equal(visit, handler.Requests);
      page.Disappear();
      await stopped.WaitAsync(TimeSpan.FromSeconds(5), token);
      Assert.Equal(visit, handler.Requests);
    }
  }

  [Theory]
  [InlineData("user_warning", "c1", "You received a warning from Builders")]
  [InlineData("user_warning", "hidden", "You received a warning")]
  [InlineData("community_ban", "c1", "You have been banned from Builders")]
  [InlineData("community_ban", "hidden", "You have been banned from a community")]
  public async Task InboxNamesOnlyTheVisibleCommunity(string kind, string community, string title)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var version = new UiLocaleVersion(controller);
    var localization = InstallResources(controller, version);
    var response = $$$"""
        {
          "results":[{"id":"n"}],"page_info":{"has_next_page":false},
          "notifications":{"n":{"id":"n","kind":"{{{kind}}}","community_id":"{{{community}}}"}},
          "communities":{"c1":{"id":"c1","slug":"builders","name":"Builders"}}
        }
        """;
    using var http = new HttpClient(new RecordingHandler(response)) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    using var model = new NotificationsViewModel(new ApiNotificationsService(client), localization, controller);
    var inbox = new LifecyclePage(model, client);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var list = Assert.Single(VisualTreeElements.Descendants<CollectionView>(inbox));
    var card = Assert.IsType<Border>(list.ItemTemplate.CreateContent());
    card.BindingContext = Assert.Single(list.ItemsSource.Cast<NotificationRow>());
    Assert.Contains(VisualTreeElements.Descendants<Label>(card), label => label.IsVisible && label.Text == title);
  }

  private static UiLocalization InstallResources(UiLocaleController controller, UiLocaleVersion version)
  {
    var localization = new UiLocalization(controller);
    _ = new Application
    {
      Resources =
      {
        ["Eyebrow"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
        ["AccentColor"] = Microsoft.Maui.Graphics.Colors.Blue,
        ["Body"] = new Style(typeof(Label)),
        ["Headline"] = new Style(typeof(Label)),
        ["UiLocaleVersion"] = version,
        ["UiLocalizedValue"] = new UiLocalizedValueConverter(localization),
      },
    };
    return localization;
  }

  private sealed class LifecyclePage(NotificationsViewModel model, VouchaApiClient client)
      : NotificationsPage(model, new AppShell(), client, new Core.Tests.Support.ConfirmationSessionStore(),
          NullLogger<NotificationsPage>.Instance)
  {
    public void Appear() => OnAppearing();
    public void Disappear() => OnDisappearing();
  }

  private sealed class HeldUnreadHandler : HttpMessageHandler
  {
    private int requests;
    public int Requests => Volatile.Read(ref requests);
    public Channel<Task> Started { get; } = Channel.CreateUnbounded<Task>();

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.RequestUri?.AbsolutePath == "/api/v1/my/notifications")
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent("""{"results":[],"page_info":{"has_next_page":false},"notifications":{}}"""),
        };

      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/my/notifications/unread", request.RequestUri?.PathAndQuery);
      Interlocked.Increment(ref requests);
      var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      using var registration = cancellationToken.Register(() => stopped.TrySetResult());
      Started.Writer.TryWrite(stopped.Task);
      await stopped.Task;
      throw new OperationCanceledException(cancellationToken);
    }
  }

  private sealed class UnreadHandler : HttpMessageHandler
  {
    private readonly Queue<string> replies = new([
        """{"unread_count":12345,"unread_count_capped":true,"unread_count_observed_at_us":1800000000000002,"poll_interval_seconds":47}""",
        """{"unread_count":12,"unread_count_capped":false,"unread_count_observed_at_us":1800000000000001,"poll_interval_seconds":47}""",
        """{"unread_count":8,"unread_count_capped":false,"unread_count_observed_at_us":1800000000000003,"poll_interval_seconds":47}""",
    ]);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/my/notifications/unread", request.RequestUri?.PathAndQuery);
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(replies.Dequeue()) });
    }
  }
}
