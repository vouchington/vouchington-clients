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
