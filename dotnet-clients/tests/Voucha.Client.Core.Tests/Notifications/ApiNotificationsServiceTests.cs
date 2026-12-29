using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Notifications;

public sealed class ApiNotificationsServiceTests
{
  [Fact]
  public async Task OnlyReceivedApplicationsOpenTheReviewQueueAfterMarkRead()
  {
    using var handler = new RecordingHandler([
        new RecordedResponse(ApiFixtureLoader.LoadResponse("swift.notifications.default")),
        new RecordedResponse("{}"),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var inbox = new NotificationsViewModel(new ApiNotificationsService(new VouchaApiClient(http)));
    var token = TestContext.Current.CancellationToken;
    await inbox.LoadAsync(token);
    var notice = Assert.Single(inbox.Items, row => row.Kind == "community_application_received");
    Assert.Equal("New application to join Test Community", notice.LocalizedTitle);
    Assert.Equal("Review the applications for Test Community.", notice.LocalizedBody);
    Assert.Equal("/communities/test-community", Assert.Single(inbox.Items,
        row => row.Kind == "community_application_approved").TargetPath);
    Assert.Equal("/communities/test-community/applications", await inbox.ActivateAsync(notice, token));
    Assert.Equal(HttpMethod.Patch, handler.Method);
    Assert.Equal("/api/v1/my/notifications/" + notice.Id, handler.PathAndQuery);
  }

  [Fact]
  public void ConstructorRejectsNullClient()
  {
    Assert.Throws<ArgumentNullException>(() => new ApiNotificationsService(null!));
  }

  [Fact]
  public async Task FetchAsyncDelegatesToNotificationsClient()
  {
    var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("swift.notifications.default"));
    var service = new ApiNotificationsService(
        new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));

    var response = await service.FetchAsync(
        new FetchNotificationsRequest("cursor-1", 7),
        TestContext.Current.CancellationToken);

    Assert.Equal("n1", response.Results[0].Id);
    Assert.Equal("/api/v1/my/notifications?after=cursor-1&limit=7", handler.PathAndQuery);
  }

  [Fact]
  public async Task MarkReadAsyncDelegatesToNotificationsClient()
  {
    var handler = new RecordingHandler("{}");
    var service = new ApiNotificationsService(
        new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));

    await service.MarkReadAsync("notification-1", TestContext.Current.CancellationToken);

    Assert.Equal(HttpMethod.Patch, handler.Method);
    Assert.Equal("/api/v1/my/notifications/notification-1", handler.PathAndQuery);
  }

  [Fact]
  public async Task FetchRedirectTargetAsyncDelegatesToNotificationsClient()
  {
    var handler = new RecordingHandler("""{"target_url":"/rss-feed-items/item-1"}""");
    var service = new ApiNotificationsService(
        new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));

    var response = await service.FetchRedirectTargetAsync("notification 1", TestContext.Current.CancellationToken);

    Assert.Equal("/rss-feed-items/item-1", response.TargetUrl);
    Assert.Equal(HttpMethod.Get, handler.Method);
    Assert.Equal("/api/v1/my/notifications/notification%201/redirect-target", handler.PathAndQuery);
  }

  [Fact]
  public async Task MarkAllReadAsyncDelegatesToNotificationsClient()
  {
    var handler = new RecordingHandler("{}");
    var service = new ApiNotificationsService(
        new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));

    await service.MarkAllReadAsync(TestContext.Current.CancellationToken);

    Assert.Equal(HttpMethod.Post, handler.Method);
    Assert.Equal("/api/v1/my/notifications/read-all", handler.PathAndQuery);
  }

  [Theory]
  [InlineData("\"household-1\"", "household-1")]
  [InlineData("null", null)]
  public void NotificationDecodesHouseholdId(string jsonValue, string? expected)
  {
    var json = $$"""
        {"id":"n1","entity_type":null,"title":null,"body":null,"created_at":null,"read_at":null,
         "target_path":null,"post_id":null,"rss_feed_item_id":null,"conversation_id":null,
         "household_id":{{jsonValue}}}
        """;

    var notification = JsonSerializer.Deserialize<Notification>(json)!;
    var same = JsonSerializer.Deserialize<Notification>(json)!;

    Assert.Equal(expected, notification.HouseholdId);
    Assert.Equal(notification, same);
    Assert.Equal(notification.GetHashCode(), same.GetHashCode());
    Assert.Contains($"HouseholdId = {expected}", notification.ToString(), StringComparison.Ordinal);
  }
}
