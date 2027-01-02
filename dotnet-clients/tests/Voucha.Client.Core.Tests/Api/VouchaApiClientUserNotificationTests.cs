using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed partial class VouchaApiClientTests
{
  [Fact]
  public async Task UnreadCountUsesMicrosecondsAndToleratesAnEmptyMutationReceipt()
  {
    const string body = """
        {"unread_count":99,"unread_count_capped":true,"unread_count_observed_at_us":1800000000000001,
         "poll_interval_seconds":35}
        """;
    var handler = new RecordingHandler(body);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new Voucha.Client.Core.Notifications.ApiNotificationsService(new VouchaApiClient(http));
    var token = TestContext.Current.CancellationToken;
    var expected = new NotificationCount(99, true, 1800000000000001, 35);
    Assert.Equal(expected, await service.FetchUnreadAsync(token));
    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/notifications/unread");
    Assert.Equal(expected, await service.MarkReadAsync("n", token));
    Assert.Equal(expected, await service.MarkAllReadAsync(token));
    using var empty = new HttpClient(new RecordingHandler("")) { BaseAddress = http.BaseAddress };
    Assert.Null(await new VouchaApiClient(empty).MarkAllNotificationsReadAsync(token));
  }

  [Fact]
  public async Task FetchNotificationsAsyncUsesSharedFixture()
  {
    var (client, handler) = CreateClient("swift.notifications.default");

    var response = await client.FetchNotificationsAsync(TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/notifications?limit=20");
    Assert.Equal("n1", response.Results[0].Id);
    Assert.Equal("post", response.Notifications["n1"].EntityType);
    Assert.Equal("/discussion/fixture-post", response.Notifications["n1"].TargetPath);
    Assert.Equal("p1", response.Notifications["n1"].PostId);
    Assert.Null(response.Results[0].ReadAt);
    Assert.Null(response.Notifications["n1"].ReadAt);
    Assert.Equal("Test Community", response.Communities?["community-1"].Name);
  }

  [Fact]
  public async Task FetchNotificationsAsyncForwardsCursorAndLimit()
  {
    var (client, handler) = CreateClient("swift.notifications.default");

    await client.FetchNotificationsAsync(
        new FetchNotificationsRequest("cursor-1", 7),
        TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/notifications?after=cursor-1&limit=7");
  }

  [Fact]
  public async Task MarkNotificationReadAsyncUsesPatchEndpoint()
  {
    var handler = new RecordingHandler("{}");
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });

    await client.MarkNotificationReadAsync("notification 1", TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Patch, "/api/v1/my/notifications/notification%201");
  }

  [Fact]
  public async Task FetchNotificationRedirectTargetAsyncUsesRedirectTargetEndpoint()
  {
    var handler = new RecordingHandler("""{"target_url":"/rss-feed-items/item-1"}""");
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });

    var response = await client.FetchNotificationRedirectTargetAsync(
        "notification 1",
        TestContext.Current.CancellationToken);

    Assert.Equal("/rss-feed-items/item-1", response.TargetUrl);
    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/notifications/notification%201/redirect-target");
  }

  [Fact]
  public async Task MarkAllNotificationsReadAsyncUsesReadAllEndpoint()
  {
    var handler = new RecordingHandler("{}");
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });

    await client.MarkAllNotificationsReadAsync(TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Post, "/api/v1/my/notifications/read-all");
  }

  [Fact]
  public async Task FetchUserFollowingAsyncUsesSharedFixture()
  {
    var (client, handler) = CreateClient("swift.users.following.default");

    var response = await client.FetchUserFollowingAsync(
        new FetchUserFollowingRequest("user-abc"),
        TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/users/user-abc/users/following?limit=100");
    Assert.Equal("friend", response.Results[0].Username);
  }

  [Fact]
  public async Task FetchUserAsyncCanIncludeBioAndProfileMetrics()
  {
    var (client, handler) = CreateClient("native.users.profile.default");

    var response = await client.FetchUserAsync(
        "alice",
        includeBio: true,
        cancellationToken: TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/users/alice?include_bio=1");
    Assert.Equal("00000000-0000-7000-8000-000000000201", response.User.ProfileImageId);
    Assert.Null(response.User.DisplayAccount);
    Assert.Equal(4, response.UserMetrics?.Count.Reviews);
    Assert.Equal(2, response.UserMetrics?.Count.Comments);
    Assert.Null(response.UserMetrics?.ViewerCount);
    Assert.Equal("Site", response.ProfileLinks?.Single().Name);
    Assert.Equal("<p>Hello</p>", response.UserBioHtml);
  }

  [Fact]
  public async Task FetchRestrictedUserAsyncReceivesViewerFilteredCollectionCounts()
  {
    var (client, handler) = CreateClient("native.users.profile.restricted");

    var response = await client.FetchUserAsync(
        "restricted",
        includeBio: true,
        cancellationToken: TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/users/restricted?include_bio=1");
    Assert.Equal(0, response.UserMetrics?.Count.UsersFollowing);
    Assert.Equal(0, response.UserMetrics?.Count.UsersFollowers);
    Assert.Equal(0, response.UserMetrics?.Count.TopicsFollowing);
    Assert.Equal(0, response.UserMetrics?.Count.RssFeedsFollowing);
    var capped = response.UserMetrics?.CountCapped;
    Assert.NotNull(capped);
    Assert.False(capped.Reviews || capped.Discussions || capped.Comments || capped.UsersFollowing
        || capped.UsersFollowers || capped.TopicsFollowing || capped.RssFeedsFollowing
        || capped.CommunitiesMember);
  }

  [Fact]
  public async Task FetchMyIdentityAsyncUsesSharedFixture()
  {
    var (client, handler) = CreateClient("swift.my.identity.default");

    var response = await client.FetchMyIdentityAsync(TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/identity");
    Assert.Equal("alice", response.Identity.Username);
    Assert.Null(response.Identity.MembershipPlan);
    Assert.Contains("user", Assert.IsAssignableFrom<IReadOnlyList<string>>(response.Identity.Roles));
  }

  [Fact]
  public async Task EmailPreferencesMethodsUseTheTypedSettingsEndpoint()
  {
    var (client, handler) = CreateClient(
        "native.my.email-preferences.default",
        "native.my.email-preferences.default");

    var fetched = await client.FetchEmailPreferencesAsync(TestContext.Current.CancellationToken);
    Assert.Equal("weekly", fetched.EmailPreferences.NewsDigestFrequency);
    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/email-preferences");

    var updated = await client.UpdateEmailPreferencesAsync(
        new UpdateEmailPreferencesBody(EngagementEmailsEnabled: false, NewsDigestFrequency: "daily", ModerationEmailsEnabled: true),
        TestContext.Current.CancellationToken);
    Assert.Equal("weekly", updated.EmailPreferences.CommunityDigestFrequency);
    AssertRequest(handler, HttpMethod.Patch, "/api/v1/my/email-preferences");
    Assert.Contains("\"news_digest_frequency\":\"daily\"", handler.RequestBody, StringComparison.Ordinal);
    using var request = System.Text.Json.JsonDocument.Parse(handler.RequestBody!);
    Assert.False(request.RootElement.GetProperty("is_engagement_emails_enabled").GetBoolean());
    Assert.True(request.RootElement.GetProperty("is_moderation_emails_enabled").GetBoolean());
    Assert.False(request.RootElement.TryGetProperty("engagement_emails_enabled", out _));
    Assert.False(request.RootElement.TryGetProperty("moderation_emails_enabled", out _));
  }

  [Fact]
  public async Task FetchMyProfileAsyncUsesSharedFixture()
  {
    var (client, handler) = CreateClient("swift.my.profile.default");

    var response = await client.FetchMyProfileAsync(TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Get, "/api/v1/my/profile");
    Assert.Equal("Hello world", response.Profile.Markdown);
  }
}
