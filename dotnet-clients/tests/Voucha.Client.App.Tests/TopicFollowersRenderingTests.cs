using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task TopicPageRendersEachPreviewWithItsOwnDestination()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(locale);
    using var version = new UiLocaleVersion(locale);
    Application.Current!.Resources["UiLocalizedValue"] = new UiLocalizedValueConverter(localization);
    Application.Current.Resources["UiLocaleVersion"] = version;
    var handler = new FollowContextHandler(
        Fixture("web.topics.show.default").Replace("topic-1", "topic-3", StringComparison.Ordinal),
        Fixture("native.topics.follow-context.lower-bound-page"),
        previews: Fixture("native.topics.relation-previews"));
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    var api = new VouchaApiClient(http);
    using var model = new TopicDetailViewModel(new ApiTopicsService(api), localization: localization, localeController: locale, apiClient: api);
    var page = new TopicDetailPage(model, new MutableStaffSessionStore(), "alias", Recovery(locale),
        new AppConfig(new Uri("https://api.test")));
    var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(model.RelationPreviews) && model.RelationPreviews.Count > 0) loaded.TrySetResult();
    };
    Appear(page);
    await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    var buttons = VisualTreeElements.Descendants<Button>(page).ToList();
    Assert.Contains(buttons, button => button.Text == "Finance" &&
        button.CommandParameter is TopicPreviewLink { TargetPath: "/topic/topic-1" });
    Assert.Contains(buttons, button => button.Text == "Budgeting" &&
        button.CommandParameter is TopicPreviewLink { TargetPath: "/topic/topic-2" });
    var heading = Assert.Single(VisualTreeElements.Descendants<Label>(page), label => label.Text == "Categories");
    locale.ApplySavedLocale("es");
    Assert.NotEqual("Categories", heading.Text);
    Assert.Equal(localization.Localize(UiMessageKey.NativeDotnetTagManagementCategories), heading.Text);
    Assert.Contains(buttons, button => button.Text == "Finance");
  }

  [Fact]
  public async Task SignedInTopicDetailRendersTheLowerBoundFollowerPreview()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    Application.Current!.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test")), 96);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var handler = new FollowContextHandler(
        Fixture("web.topics.show.default"), Fixture("native.topics.follow-context.lower-bound-page"));
    using var model = new TopicDetailViewModel(new ApiTopicsService(
        new VouchaApiClient(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") })));
    var page = new TopicDetailPage(model, new MutableStaffSessionStore(), "test-topic", Recovery(locale),
        new AppConfig(new Uri("https://api.test")));
    var loaded = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    model.Followers.PropertyChanged += (_, _) =>
    {
      if (model.Followers.HasPage) loaded.TrySetResult();
    };

    Appear(page);
    await loaded.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);

    var count = Assert.Single(VisualTreeElements.Descendants<Label>(page),
        label => label.AutomationId == "topic-followers-count");
    Assert.Equal("1+", count.Text);
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToList();
    Assert.Contains("Positive signals for this topic", labels);
    Assert.Contains("Negative signals for this topic", labels);
    Assert.Contains("No followed users left a positive signal for this topic yet.", labels);
    Assert.Contains("No followed users left a negative signal for this topic yet.", labels);
    var buttons = VisualTreeElements.Descendants<Button>(page).ToList();
    Assert.Contains(buttons, button => button.Text == "ada");
    var action = Assert.Single(buttons, button => button.AutomationId == "topic-followers-action");
    Assert.True(action.IsVisible);
    Assert.Equal("Keep looking", action.Text);
  }

  [Theory]
  [InlineData("https://images.test")]
  [InlineData("https://replacement-images.test")]
  public async Task TopicFollowerAndVoteAvatarsFollowTheLatestPlacement(string host)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    var config = new AppConfig(new Uri("https://api.test"), ImageBaseUrl: new Uri(host));
    Application.Current!.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(config, 96);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var first = JsonNode.Parse(Fixture("native.topics.follow-context.lower-bound-page"))!;
    var user = JsonNode.Parse(Fixture("swift.users.followers.default"))!["results"]![0]!;
    first["following_topic_followers"]!["users"] = new JsonArray(user.DeepClone());
    first["positive_by_following"] = new JsonObject { ["total"] = 1, ["users"] = new JsonArray(user.DeepClone()) };
    var after = JsonNode.Parse(Fixture("native.topics.follow-context.continuation-page"))!;
    user["profile_image_placement"] = null;
    after["following_topic_followers"]!["users"] = new JsonArray(user.DeepClone());
    var handler = new FollowContextHandler(Fixture("web.topics.show.default"), first.ToJsonString(), after.ToJsonString());
    using var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new TopicDetailViewModel(new ApiTopicsService(new VouchaApiClient(client)));
    var page = new TopicDetailPage(model, new MutableStaffSessionStore(), "test-topic", Recovery(locale), config);
    Image[] Avatars() => VisualTreeElements.Descendants<Image>(page)
        .Where(image => image.AutomationId == "topic-follower-avatar").ToArray();
    await model.Followers.LoadAsync("topic-1", "viewer", TestContext.Current.CancellationToken);
    Assert.Equal(2, Avatars().Length);
    Assert.All(Avatars(), image =>
    {
      Assert.False(AutomationProperties.GetIsInAccessibleTree(image));
      Assert.Equal(new Uri($"{host}/images/placements/00000000-0000-7000-8000-000000000301/2/00000000-0000-7000-8000-000000000201?w=96"),
          Assert.IsType<UriImageSource>(image.Source).Uri);
    });

    await model.Followers.ContinueAsync(TestContext.Current.CancellationToken);

    Assert.Equal(2, Avatars().Length);
    Assert.All(Avatars(), image => Assert.Null(image.Source));
    Assert.Equal(2, VisualTreeElements.Descendants<Button>(page).Count(button =>
        button.Text == "Friendly User" && button.CommandParameter as string == "/user/friend"));
  }

  private sealed class FollowContextHandler(string topic, string followContext, string? continuation = null, string? previews = null) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent(
              request.RequestUri!.AbsolutePath.EndsWith("/relation-previews", StringComparison.Ordinal) ? previews! :
              !request.RequestUri!.AbsolutePath.EndsWith("/follow-context", StringComparison.Ordinal) ? topic :
              string.IsNullOrEmpty(request.RequestUri.Query) ? followContext : continuation ?? followContext,
              Encoding.UTF8,
              "application/json"),
          RequestMessage = request,
        });
  }
}
