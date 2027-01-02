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
  private sealed class HeldRatingSave : HttpMessageHandler
  {
    public TaskCompletionSource<HttpResponseMessage> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal(HttpMethod.Put, request.Method);
      return Response.Task.WaitAsync(cancellationToken);
    }
  }

  [Fact]
  public async Task RatingSaveShowsProgressUntilTheWriteFinishes()
  {
    PrepareCollapseResources();
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    var session = new SessionStore(new(new User(post.CreatedById!, "author")));
    using var handler = new HeldRatingSave();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new ReviewRatingEdits(post, session, new VouchaApiClient(http));
    var editor = new ReviewRatingEditor(model);
    Button[] Buttons() => editor.GetVisualTreeDescendants().OfType<Button>().ToArray();
    Buttons()[4].SendClicked();
    var enabled = new TaskCompletionSource<Microsoft.Maui.IView[]>(TaskCreationOptions.RunContinuationsAsynchronously);
    editor.PropertyChanged += (_, change) =>
    {
      // Capture the exact transition, before the save continuation can do any more rendering.
      if (change.PropertyName == nameof(editor.IsEnabled) && editor.IsEnabled)
        enabled.TrySetResult(editor.Children.ToArray());
    };
    Buttons()[10].SendClicked();
    try
    {
      await PageTestWait.WaitUntilAsync(() => model.Saving);
      Assert.True(Assert.Single(editor.Children.OfType<ActivityIndicator>()).IsRunning);
      Assert.False(editor.IsEnabled);
    }
    finally { handler.Response.SetResult(new(HttpStatusCode.NoContent)); }
    await PageTestWait.WaitUntilAsync(() => enabled.Task.IsCompleted);
    var children = await enabled.Task;
    Assert.Empty(children.OfType<ActivityIndicator>());
    Assert.False(Assert.Single(children.OfType<Button>()).IsEnabled);
  }

  [Fact]
  public async Task RatingQuotaPreservesStarsAndShowsTheDeadlineOrFallbackBeforeRetry()
  {
    PrepareCollapseResources();
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var scope = UiCopy.PushLocalization(new UiLocalization(controller));
    using var version = new UiLocaleVersion(controller);
    Application.Current!.Resources["UiLocaleVersion"] = version;
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post;
    var session = new SessionStore(new(new User(post.CreatedById!, "author")));
    using var handler = new RecordingHandler([
        new("""{"code":"CONTRIBUTION_QUOTA_EXCEEDED","retry_after_seconds":420}""", HttpStatusCode.TooManyRequests),
        new("""{"code":"CONTRIBUTION_QUOTA_EXCEEDED"}""", HttpStatusCode.TooManyRequests),
        new("", HttpStatusCode.NoContent),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = new ReviewRatingEdits(post, session, new VouchaApiClient(http));
    var editor = new ReviewRatingEditor(model);
    editor.Resources[UiMessageKey.SharedContributionRetryLater.Value] =
        UiLocalization.English.Localize(UiMessageKey.SharedContributionRetryLater);
    Button[] Buttons() => editor.GetVisualTreeDescendants().OfType<Button>().ToArray();
    string? LastLabel() => editor.GetVisualTreeDescendants().OfType<Label>().Last().Text;
    Buttons()[4].SendClicked();
    Buttons()[5].SendClicked();
    var earliest = DateTimeOffset.UtcNow.AddSeconds(420);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => editor.IsEnabled && model.RetryAt.HasValue);
    var deadline = Assert.IsType<DateTimeOffset>(model.RetryAt);
    Assert.InRange(deadline, earliest, DateTimeOffset.UtcNow.AddSeconds(420));
    var wait = deadline.ToLocalTime().ToString("G", UiCopy.CurrentLocalization.Culture);
    Assert.Equal($"You can try again after {wait}.", LastLabel());
    controller.ApplySavedLocale("es");
    var spanishWait = deadline.ToLocalTime().ToString("G", UiCopy.CurrentLocalization.Culture);
    Assert.Equal($"Puedes volver a intentarlo después de {spanishWait}.", LastLabel());
    Assert.Equal(deadline, model.RetryAt);
    Assert.Single(handler.Requests);
    controller.ApplySavedLocale("en");
    Assert.Equal("★", Buttons()[4].Text);
    Assert.Equal("☆", Buttons()[6].Text);
    Assert.True(Buttons()[10].IsEnabled);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => editor.IsEnabled && handler.Requests.Count == 2);
    Assert.Null(model.RetryAt);
    Assert.Equal("Please try again later.", LastLabel());
    Assert.Equal("★", Buttons()[4].Text);
    Assert.True(Buttons()[10].IsEnabled);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => editor.IsEnabled && handler.Requests.Count == 3);
    Assert.False(Buttons()[10].IsEnabled);
    Assert.Single(handler.Requests.Select(r => r.Body).Distinct());
  }

  [Fact]
  public async Task BookmarkRefreshKeepsTheDraftAndItsOriginalRatings()
  {
    PrepareCollapseResources();
    PostResponse Detail() => JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!;
    var first = Detail();
    var service = new ThreadService(first, Response([]), Response([])) { NextRoot = Detail() };
    var session = new SessionStore(new(new User(first.Post.CreatedById!, "author")));
    var thread = new CommentThreadViewModel(service, first.Post.Id, first.Post.CreatedById);
    var binding = new PostDetailPageBinding(thread, session);
    using var handler = new RecordingHandler("", HttpStatusCode.NoContent);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = new PostDetailPage { BindingContext = binding };
    var host = page.FindByName<ContentView>("RatingHost");
    var ratings = new ReviewRatingHost(host, session, new VouchaApiClient(http));
    Button[] Buttons() => host.GetVisualTreeDescendants().OfType<Button>().ToArray();
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    ratings.Show(binding.RootRow);
    Buttons()[4].SendClicked();
    Assert.True(Buttons()[10].IsEnabled);

    await thread.ToggleSavePostAsync(first.Post.Id, false, TestContext.Current.CancellationToken);
    binding.RefreshRows();
    Assert.NotSame(first.Post, binding.RootRow!.Post);
    ratings.Show(binding.RootRow);
    Assert.True(Buttons()[10].IsEnabled);
    Assert.Equal("★", Buttons()[4].Text);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => handler.RequestBody is not null);
    using var json = JsonDocument.Parse(handler.RequestBody!);
    Assert.Equal(4, json.RootElement.GetProperty("expected_ratings")[0].GetProperty("rating").GetInt32());
    Assert.Equal(5, json.RootElement.GetProperty("ratings")[0].GetProperty("rating").GetInt32());
  }

  [Fact]
  public async Task ChangedScoreRequiresAChoiceAndLosingAccessClearsTheDraft()
  {
    PrepareCollapseResources();
    var detail = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!;
    var session = new SessionStore(new(new User(detail.Post.CreatedById!, "author")));
    var thread = new CommentThreadViewModel(new ThreadService(detail, Response([]), Response([])), detail.Post.Id);
    var binding = new PostDetailPageBinding(thread, session);
    await binding.LoadAsync(cancellationToken: TestContext.Current.CancellationToken);
    var row = Assert.IsType<PostDetailPageRow>(binding.RootRow);
    var page = new PostDetailPage { BindingContext = binding };
    var host = page.FindByName<ContentView>("RatingHost");
    using var http = new HttpClient(new RecordingHandler([])) { BaseAddress = new Uri("https://api.test") };
    var ratings = new ReviewRatingHost(host, session, new VouchaApiClient(http));
    Button[] Buttons() => host.GetVisualTreeDescendants().OfType<Button>().ToArray();
    ratings.Show(row);
    Buttons()[4].SendClicked();
    ratings.Show(null);
    Assert.Null(host.Content);
    var topics = row.Post.ReviewTopicRatings!;
    var changed = row with { Post = row.Post with { ReviewTopicRatings = [topics[0] with { Rating = 3 }, topics[1]] } };
    ratings.Show(changed);
    Assert.Contains(host.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Rating: 3");
    Assert.Equal("★", Buttons()[4].Text);
    Assert.False(Buttons()[10].IsEnabled);
    Buttons()[4].SendClicked();
    Assert.True(Buttons()[10].IsEnabled);

    ratings.Show(changed with { CanEdit = false });
    Assert.Null(host.Content);
    ratings.Show(changed);
    Assert.Equal("☆", Buttons()[4].Text);
    Assert.False(Buttons()[10].IsEnabled);
    session.SetCurrent(SessionSnapshot.Anonymous);
    ratings.Show(changed);
    Assert.Null(host.Content);
  }

  [Fact]
  public async Task ConflictReadFailureOffersRefreshInsteadOfAnotherWrite()
  {
    PrepareCollapseResources();
    Application.Current!.Resources["native.dotnet.common.refresh"] = "Refresh";
    Application.Current.Resources["native.swift.common.save"] = "Save";
    var detail = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!;
    var post = detail.Post;
    var topics = post.ReviewTopicRatings!;
    var fresh = detail with { Post = post with { ReviewTopicRatings = [topics[0] with { Rating = 3 }, topics[1]] } };
    using var handler = new RecordingHandler([
      new("{}", HttpStatusCode.Conflict), new("{}", HttpStatusCode.ServiceUnavailable),
      new(JsonSerializer.Serialize(fresh, VouchaApiJson.Options)),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new SessionStore(new(new User(post.CreatedById!, "author")));
    var page = new PostDetailPage();
    var host = page.FindByName<ContentView>("RatingHost");
    var editor = new ReviewRatingEditor(new ReviewRatingEdits(post, session, new VouchaApiClient(http)));
    host.Content = editor;
    Button[] Buttons() => host.GetVisualTreeDescendants().OfType<Button>().ToArray();
    Buttons()[4].SendClicked();
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => editor.IsEnabled);
    Assert.Equal("Refresh", Buttons()[10].Text);
    Assert.Equal("★", Buttons()[4].Text);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => editor.IsEnabled);
    Assert.Equal("Save", Buttons()[10].Text);
    Assert.Equal([HttpMethod.Put, HttpMethod.Get, HttpMethod.Get], handler.Requests.Select(r => r.Method));
    Assert.Contains(host.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Rating: 3");
    Assert.False(Buttons()[10].IsEnabled);
    Buttons()[4].SendClicked();
    Assert.True(Buttons()[10].IsEnabled);
  }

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
    var editor = new ReviewRatingEditor(model);
    host.Content = editor;
    Button[] Buttons() => host.GetVisualTreeDescendants().OfType<Button>().ToArray();
    Assert.False(Buttons()[10].IsEnabled);
    Buttons()[4].SendClicked();
    Buttons()[5].SendClicked();
    Assert.True(Buttons()[10].IsEnabled);
    Buttons()[10].SendClicked();
    await PageTestWait.WaitUntilAsync(() => editor.IsEnabled);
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
