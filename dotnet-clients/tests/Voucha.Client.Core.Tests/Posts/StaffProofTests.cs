using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class StaffProofTests
{
  private static readonly User Admin = new("admin", "admin", Roles: ["administrator"]);
  private static Post Post => StaffProofHandler.Post;

  [Fact]
  public void OnlyActiveAdministratorsMayReviewNonDeletedRootPosts()
  {
    using var http = new HttpClient();
    var client = new VouchaApiClient(http);
    var session = new StaffSession();
    foreach (var viewer in new User?[] { null, Admin with { Roles = ["moderator"] }, Admin with { SuspendedAt = DateTimeOffset.UnixEpoch } })
    {
      session.Current = new(viewer);
      Assert.Null(StaffProofViewModel.ForPost(Post, session, client));
    }
    session.Current = new(Admin);
    foreach (var post in new[] { Post with { PostType = "comment" }, Post with { PostType = "topic_recommendation" },
        Post with { DeletedAt = DateTimeOffset.UnixEpoch }, Post with { PlaceholderState = "deleted" } })
      Assert.Null(StaffProofViewModel.ForPost(post, session, client));
    var current = Post;
    var model = StaffProofViewModel.ForPost(current, session, client)!;
    Assert.Equal([5, 3], model.Ratings.Select(r => r.Rating));
    Assert.True(model.Matches(current));
    Assert.False(model.Matches(current with { ReviewTopicRatings = [] }));
    model.Close();
    Assert.False(model.Active);
    Assert.Empty(model.Ratings);
  }

  [Theory]
  [InlineData(100, false)]
  [InlineData(101, true)]
  public async Task ExperienceFactsIncludeNestedTemplateFields(int spend, bool needsRefresh)
  {
    const string detail = """
        {"topic_ids":["70000000-0000-7000-8000-000000005614"],"currency":"usd","credit_limit":{"amount":500,"currency":"usd"},
         "bonus_requirements":"Pay <twice>","result":null,"cards_opened_24m":2,"existing_relationship":true,
         "application_method":"phone","stated_income_range":{"minimum":{"amount":100,"currency":"usd"},"maximum":null}}
        """;
    var data = JsonSerializer.SerializeToNode(Post with
    {
      PostType = "experience",
      ExperienceTemplateKey = "credit_card",
      ReviewTopicRatings = [],
    }, VouchaApiJson.Options)!;
    data["structured_data"] = JsonNode.Parse(detail);
    data["structured_data"]!["stated_income_range"]!["minimum"]!["amount"] = spend;
    var post = data.Deserialize<Post>(VouchaApiJson.Options)!;
    using var handler = new StaffProofHandler();
    var original = ApiFixtureLoader.LoadResponse("web.topics.show.default");
    var named = original.Replace("topic-1", "70000000-0000-7000-8000-000000005614", StringComparison.Ordinal);
    handler.TopicResponse = named;
    var status = JsonNode.Parse(handler.Status)!;
    status["proofFacts"] = $"[{detail},[],\"credit_card\"]";
    handler.Status = status.ToJsonString();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = StaffProofViewModel.ForPost(post, new StaffSession(), new VouchaApiClient(http))!;
    await model.LoadAsync();
    Assert.True(model.MayVerify);
    Assert.Equal(needsRefresh, model.NeedsRefresh);
    var lines = model.Experience.Select(text => UiLocalization.English.Resolve(text)).ToArray();
    Assert.Contains(lines, line => line.Contains("5 USD", StringComparison.Ordinal));
    Assert.Contains(lines, line => line.Contains("Pay <twice>", StringComparison.Ordinal));
    Assert.Contains(lines, line => line.Contains("Test Topic", StringComparison.Ordinal));
    foreach (var response in new[] { original, named.Replace("Test Topic", " ", StringComparison.Ordinal), null })
    {
      handler.TopicResponse = response;
      await model.LoadAsync();
      Assert.Empty(model.Experience);
      Assert.False(model.MayVerify);
      Assert.Equal(UiMessageKey.SharedProofLoadFailed, model.Message);
    }
    handler.TopicResponse = named;
    model.Close();
    Assert.Empty(model.Experience);
    data["structured_data"]!["unknown_claim"] = true;
    var unsupported = StaffProofViewModel.ForPost(data.Deserialize<Post>(VouchaApiJson.Options)!, new StaffSession(), new VouchaApiClient(http))!;
    await unsupported.LoadAsync();
    Assert.False(unsupported.MayVerify);
  }

  [Fact]
  public async Task SessionChangeDuringTopicLookupStopsReviewBeforeNextTopic()
  {
    const string first = "70000000-0000-7000-8000-000000005614";
    const string second = "70000000-0000-7000-8000-000000005615";
    var post = Post with { PostType = "experience", StructuredData = new(TopicIds: [first, second]) };
    var session = new StaffSession();
    var arrived = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var handler = new StaffProofHandler
    {
      TopicResponse = ApiFixtureLoader.LoadResponse("web.topics.show.default").Replace("topic-1", first, StringComparison.Ordinal),
      BeforeTopicResponse = token =>
      {
        arrived.TrySetResult();
        return release.Task.WaitAsync(token);
      },
    };
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = StaffProofViewModel.ForPost(post, session, new VouchaApiClient(http))!;
    var load = model.LoadAsync();
    try
    {
      await arrived.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
      session.Current = new(Admin) { NativeSessionEpoch = 1 };
    }
    finally
    {
      release.TrySetResult();
      await load;
    }

    Assert.Empty(model.Experience);
    Assert.False(model.MayVerify);
    await model.VerifyAsync(() => Task.CompletedTask);
    Assert.DoesNotContain($"/api/v1/topics/{second}", handler.Paths);
    Assert.Null(handler.Verification);
  }

  [Fact]
  public async Task VerifyUsesOnlySavedTokenBoundToMatchingDisplayedRatings()
  {
    using var handler = new StaffProofHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = StaffProofViewModel.ForPost(Post, new StaffSession(), new VouchaApiClient(http))!;
    await model.LoadAsync();
    Assert.True(model.CanDownload);
    Assert.False(model.CanVerify);
    await model.VerifyAsync(() => Task.CompletedTask);
    Assert.Single(handler.Paths);
    await model.DownloadAsync((_, _) => Task.FromResult(false));
    Assert.False(model.CanVerify);
    await model.DownloadAsync((data, current) => Task.FromResult(current() && data.SequenceEqual(handler.File)));
    Assert.True(model.CanVerify);
    var refresh = 0;
    await model.VerifyAsync(() => { refresh++; return Task.CompletedTask; });
    Assert.Equal(1, refresh);
    Assert.Equal("{\"proofId\":\"" + StaffProofHandler.Token + "\"}", handler.Verification);
    Assert.Contains($"/api/v1/posts/{Post.Id}/proof/file", handler.Paths);
    Assert.Contains($"/api/v1/posts/{Post.Id}/proof/verify", handler.Paths);
    Assert.False(model.CanVerify);
  }

  [Theory]
  [InlineData("large")]
  [InlineData("missing")]
  [InlineData("stale")]
  [InlineData("empty")]
  public async Task InvalidOrUnboundDownloadsNeverReachDestination(string reason)
  {
    using var handler = new StaffProofHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var model = StaffProofViewModel.ForPost(Post, new StaffSession(), new VouchaApiClient(http))!;
    await model.LoadAsync();
    if (reason == "large") handler.File = new byte[1024 * 1024 + 1];
    if (reason == "empty") handler.File = [];
    if (reason == "missing") handler.FileToken = null;
    if (reason == "stale") handler.FileToken = Guid.NewGuid().ToString();
    var saved = false;
    await model.DownloadAsync((_, _) => Task.FromResult(saved = true));
    Assert.False(saved);
    Assert.False(model.CanVerify);
    Assert.Equal(UiMessageKey.SharedProofLoadFailed, model.Message);
    Assert.Null(model.Status);
  }

  [Theory]
  [InlineData("preview")]
  [InlineData("ratings")]
  [InlineData("own")]
  [InlineData("epoch")]
  [InlineData("replaced")]
  [InlineData("changed")]
  [InlineData("invalid")]
  public async Task FactOrSessionChangesInvalidateDownloadBeforeVerification(string change)
  {
    using var handler = new StaffProofHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new StaffSession();
    var post = change switch
    {
      "ratings" => Post with { ReviewTopicRatings = [] },
      "own" => Post with { CreatedById = Admin.Id },
      _ => Post,
    };
    var model = StaffProofViewModel.ForPost(post, session, new VouchaApiClient(http))!;
    await model.LoadAsync();
    Assert.Equal(change == "ratings", model.NeedsRefresh);
    await model.DownloadAsync((_, current) =>
    {
      if (change == "epoch") session.Current = new(Admin) { NativeSessionEpoch = 1 };
      return Task.FromResult(current());
    });
    if (change == "preview") model.RejectPreview();
    if (change == "replaced") handler.Status = handler.Status.Replace(StaffProofHandler.Token, Guid.NewGuid().ToString(), StringComparison.Ordinal);
    if (change == "changed") handler.Status = handler.Status.Replace("5546", "5547", StringComparison.Ordinal);
    if (change == "invalid") handler.Status = handler.Status.Replace("[null", "broken", StringComparison.Ordinal);
    await model.VerifyAsync(() => Task.CompletedTask);
    Assert.Null(handler.Verification);
    Assert.False(model.CanVerify);
  }

  private sealed class StaffSession : ISessionStore
  {
    public SessionSnapshot Current { get; set; } = new(Admin);
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
