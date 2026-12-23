using System.Net;
using System.Text;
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
  public async Task SignedInTopicDetailRendersTheLowerBoundFollowerPreview()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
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

  private sealed class FollowContextHandler(string topic, string followContext) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent(
              request.RequestUri!.AbsolutePath.EndsWith("/follow-context", StringComparison.Ordinal) ? followContext : topic,
              Encoding.UTF8,
              "application/json"),
          RequestMessage = request,
        });
  }
}
