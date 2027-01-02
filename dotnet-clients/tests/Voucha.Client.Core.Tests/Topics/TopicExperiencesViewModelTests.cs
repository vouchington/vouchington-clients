using System.Net;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Topics;
using Xunit;
using Voucha.Client.Core.Analytics;

namespace Voucha.Client.Core.Tests.Topics;

public sealed class TopicExperiencesViewModelTests
{
  private const string NoReports = """{"outcome_counts":{},"free_form_count":0}""";

  private static CancellationToken Token => TestContext.Current.CancellationToken;

  [Fact]
  public async Task ShowsTheProducersSummaryAndPageWithTheWebsQueryOnce()
  {
    const string Topic = "fixture-rewards-card";
    var api = new TopicExperiencesStub();
    api.SummaryBody(Topic, ApiFixtureLoader.LoadResponse("native.topics.experiences.summary"));
    api.Topic(Topic);
    api.Page(ApiFixtureLoader.LoadResponse("native.topics.experiences.list"));
    using var model = api.Model();

    await model.ShowAsync(Topic, Token);
    await model.ShowAsync(Topic, Token);

    Assert.Equal(new ReaderList("topic_posts", "id-fixture-rewards-card"), model.DisplayedList?.List);
    Assert.Equal(["Free-form", "Approved", "Denied"], model.Counts.Select(count => count.Label));
    Assert.Equal(["1", "1", "1"], model.Counts.Select(count => count.Count));
    Assert.Equal(
        [
          ("Approved", "June 15, 2026"), ("Denied", "May 2026"),
          ("Pending", "Date not reported"), ("Received the credit", "April 20, 2026"),
        ],
        model.Rows.Select(row => (row.Outcome, row.Date)).OrderBy(row => row.Outcome, StringComparer.Ordinal));
    Assert.Equal(["Still waiting for an answer"], model.Undated.Select(row => row.Title));
    Assert.False(model.CanContinue);
    Assert.Equal(
        "/api/v1/posts?experience_topic=id-fixture-rewards-card&limit=25&post_types=experience&sort=new&time_range=all",
        Assert.Single(api.Requests, path => path.StartsWith("/api/v1/posts", StringComparison.Ordinal)));
    Assert.Equal(3, api.Requests.Count);
  }

