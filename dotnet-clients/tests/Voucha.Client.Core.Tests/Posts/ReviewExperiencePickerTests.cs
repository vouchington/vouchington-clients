using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ReviewExperiencePickerTests
{
  [Fact]
  public async Task ListsTheMembersOwnExperiencesFromTheProducersList()
  {
    var stub = new ReviewExperienceStub();
    stub.Page(ApiFixtureLoader.LoadResponse("native.topics.experiences.list"));
    var picker = stub.Picker();

    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);

    var query = Assert.Single(stub.Requests, request => request.StartsWith("/api/v1/posts?", StringComparison.Ordinal));
    foreach (var part in new[] { "creator=user-1", "post_types=experience", "sort=new", "time_range=all" })
      Assert.Contains(part, query, StringComparison.Ordinal);
    Assert.Equal(4, picker.Choices.Count);
    Assert.Equal("Still waiting for an answer", picker.Choices[0].Title);
    Assert.False(picker.HasMore);
    Assert.False(picker.IsEmpty);
  }

  [Fact]
  public async Task KeepsNamedAndAnonymousChoicesApartAndForwardsTheCursor()
  {
    var stub = new ReviewExperienceStub();
    stub.Page(ReviewExperienceStub.Feed("c1", ("named", false), ("hidden", true)));
    var picker = stub.Picker();
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    picker.SetSelected("named", true);

    stub.Page(ReviewExperienceStub.Feed(null, ("later", false)));
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal(["named", "later"], picker.Choices.Select(choice => choice.Id));
    Assert.Contains("after=c1", stub.Requests[^1], StringComparison.Ordinal);

    picker.UseAudience(true);
    Assert.Empty(picker.Choices);
    Assert.Null(picker.SubmittedIds);
    stub.Page(ReviewExperienceStub.Feed(null, ("named", false), ("hidden", true)));
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal("hidden", Assert.Single(picker.Choices).Id);

    picker.UseAudience(false);
    Assert.Equal(["named"], picker.SubmittedIds);
  }

  [Fact]
  public async Task SwitchingAccountsDiscardsALatePageAndTheEarlierSelection()
  {
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var stub = new ReviewExperienceStub();
    stub.Page(ReviewExperienceStub.Feed("cursor", ("one", false)));
    stub.Page(ReviewExperienceStub.Feed("next", ("old", false)));
    stub.Page(ReviewExperienceStub.Feed(null, ("other", false)));
    var picker = stub.Picker();
    picker.AttachSession();
    var cancellation = TestContext.Current.CancellationToken;
    await picker.LoadMoreAsync(cancellation);
    picker.SetSelected("one", true);

    stub.PendingPage = release.Task;
    var late = picker.LoadMoreAsync(cancellation);
    Assert.True(picker.IsLoading);
    stub.Current = new(new User("user-2", "other"));
    Assert.Empty(picker.Choices);
    Assert.False(picker.IsLoading);
    Assert.Null(picker.SubmittedIds);
    stub.PendingPage = null;
    await picker.LoadMoreAsync(cancellation);
    release.SetResult();
    await late;

    Assert.Contains("creator=user-2", stub.Requests[^1], StringComparison.Ordinal);
    Assert.DoesNotContain("after=", stub.Requests[^1], StringComparison.Ordinal);
    Assert.Equal("other", Assert.Single(picker.Choices).Id);
    Assert.False(picker.HasMore);
    picker.DetachSession();
  }

  [Fact]
  public async Task AFailedPageCanBeRetriedAndAnEmptyListSaysSo()
  {
    var stub = new ReviewExperienceStub();
    stub.Page("""{"message":"offline"}""", HttpStatusCode.ServiceUnavailable);
    var picker = stub.Picker();

    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.True(picker.LoadFailed);
    Assert.True(picker.HasMore);
    Assert.False(picker.IsLoading);

    stub.Page(ReviewExperienceStub.Feed(null));
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.False(picker.LoadFailed);
    Assert.True(picker.IsEmpty);
  }

  [Fact]
  public async Task TheConfiguredLimitStopsFurtherChoices()
  {
    var stub = new ReviewExperienceStub
    {
      Limits = """{"post_images_max":20,"review_experience_links_max_items":1,"copyright_claimant_targets_max":20,"follower_distribution_recipients_max":100}""",
    };
    stub.Page(ReviewExperienceStub.Feed(null, ("first", false), ("second", false)));
    var picker = stub.Picker();
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);

    picker.SetSelected("first", true);
    picker.SetSelected("second", true);

    Assert.Equal(["first"], picker.SubmittedIds);
    Assert.Equal([true, false], picker.Choices.Select(choice => choice.CanChange));
    picker.SetSelected("first", false);
    Assert.Null(picker.SubmittedIds);
  }

  [Fact]
  public async Task NoChoiceIsListedUntilTheLimitIsRead()
  {
    var stub = new ReviewExperienceStub { LimitsStatus = HttpStatusCode.InternalServerError };
    stub.Page(ReviewExperienceStub.Feed(null, ("e1", false)));
    var picker = stub.Picker();

    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.True(picker.LoadFailed);
    Assert.Empty(picker.Choices);

    stub.LimitsStatus = HttpStatusCode.OK;
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.False(picker.LoadFailed);
    Assert.Equal(["e1"], picker.Choices.Select(choice => choice.Id));
  }

  [Theory]
  [InlineData("/content-limits")]
  [InlineData("/posts")]
  public async Task ATimedOutRequestIsAFailedLoad(string path)
  {
    var stub = new ReviewExperienceStub { TimeoutPath = path };
    var picker = stub.Picker();

    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);

    Assert.True(picker.LoadFailed);
    Assert.False(picker.IsLoading);
    Assert.True(picker.HasMore);
  }

  [Fact]
  public async Task ASignedOutMemberHasNoPickerAndAnotherAccountStartsOver()
  {
    var stub = new ReviewExperienceStub();
    stub.Page(ReviewExperienceStub.Feed(null, ("mine", false)));
    var picker = stub.Picker();
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    picker.SetSelected("mine", true);

    stub.Current = new(new User("user-2", "other"));
    Assert.Null(picker.SubmittedIds);
    stub.Page(ReviewExperienceStub.Feed(null, ("theirs", false)));
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal("theirs", Assert.Single(picker.Choices).Id);

    stub.Current = Core.Auth.SessionSnapshot.Anonymous;
    Assert.False(picker.IsAvailable);
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
  }

  [Fact]
  public async Task PublishingAReviewSendsTheChosenExperiencesAndOtherTypesSendNone()
  {
    var stub = new ReviewExperienceStub();
    using var composer = new PostComposeViewModel(stub.Service(), new AppConfig(new Uri("https://api.test"), "site-key", true),
        sessionStore: stub)
    {
      PostType = PostComposeTypes.Review,
      Title = "Review",
      Markdown = string.Concat(Enumerable.Repeat("The application was easy to follow and arrived quickly. ", 4)),
      ReviewTopicId = "11111111-1111-4111-8111-111111111111",
      ReviewRating = "4",
      TurnstileToken = "token",
    };
    stub.Page(ReviewExperienceStub.Feed(null, ("mine", false)));
    await composer.ReviewExperiences.LoadMoreAsync(TestContext.Current.CancellationToken);
    composer.ReviewExperiences.SetSelected("mine", true);

    var published = await composer.PublishAsync(TestContext.Current.CancellationToken);
    Assert.True(published, composer.ErrorMessage);
    composer.PostType = PostComposeTypes.Discussion;
    composer.TurnstileToken = "token";
    Assert.True(await composer.PublishAsync(TestContext.Current.CancellationToken));

    using var review = JsonDocument.Parse(stub.Bodies[0]);
    Assert.Equal("mine", Assert.Single(review.RootElement.GetProperty("review_experience_ids").EnumerateArray()).GetString());
    Assert.DoesNotContain("review_experience_ids", stub.Bodies[1], StringComparison.Ordinal);

    composer.IsAnonymous = true;
    Assert.Empty(composer.ReviewExperiences.Choices);
    composer.ResetDraft();
    Assert.Empty(composer.ReviewExperiences.Choices);
  }

  [Fact]
  public void AReviewListsEachLinkedExperienceOnce()
  {
    var response = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.review-linked-experiences"), VouchaApiJson.Options)!;
    var links = response.ReviewLinkedExperiences!;
    var rows = ReviewLinkedExperienceRow.From(links, UiLocalization.English);

    var untitled = UiLocalization.English.Resolve(
        UiText.Localized(UiMessageKey.ExtractedPostsReviewLinkedExperiencesUntitled));
    Assert.Equal(["Applied", untitled], rows.Select(row => row.Link.Title));
    Assert.Equal("/experience/70000000-0000-7000-8000-000000005602", rows[0].Link.Path);
    var followUp = Assert.Single(rows[0].Series);
    Assert.Equal("Followed up", followUp.Title);
    Assert.Equal("/experience/70000000-0000-7000-8000-000000005603", followUp.Path);
    Assert.Empty(rows[1].Series);
    Assert.True(rows[1].Link.IsRightToLeft);

    // When only the first experience is linked, the untitled experience belongs in its preview.
    var singleLink = Assert.Single(ReviewLinkedExperienceRow.From([links[0]], UiLocalization.English));
    Assert.Equal(["Followed up", untitled], singleLink.Series.Select(row => row.Title));
    var withoutPreview = ReviewLinkedExperienceRow.From([links[1] with { SeriesPreview = null }], UiLocalization.English);
    Assert.Empty(Assert.Single(withoutPreview).Series);
  }
}
