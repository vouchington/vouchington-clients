using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Fact]
  public async Task TopicHierarchyShowsBothTotalsAndKeepsBothListsThroughRetry()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    Application.Current!.Resources[UiMessageKey.NativeCommonRetry.Value] = UiLocalization.English.Localize(UiMessageKey.NativeCommonRetry);
    Application.Current!.Resources["ProfilePlacementImageSource96"] = new PlacementImageSourceConverter(
        new AppConfig(new Uri("https://api.test")), 96);
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var detail = JsonNode.Parse(Fixture("native.topics.hierarchy"))!;
    detail["topic_children_total_count"] = 7;
    using var handler = new RecordingHandler([
        new RecordedResponse(detail.ToJsonString()),
        new RecordedResponse("{}", HttpStatusCode.ServiceUnavailable),
        new RecordedResponse(Fixture("native.topics.hierarchy.children")),
        new RecordedResponse(Fixture("native.topics.hierarchy.parents")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new TopicDetailViewModel(new ApiTopicsService(new VouchaApiClient(http)));
    var page = new TopicDetailPage(model, new MutableStaffSessionStore(), "test-topic", Recovery(locale),
        new AppConfig(new Uri("https://api.test")));
    await model.LoadAsync("test-topic", TestContext.Current.CancellationToken);
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToList();
    Assert.Contains("Parent topics (2+)", labels);
    Assert.Contains("Subtopics (7+)", labels);
    Button More(string side) => Assert.Single(VisualTreeElements.Descendants<Button>(page),
        button => button.AutomationId == $"pagination-topic-{side}-action");
    var parents = More("parents");
    var children = More("children");
    parents.SendClicked();
    Assert.Equal("Try Again", parents.Text);
    children.SendClicked();
    Assert.False(children.IsVisible);
    Assert.True(parents.IsVisible);
    parents.SendClicked();
    Assert.False(parents.IsVisible);
    Assert.Equal(handler.Requests[1].PathAndQuery, handler.Requests[3].PathAndQuery);
    var links = VisualTreeElements.Descendants<Button>(page)
        .Where(button => button.CommandParameter is TopicHierarchyLink)
        .Select(button => (button.Text, ((TopicHierarchyLink)button.CommandParameter).Target.Value));
    Assert.Equal([("Finance", "/topic/finance"), ("Money", "/topic/money"),
        ("Travel", "/topic/travel"), ("Miles", "/topic/miles")], links);
  }
}
