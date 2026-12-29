using System.Text.Json.Nodes;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PublicEntityProvenanceRenderingTests
{
  [Theory]
  [InlineData(true, true, "Posts (0+)", "Reviews (0+)", "Experiences (0+)")]
  [InlineData(false, true, "Posts (0+)", "Reviews (0)", "Experiences (0)")]
  [InlineData(false, false, "Posts (0+)", "Reviews (0+)", "Experiences (0+)")]
  public async Task TopicCategoryCountsRenderIndependentBoundsAndRefreshLocale(
      bool minimum, bool discussions, string posts, string reviews, string data)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    InstallPageStyles();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var json = JsonNode.Parse(Fixture("web.topics.show.default"))!;
    json["counts_are_minimum"] = minimum;
    json["topic_metrics"] = new JsonObject
    {
      ["count"] = new JsonObject { ["discussions"] = 0, ["reviews"] = 0, ["experiences"] = 0 },
      ["viewer_count_capped"] = new JsonObject
      {
        ["discussions"] = discussions,
        ["reviews"] = !discussions,
        ["experiences"] = !discussions,
      },
    };
    using var model = new TopicDetailViewModel(new ApiTopicsService(Client(json.ToJsonString())),
        localization: new UiLocalization(locale), localeController: locale);
    var page = new TopicDetailPage(model, new AnonymousSessionStore(), "test-topic", Recovery(locale),
        new AppConfig(new Uri("https://api.test")));
    await model.LoadAsync("test-topic", followSource: false, TestContext.Current.CancellationToken);
    var labels = VisualTreeElements.Descendants<Label>(page).Where(label =>
        label.AutomationId?.StartsWith("topic-", StringComparison.Ordinal) == true).ToDictionary(label => label.AutomationId);
    Assert.Equal(posts, labels["topic-posts-count"].Text);
    Assert.Equal(reviews, labels["topic-reviews-count"].Text);
    Assert.Equal(data, labels["topic-experiences-count"].Text);
    // With no count the label stays; a capped count offers the section, as the web's tab does.
    var open = VisualTreeElements.Descendants<Button>(page).Single(button => button.AutomationId == "topic-experiences-open");
    Assert.Equal(!discussions, open.IsVisible);
    Assert.Equal(discussions, labels["topic-experiences-count"].IsVisible);
    locale.ApplySavedLocale("es");
    Assert.NotEqual(posts, labels["topic-posts-count"].Text);
    Assert.Equal(model.PostsCountLabel, labels["topic-posts-count"].Text);
    Assert.Equal(model.ReviewsCountLabel, labels["topic-reviews-count"].Text);
    Assert.Equal(model.ExperiencesCountLabel, labels["topic-experiences-count"].Text);
  }
}
