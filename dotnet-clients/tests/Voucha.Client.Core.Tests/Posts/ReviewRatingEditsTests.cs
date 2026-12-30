using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ReviewRatingEditsTests
{
  [Fact]
  public async Task RefreshedRatingsMergeUntouchedTopicsButRequireANewChoiceForAnOverlappingEdit()
  {
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    using var handler = new RecordingHandler("", HttpStatusCode.NoContent);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new DeletionSessionStore();
    session.Change(post.CreatedById, 1);
    var model = new ReviewRatingEdits(post, session, new VouchaApiClient(http));
    var first = model.Ratings[0];
    var second = model.Ratings[1];
    model.Select(first.TopicId, 5);
    var changed = post with { ReviewTopicRatings = [second with { Rating = 3 }, first] };
    Assert.True(model.TryRefresh(changed));
    Assert.True(model.CanSave);
    Assert.Equal(5, model.Value(first.TopicId));
    Assert.Equal(3, model.Value(second.TopicId));

    var conflict = changed with { ReviewTopicRatings = [first with { Rating = 1 }, second with { Rating = 3 }] };
    Assert.True(model.TryRefresh(conflict));
    Assert.True(model.HasConflict(first.TopicId));
    Assert.False(model.HasConflict(second.TopicId));
    Assert.False(model.CanSave);
    Assert.Equal(5, model.Value(first.TopicId));
    await model.SaveAsync(TestContext.Current.CancellationToken);
    Assert.Empty(handler.Requests);

    model.Select(first.TopicId, 5);
    Assert.False(model.HasConflict(first.TopicId));
    await model.SaveAsync(TestContext.Current.CancellationToken);
    using var json = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
    Assert.Equal(1, json.RootElement.GetProperty("expected_ratings")[0].GetProperty("rating").GetInt32());
    Assert.Equal(5, json.RootElement.GetProperty("ratings")[0].GetProperty("rating").GetInt32());
    Assert.Equal(3, json.RootElement.GetProperty("ratings")[1].GetProperty("rating").GetInt32());
    var repeated = conflict with { ReviewTopicRatings = conflict.ReviewTopicRatings!.Select(r => r with { }).ToArray() };
    Assert.True(model.TryRefresh(repeated));
    Assert.Equal(5, model.Value(first.TopicId));
    Assert.True(model.TryRefresh(conflict with
    {
      ReviewTopicRatings = [first with { Rating = 1, UpdatedAt = first.UpdatedAt.AddMinutes(1) }, second],
    }));
    Assert.Equal(1, model.Value(first.TopicId));
  }

  [Fact]
  public void RefreshDropsHiddenAndAlreadyAppliedScoresAndRejectsChangedAccessOrEpoch()
  {
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    using var http = new HttpClient(new RecordingHandler([])) { BaseAddress = new Uri("https://api.test") };
    var session = new DeletionSessionStore();
    session.Change(post.CreatedById, 1);
    var model = new ReviewRatingEdits(post, session, new VouchaApiClient(http));
    var first = model.Ratings[0];
    var second = model.Ratings[1];
    model.Select(first.TopicId, 5);
    model.Select(second.TopicId, 1);
    Assert.True(model.TryRefresh(post with { ReviewTopicRatings = [first with { Rating = 5 }] }));
    Assert.Single(model.Ratings);
    Assert.False(model.CanSave);
    Assert.True(model.TryRefresh(post));
    Assert.Equal(second.Rating, model.Value(second.TopicId));
    Assert.False(model.TryRefresh(post with { Id = "different" }));
    Assert.False(model.TryRefresh(post with { CanEditContent = false }));
    Assert.False(model.TryRefresh(post with { CreatedById = "different" }));
    session.Change(post.CreatedById, 2);
    Assert.False(model.TryRefresh(post));
  }

  [Fact]
  public async Task FailedEditKeepsScoresAndOnlySuccessfulWritesMoveTheBaseline()
  {
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    using var handler = new RecordingHandler([
        new("{}", HttpStatusCode.Conflict), new("", HttpStatusCode.NoContent), new("", HttpStatusCode.NoContent)
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new DeletionSessionStore();
    var client = new VouchaApiClient(http);
    Assert.False(new ReviewRatingEdits(post, session, client).CanEdit);
    session.Change("another", 1);
    Assert.False(new ReviewRatingEdits(post, session, client).CanEdit);
    session.Change(post.CreatedById, 2);
    Assert.False(new ReviewRatingEdits(post with { CanEditContent = false }, session, client).CanEdit);
    var model = new ReviewRatingEdits(post, session, client);
    var topic = model.Ratings[0].TopicId;
    model.Select(topic, 5);
    await model.SaveAsync(TestContext.Current.CancellationToken);
    Assert.Equal(UiMessageKey.SharedRequestErrorPostWriteConflict, model.Message);
    Assert.True(model.CanSave);
    Assert.Equal(5, model.Value(topic));
    var failed = handler.RequestBody;
    await model.SaveAsync(TestContext.Current.CancellationToken);
    Assert.Equal(failed, handler.RequestBody);
    Assert.False(model.CanSave);
    model.Select(topic, 3);
    await model.SaveAsync(TestContext.Current.CancellationToken);
    using var json = JsonDocument.Parse(handler.RequestBody!);
    Assert.Equal(5, json.RootElement.GetProperty("expected_ratings")[0].GetProperty("rating").GetInt32());
    model.Select(topic, 1);
    session.Change(post.CreatedById, 3);
    await model.SaveAsync(TestContext.Current.CancellationToken);
    Assert.False(model.CanEdit);
    Assert.Equal(3, handler.Requests.Count);
  }
}
