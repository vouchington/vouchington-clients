using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Topics;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class TopicExperiencesPageRenderingTests
{
  [Fact]
  public async Task PageRendersSummaryTimelineAndRowsThatOpenTheirPost()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var opened = new List<string>();
    var page = await LoadAsync(opened,
        """{"experience_summary":{"outcome_counts":{"approved":4},"free_form_count":0}}""",
        """
        {"results":[{"id":"dated"},{"id":"undated"}],
         "page_info":{"has_next_page":true,"end_cursor":"c1"},
         "posts":{
          "dated":{"id":"dated","slug":"dated-slug","post_type":"experience","title":"Dated report"},
          "undated":{"id":"undated","post_type":"experience","title":"Undated report"}},
         "post_experience_facts":{"dated":{"outcome":"approved","occurred_on":"2026-03-01",
          "occurred_precision":"month"}}}
        """);

    Assert.True(Named<VerticalStackLayout>(page, "topic-experience-summary").IsVisible);
    Assert.True(Named<VerticalStackLayout>(page, "topic-experience-timeline").IsVisible);
    Assert.False(Named<Label>(page, "topic-experiences-empty").IsVisible);
    var texts = Named<VerticalStackLayout>(page, "topic-experience-rows").GetVisualTreeDescendants()
        .OfType<Label>().Select(label => label.Text).ToArray();
    Assert.Equal(["Approved", "March 2026", "Free-form", "Date not reported"], texts);
    var dot = Assert.IsType<Button>(Assert.Single(Named<AbsoluteLayout>(page, "topic-experience-plot").Children));
    Assert.Equal("Dated report · Approved · March 2026", SemanticProperties.GetDescription(dot));
    Assert.Equal(Color.FromArgb("#16A34A"), dot.BackgroundColor);
    ((IButtonController)dot).SendClicked();
    Assert.Equal(["/experience/dated-slug"], opened);
  }

  [Fact]
  public async Task PageShowsOnlyTheEmptyStateWithoutReports()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var page = await LoadAsync([],
        """{"experience_summary":{"outcome_counts":{},"free_form_count":0}}""",
        """{"results":[],"posts":{},"page_info":{"has_next_page":false}}""");

    Assert.True(Named<Label>(page, "topic-experiences-empty").IsVisible);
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
