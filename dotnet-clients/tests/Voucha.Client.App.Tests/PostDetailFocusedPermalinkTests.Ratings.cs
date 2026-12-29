using System.Net;
using System.Text.Json;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Fact]
  public async Task SaveTwoScoresKeepsOriginalPositionsAcrossHiddenTopics()
  {
    PrepareCollapseResources();
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    using var handler = new RecordingHandler("", HttpStatusCode.NoContent);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User(post.CreatedById!, "author")));
    var model = new ReviewRatingEdits(post, session, new VouchaApiClient(http));
    var page = new PostDetailPage();
    var host = page.FindByName<ContentView>("RatingHost");
    host.Content = new ReviewRatingEditor(model);
    Button[] Buttons() => host.GetVisualTreeDescendants().OfType<Button>().ToArray();
    Assert.False(Buttons()[10].IsEnabled);
    Buttons()[4].SendClicked();
    Buttons()[5].SendClicked();
    Assert.True(Buttons()[10].IsEnabled);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => model.Message is not null);
    Assert.Equal(UiMessageKey.NativeDotnetCsharpSaved, model.Message);
    Assert.False(Buttons()[10].IsEnabled);
    Assert.Single(handler.Requests);
    Assert.Equal(HttpMethod.Put, handler.Method);
    Assert.Equal($"/api/v1/posts/{post.Id}/ratings", handler.PathAndQuery);
    using var json = JsonDocument.Parse(handler.RequestBody!);
    int[] Values(string array, string field) => json.RootElement.GetProperty(array).EnumerateArray()
        .Select(row => row.GetProperty(field).GetInt32()).ToArray();
    Assert.Equal([0, 2], Values("expected_ratings", "order_index"));
    Assert.Equal([4, 2], Values("expected_ratings", "rating"));
    Assert.Equal([0, 2], Values("ratings", "order_index"));
    Assert.Equal([5, 1], Values("ratings", "rating"));
  }
}