  [Fact]
  public async Task FiltersRestartPagingAndKeepTheSubmittedQueryUntilTheNextSearch()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", NoReports);
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed(["old"], "old"));
    api.Page(TopicExperiencesStub.Feed(["one"], "next"));
    api.Page(TopicExperiencesStub.Feed(["two"]));
    api.Page(TopicExperiencesStub.Feed(["new"]));
    using var model = api.Model();
    model.UseAccount("first");
    await model.ShowAsync("alpha", Token);

    model.SearchText = " A&B ";
    await model.ApplyFiltersAsync(true, Token);
    Assert.DoesNotContain("after=", api.Requests[^1], StringComparison.Ordinal);
    Assert.Contains("q=A%26B", api.Requests[^1], StringComparison.Ordinal);
    model.SearchText = " ";
    await model.LoadMoreAsync(Token);
    Assert.Contains("after=next", api.Requests[^1], StringComparison.Ordinal);
    Assert.Contains("q=A%26B", api.Requests[^1], StringComparison.Ordinal);
    Assert.Contains("sort=hot", api.Requests[^1], StringComparison.Ordinal);
    Assert.Equal(["Title one", "Title two"], model.Rows.Select(row => row.Title));

    await model.ApplyFiltersAsync(true, Token);
    Assert.DoesNotContain("q=", api.Requests[^1], StringComparison.Ordinal);
    Assert.Equal("Title new", Assert.Single(model.Rows).Title);
    model.SearchText = "private draft";
    model.UseAccount("second");
    Assert.Null(model.SearchText);
    Assert.False(model.Hot);
  }

  [Fact]
  public async Task SummaryCountsAreOrderedBySizeAndFormatted()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", """{"outcome_counts":{"denied":2,"counter_offer":1500,"approved":2},"free_form_count":2}""");
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed(["one"]));
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);

    Assert.Equal(["Counteroffer", "Free-form", "Approved", "Denied"], model.Counts.Select(count => count.Label));
    Assert.Equal(["1,500", "2", "2", "2"], model.Counts.Select(count => count.Count));
  }

  [Fact]
  public async Task RowsAndTimelineCarryTheFactsWithoutNamingAnyAuthor()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", NoReports);
    api.Topic("alpha");
    api.Page("""
        {"results":[{"id":"late"},{"id":"quiet"},{"id":"early"},{"id":"near"},{"id":"hidden"},{"id":"talk"}],
         "page_info":{"has_next_page":false},
         "posts":{
          "late":{"id":"late","slug":"late-slug","post_type":"experience","title":"Late","created_by_id":"user-7",
                  "created_by":{"id":"user-7","username":"alice"}},
          "quiet":{"id":"quiet","post_type":"experience","title":"","is_anonymous":true},
          "early":{"id":"early","post_type":"experience","title":"Early"},
          "near":{"id":"near","post_type":"experience","title":"Near"},
          "hidden":{"id":"hidden","post_type":"experience","title":"Hidden"},
          "talk":{"id":"talk","post_type":"discussion","title":"Talk"}},
         "users":{"user-7":{"id":"user-7","username":"alice"}},
         "post_experience_facts":{
          "late":{"outcome":"approved","outcome_text":"Got it","occurred_on":"2026-01-21","occurred_precision":"day"},
          "early":{"outcome":"denied","occurred_on":"2026-01-01","occurred_precision":"month"},
          "near":{"outcome":"denied","occurred_on":"2026-01-02","occurred_precision":"day"}},
         "bookmarks":{"hidden":{"hide":true}}}
        """);
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);

    Assert.Equal(["late", "quiet", "early", "near"], model.Rows.Select(row => row.Id));
    Assert.Equal(["Got it", "Free-form", "Denied", "Denied"], model.Rows.Select(row => row.Outcome));
    var quiet = model.Rows[1];
    Assert.Equal("Untitled experience", quiet.Title);
    Assert.Equal("Date not reported", quiet.Date);
    Assert.Equal("/experience/quiet", quiet.TargetPath.Value);
    Assert.Equal("/experience/late-slug", model.Rows[0].TargetPath.Value);
    // Authored words cross as user content; app copy stays a key that follows the language.
    Assert.Equal(UiText.UserContent("Late"), model.Rows[0].TitleText);
    Assert.Equal(UiText.UserContent("Got it"), model.Rows[0].OutcomeText);
    Assert.Equal(UiMessageKey.SharedTopicExperiencesUntitled, quiet.TitleText.Key);
    Assert.Equal(UiMessageKey.SharedExperienceTemplateDenied, model.Rows[2].OutcomeText.Key);
    Assert.Equal("January 2026", model.Rows[2].Date);
    Assert.DoesNotContain(
        model.Rows.SelectMany(row => new[] { row.Title, row.Outcome, row.Date, row.Name }),
        text => text.Contains("alice", StringComparison.Ordinal) || text.Contains("user-7", StringComparison.Ordinal));
    Assert.Equal(["early", "near", "late"], model.Dots.Select(dot => dot.Row.Id));
    Assert.Equal([0.05, 0.095, 0.95], model.Dots.Select(dot => Math.Round(dot.X, 3)));
    Assert.Equal([0d, 28d, 0d], model.Dots.Select(dot => dot.Y));
    Assert.Equal(60, model.TimelineHeight);
    Assert.Equal(model.Rows[2].Date, model.EarliestDate);
    Assert.Equal(model.Rows[0].Date, model.LatestDate);
    Assert.Equal(["quiet"], model.Undated.Select(row => row.Id));
    Assert.Equal(["Approved", "Free-form", "Denied"], model.Legend.Select(entry => entry.Label));
  }

  [Fact]
  public async Task ALanguageChangeLeavesNoTextInTheOldLanguage()
  {
    using var locale = new UiLocaleController(new EnglishDevice());
    var api = new TopicExperiencesStub();
    api.Summary("alpha", """{"outcome_counts":{"approved":1500},"free_form_count":0}""");
    api.Topic("alpha");
    api.Page("""
        {"results":[{"id":"early"},{"id":"late"},{"id":"quiet"}],"page_info":{"has_next_page":false},
         "posts":{
          "early":{"id":"early","post_type":"experience","title":"Early"},
          "late":{"id":"late","post_type":"experience","title":"Late"},
          "quiet":{"id":"quiet","post_type":"experience","title":""}},
         "post_experience_facts":{
          "early":{"outcome":"approved","occurred_on":"2026-01-01","occurred_precision":"month"},
          "late":{"outcome":"approved","outcome_text":"Got it","occurred_on":"2026-03-01",
                  "occurred_precision":"month"}}}
        """);
    using var model = api.Model(new UiLocalization(locale), locale);
    await model.ShowAsync("alpha", Token);
    var changed = new List<string?>();
    model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
    var english = Shown(model);

    locale.ApplySavedLocale("es");

    Assert.Contains(nameof(model.Rows), changed);
    Assert.Contains(nameof(model.Dots), changed);
    Assert.Contains(nameof(model.Counts), changed);
    Assert.Contains(nameof(model.Legend), changed);
    Assert.Contains(nameof(model.EarliestDate), changed);
    Assert.Contains(nameof(model.LatestDate), changed);
    var spanish = Shown(model);
    Assert.All(english.Zip(spanish), pair => Assert.NotEqual(pair.First, pair.Second));
    Assert.Equal("Early", model.Rows[0].Title);
    Assert.Equal("Got it", model.Rows[1].Outcome);
  }

  // Every shown text that the app, not a person, words.
  private static string?[] Shown(TopicExperiencesViewModel model) =>
  [
    model.Counts[0].Label, model.Counts[0].Count, model.Rows[0].Outcome, model.Rows[0].Date, model.Rows[0].Name,
    model.Rows[2].Title, model.Rows[2].Date, model.Dots[1].Row.Name, model.EarliestDate, model.LatestDate,
    model.Legend[0].Label,
  ];

  [Fact]
  public async Task NoReportsLeaveNoSummaryOrTimelineAndShowTheEmptyState()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", NoReports);
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed([]));
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);

    Assert.True(model.ShowsEmptyState);
    Assert.False(model.HasSummary);
    Assert.False(model.HasRows);
    Assert.False(model.CanContinue);
  }

  [Fact]
  public async Task SummaryAndListFailApartAndEachCanBeRetried()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", "null", HttpStatusCode.BadGateway);
    api.Summary("alpha", """{"outcome_counts":{"approved":1},"free_form_count":0}""");
    api.Topic("alpha");
    api.Page("{}", HttpStatusCode.BadGateway);
    api.Page(TopicExperiencesStub.Feed(["one"]));
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);
    Assert.True(model.HasSummaryError);
    Assert.True(model.HasError);
    Assert.True(model.CanContinue);
    Assert.False(model.ShowsEmptyState);

    await model.ReloadSummaryAsync(Token);
    Assert.False(model.HasSummaryError);
    Assert.True(model.HasSummary);
    Assert.True(model.HasError);

    await model.LoadMoreAsync(Token);
    Assert.Equal(["one"], model.Rows.Select(row => row.Id));
    Assert.False(model.HasError);
  }

  [Fact]
  public async Task AFailedPageKeepsRowsAndARepeatedCursorStopsPaging()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", NoReports);
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed(["one"], next: "c1"));
    api.Page("{}", HttpStatusCode.BadGateway);
    api.Page(TopicExperiencesStub.Feed(["one", "two"], next: "c1"));
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);
    await model.LoadMoreAsync(Token);
    Assert.Equal(["one"], model.Rows.Select(row => row.Id));
    Assert.True(model.HasError);
    await model.LoadMoreAsync(Token);
    await model.LoadMoreAsync(Token);

    Assert.Equal(["one", "two"], model.Rows.Select(row => row.Id));
    Assert.False(model.CanContinue);
    Assert.Equal(2, api.Requests.Count(path => path.Contains("after=c1", StringComparison.Ordinal)));
  }

  [Fact]
  public async Task APageWithoutRowsIsFollowedToTheNextOne()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", NoReports);
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed([], next: "c1"));
    api.Page(TopicExperiencesStub.Feed(["one"]));
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);

    Assert.Equal(["one"], model.Rows.Select(row => row.Id));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task AnotherTopicOrAccountDropsHeldResultsAndTheLateAnswer(bool accountChange)
  {
    var gate = new TaskCompletionSource();
    var api = new TopicExperiencesStub();
    api.Summary("alpha", """{"outcome_counts":{"approved":1},"free_form_count":0}""");
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed(["stale"]), gate: gate.Task);
    var next = accountChange ? "alpha" : "beta";
    api.Summary(next, """{"outcome_counts":{"denied":2},"free_form_count":0}""");
    api.Topic(next);
    api.Page(TopicExperiencesStub.Feed(["fresh"]));
    using var model = api.Model();
    model.UseAccount("first");

    var first = model.ShowAsync("alpha", Token);
    if (accountChange) model.UseAccount("second");
    await model.ShowAsync(next, Token);
    gate.SetResult();
    await first;

    Assert.Equal(["fresh"], model.Rows.Select(row => row.Id));
    Assert.Equal(["Denied"], model.Counts.Select(count => count.Label));
    Assert.False(model.IsLoading);
  }

  [Fact]
  public async Task ChoosingATimeRangeReloadsFromTheFirstPage()
  {
    var api = new TopicExperiencesStub();
    api.Summary("alpha", NoReports);
    api.Topic("alpha");
    api.Page(TopicExperiencesStub.Feed(["old"], next: "c1"));
    api.Page(TopicExperiencesStub.Feed(["new"]));
    using var model = api.Model();

    await model.ShowAsync("alpha", Token);
    await model.SelectTimeRangeAsync(PostTimeRanges.LastWeek, Token);

    Assert.Equal(["new"], model.Rows.Select(row => row.Id));
    Assert.Contains("time_range=1w", api.Requests[^1], StringComparison.Ordinal);
    Assert.DoesNotContain("after=", api.Requests[^1], StringComparison.Ordinal);
  }

  private sealed class EnglishDevice : IDeviceLanguageProvider
  {
    public IReadOnlyList<string> PreferredLanguages => ["en"];
  }
}
