using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class TopicExperiencesPageRenderingTests
{
  [Fact]
  public async Task PageRendersTheProducersSummaryTimelineAndRowsThatOpenTheirPost()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var opened = new List<string>();
    var page = await LoadAsync(opened,
        ApiFixtureLoader.LoadResponse("native.topics.experiences.summary"),
        ApiFixtureLoader.LoadResponse("native.topics.experiences.list"));

    Assert.True(Named<VerticalStackLayout>(page, "topic-experience-summary").IsVisible);
    Assert.True(Named<VerticalStackLayout>(page, "topic-experience-timeline").IsVisible);
    Assert.False(Named<Label>(page, "topic-experiences-empty").IsVisible);
    Assert.False(Named<Label>(page, "topic-experiences-empty-hint").IsVisible);
    var texts = Named<VerticalStackLayout>(page, "topic-experience-rows").GetVisualTreeDescendants()
        .OfType<Label>().Select(label => label.Text).ToArray();
    Assert.Equal(
        [
          ("Approved", "June 15, 2026"), ("Denied", "May 2026"),
          ("Pending", "Date not reported"), ("Received the credit", "April 20, 2026"),
        ],
        texts.Chunk(2).Select(row => (row[0], row[1])).OrderBy(row => row.Item1, StringComparer.Ordinal));
    var dots = Named<AbsoluteLayout>(page, "topic-experience-plot").Children.OfType<Button>().ToArray();
    var approved = Assert.Single(
        dots, dot => SemanticProperties.GetDescription(dot) == "Approved in branch · Approved · June 15, 2026");
    Assert.Equal(Color.FromArgb("#16A34A"), approved.BackgroundColor);
    ((IButtonController)approved).SendClicked();
    Assert.Equal(["/experience/experience-1111"], opened);
  }

  [Fact]
  public async Task SearchAndSortStayAvailableWhenNoReportsMatch()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var page = await LoadAsync([],
        """{"experience_summary":{"outcome_counts":{},"free_form_count":0}}""",
        """{"results":[],"posts":{},"page_info":{"has_next_page":false}}""");
    var model = Assert.IsType<TopicExperiencesViewModel>(page.BindingContext);

    Named<SearchBar>(page, "topic-experience-search").Text = "bonus";
    var sort = Named<Switch>(page, "topic-experience-hot");
    Assert.False(sort.IsToggled);
    sort.IsToggled = true;

    Assert.Equal("bonus", model.SearchText);
    Assert.True(model.Hot);
  }

  [Fact]
  public async Task PageShowsOnlyTheEmptyStateWithoutReports()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    const string HintKey = "extracted.posts.postList.tryAdjustingYourSearchOrFilters_54f7b4c2";
    var hintText = UiLocalization.English.Resolve(
        UiText.Localized(UiMessageKey.ExtractedPostsPostListTryAdjustingYourSearchOrFilters54f7b4c2));
    Application.Current!.Resources[HintKey] = hintText;
    var page = await LoadAsync([],
        """{"experience_summary":{"outcome_counts":{},"free_form_count":0}}""",
        """{"results":[],"posts":{},"page_info":{"has_next_page":false}}""");

    Assert.True(Named<Label>(page, "topic-experiences-empty").IsVisible);
    var hint = Named<Label>(page, "topic-experiences-empty-hint");
    Assert.True(hint.IsVisible);
    Assert.Equal(hintText, hint.Text);
    Assert.False(Named<VerticalStackLayout>(page, "topic-experience-summary").IsVisible);
    Assert.False(Named<VerticalStackLayout>(page, "topic-experience-timeline").IsVisible);
  }

  private static async Task<TopicExperiencesPage> LoadAsync(List<string> opened, string summary, string posts)
  {
    var client = new VouchaApiClient(new HttpClient(new Handler(summary, posts))
    {
      BaseAddress = new Uri("https://api.test"),
    });
    var page = new TopicExperiencesPage(
        new TopicExperiencesViewModel(client), new AnonymousSessionStore(), "alpha", path =>
        {
          opened.Add(path.Value);
          return Task.CompletedTask;
        });
    await page.LoadAsync();
    return page;
  }

  private static T Named<T>(Element root, string id) where T : VisualElement =>
      Assert.Single(root.GetVisualTreeDescendants().OfType<T>(), element => element.AutomationId == id);

  private sealed class Handler(string summary, string posts) : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var path = request.RequestUri!.AbsolutePath;
      var body = path.EndsWith("/experience-summary", StringComparison.Ordinal) ? summary
          : path == "/api/v1/posts" ? posts
          : """{"topic":{"id":"id-alpha","name":"Topic","slug":"alpha","topic_type":"card"}}""";
      return Task.FromResult(new HttpResponseMessage(System.Net.HttpStatusCode.OK)
      {
        Content = new StringContent(body),
        RequestMessage = request,
      });
    }
  }
}
