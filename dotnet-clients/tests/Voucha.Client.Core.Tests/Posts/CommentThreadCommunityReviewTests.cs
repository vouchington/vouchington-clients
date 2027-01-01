using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tags;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

/// <summary>Community posts visible to an author or moderator outside the public discussion.</summary>
public sealed class CommentThreadCommunityReviewTests
{
  [Theory]
  [InlineData("pending_approval")]
  [InlineData("automod_held")]
  [InlineData("a_later_state")]
  public async Task AnUnpublishedPostLoadsWithoutItsRefusedDiscussion(string state)
  {
    var (viewModel, _) = Thread(Ok(Detail(state)), Missing());

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal(state, viewModel.CommunityReviewState);
    Assert.True(viewModel.IsRootUnpublished);
    Assert.Equal("root-1", viewModel.RootPost?.Id);
    Assert.Null(viewModel.RootPost?.CanLock);
    Assert.Empty(viewModel.Comments);
    Assert.False(viewModel.HasMoreDescendants);
    Assert.Equal(LoadState.Loaded, viewModel.State);
  }

  [Fact]
  public async Task APermalinkIntoAnUnpublishedPostShowsThePostAlone()
  {
    var (viewModel, _) = Thread(Ok(Detail("automod_held")), Missing(), Missing());

    await viewModel.LoadPermalinkAsync("comment-1", TestContext.Current.CancellationToken);

    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.Empty(viewModel.AncestorPosts);
    Assert.False(viewModel.IsPermalinkLoading);
  }

  [Fact]
  public async Task APublishedPostWithoutTheFieldKeepsItsDiscussion()
  {
    var (viewModel, _) = Thread(Ok(Detail(null)), Ok(Descendants));

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Null(viewModel.CommunityReviewState);
    Assert.Equal("comment-1", Assert.Single(viewModel.Comments).Id);
  }

  [Fact]
  public async Task AnEditThatLeavesThePostWaitingKeepsItsState()
  {
    var (viewModel, handler) = Thread(
        Ok(Detail("pending_approval")), Missing(), Ok(Saved), Ok(Detail("pending_approval", "Edited")));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    await viewModel.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Equal("pending_approval", viewModel.CommunityReviewState);
    Assert.Equal("Edited", viewModel.RootPost?.Markdown);
    Assert.Equal(4, handler.Requests.Count);
  }

  [Fact]
  public async Task AnEditThatPublishesThePostBringsItsDiscussionBack()
  {
    var (viewModel, _) = Thread(
        Ok(Detail("pending_approval")), Missing(), Ok(Saved), Ok(Detail(null, "Edited")), Ok(Descendants));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    await viewModel.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Null(viewModel.CommunityReviewState);
    Assert.Equal("Edited", viewModel.RootPost?.Markdown);
    Assert.Equal("comment-1", Assert.Single(viewModel.Comments).Id);
  }

  [Theory]
  [InlineData(HttpStatusCode.NotFound)]
  [InlineData(HttpStatusCode.InternalServerError)]
  public async Task AFailedDiscussionLoadKeepsThePublishedPostAndOffersARetry(HttpStatusCode status)
  {
    var (viewModel, _) = Thread(
        Ok(Detail("pending_approval")), Missing(), Ok(Saved), Ok(Detail(null, "Edited")),
        new RecordedResponse("{}", status), Ok(Descendants));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    await viewModel.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Equal("Edited", viewModel.RootPost?.Markdown);
    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.True(viewModel.HasMoreDescendants);
    Assert.True(viewModel.HasDescendantPaginationError);

    await viewModel.LoadMoreDescendantsAsync(TestContext.Current.CancellationToken);

    Assert.Equal("comment-1", Assert.Single(viewModel.Comments).Id);
  }

  [Fact]
  public async Task AnEditThatHoldsAPublishedPostHidesItsDiscussion()
  {
    var (viewModel, _) = Thread(
        Ok(Detail(null)), Ok(Descendants), Ok(Saved), Ok(Detail("automod_held", "Edited")));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    await viewModel.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Equal("automod_held", viewModel.CommunityReviewState);
    Assert.Empty(viewModel.Comments);
  }

  [Fact]
  public async Task APostRemovedAfterAnEditLeavesTheScreen()
  {
    var (viewModel, _) = Thread(Ok(Detail("pending_approval")), Missing(), Ok(Saved), Missing());
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    await viewModel.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Null(viewModel.RootPost);
    Assert.Null(viewModel.CommunityReviewState);
    Assert.Equal(LoadState.Error, viewModel.State);
    Assert.True(viewModel.HasError);
  }

  [Theory]
  [InlineData(HttpStatusCode.OK)]
  [InlineData(HttpStatusCode.InternalServerError)]
  [InlineData(HttpStatusCode.Gone)]
  [InlineData(HttpStatusCode.Forbidden)]
  [InlineData(HttpStatusCode.Unauthorized)]
  public async Task CommunityTextEditsKeepDraftScoresOnlyWhileTheAuthorRetainsAccess(HttpStatusCode status)
  {
    var review = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.author-review.ratings"), VouchaApiJson.Options)!.Post with
    {
      Id = "root-1",
      CommunityId = "community-1",
      CreatedById = "user-1",
    };
    var saved = review with { Markdown = "Edited", ReviewTopicRatings = null, CanEditContent = null };
    var (thread, handler) = Thread(
        Ok(JsonSerializer.Serialize(new { post = review }, VouchaApiJson.Options)), Ok(Descendants),
        Ok(JsonSerializer.Serialize(new { post = saved }, VouchaApiJson.Options)), new RecordedResponse("", status));
    await thread.LoadAsync(TestContext.Current.CancellationToken);
    var session = new DeletionSessionStore();
    session.Change("user-1", 1);
    var draft = new ReviewRatingEdits(thread.RootPost!, session, Client(handler));
    var topicId = draft.Ratings[0].TopicId;
    draft.Select(topicId, 5);
    Assert.True(draft.CanSave);

    await thread.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Equal(4, handler.Requests.Count);
    if (status is HttpStatusCode.Gone or HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized)
    {
      Assert.Null(thread.RootPost);
      Assert.Empty(thread.Comments);
      Assert.True(thread.HasError);
      return;
    }
    Assert.Equal("Edited", thread.RootPost?.Markdown);
    Assert.True(draft.TryRefresh(thread.RootPost!));
    Assert.Equal(5, draft.Value(topicId));
    Assert.True(draft.CanSave);
  }

  [Theory]
  [InlineData("", true)]
  [InlineData(", \"proof_verified\": false", false)]
  public async Task FailedEditRefreshKeepsVerificationOnlyWhenTheWriteOmitsIt(string verification, bool expected)
  {
    var detail = Post("Body", ", \"can_edit_content\": true, \"proof_verified\": true");
    var saved = Post("Edited", verification);
    var (thread, handler) = Thread(
        Ok($$"""{ "post": {{detail}} }"""), Ok(Descendants),
        Ok($$"""{ "post": {{saved}} }"""), new RecordedResponse("{}", HttpStatusCode.InternalServerError));
    await thread.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(thread.RootPost?.ProofVerified);

    await thread.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Equal(4, handler.Requests.Count);
    Assert.Equal("Edited", thread.RootPost?.Markdown);
    Assert.Equal(expected, thread.RootPost?.ProofVerified);
  }

  [Fact]
  public async Task LateEditReadKeepsNewerProofRemovalAndAppliesOtherPostChanges()
  {
    var token = TestContext.Current.CancellationToken;
    var verified = Post("Body", ", \"proof_verified\": true");
    var older = Post("Rendered edit", ", \"proof_verified\": true");
    using var gate = new PausedDetailRead(new RecordingHandler([
        Ok($$"""{ "post": {{verified}} }"""), Ok(Descendants),
        Ok(ApiFixtureLoader.LoadResponse("native.posts.author-proof.attached")),
        Ok(Saved), Ok($$"""{ "post": {{older}} }"""),
        new("", HttpStatusCode.NoContent), Ok(ApiFixtureLoader.LoadResponse("native.posts.author-proof.requested")),
    ]));
    using var http = new HttpClient(gate) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http);
    var service = new ApiPostsService(client);
    var thread = new CommentThreadViewModel(service, service, "root-1", "user-1");
    await thread.LoadAsync(token);
    var session = new DeletionSessionStore();
    session.Change("user-1", 1);
    var proof = Assert.IsType<AuthorProofViewModel>(AuthorProofViewModel.ForPost(thread.RootPost, session, client));
    await proof.LoadAsync();
    var edit = thread.EditAsync("root-1", "Edited", token);
    await gate.Started.Task.WaitAsync(token);
    try
    {
      await proof.RemoveAsync(() => Task.FromResult(true));
      Assert.True(thread.ApplyProofVerification(proof));
      Assert.False(thread.RootPost?.ProofVerified);
    }
    finally { gate.Resume.SetResult(); }

    await edit.WaitAsync(token);
    Assert.Equal("Rendered edit", thread.RootPost?.Markdown);
    Assert.False(thread.RootPost?.ProofVerified);
  }

  private sealed class PausedDetailRead(HttpMessageHandler inner) : DelegatingHandler(inner)
  {
    private int detailReads;
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Resume { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var response = await base.SendAsync(request, cancellationToken);
      if (request.Method == HttpMethod.Get && request.RequestUri?.AbsolutePath == "/api/v1/posts/root-1"
          && ++detailReads == 2)
      {
        Started.SetResult();
        await Resume.Task.WaitAsync(cancellationToken);
      }
      return response;
    }
  }

  [Fact]
  public async Task AFailedSecondReadKeepsTheSavedEdit()
  {
    var (viewModel, _) = Thread(
        Ok(Detail("pending_approval")),
        Missing(),
        Ok(Saved),
        new RecordedResponse("{}", HttpStatusCode.InternalServerError));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    await viewModel.EditAsync("root-1", "Edited", TestContext.Current.CancellationToken);

    Assert.Equal("Edited", viewModel.RootPost?.Markdown);
    Assert.True(viewModel.RootPost?.CanEditContent);
    Assert.True(viewModel.RootPost?.CanDelete);
    Assert.Equal("pending_approval", viewModel.CommunityReviewState);
    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.False(viewModel.HasError);
  }

  [Theory]
  [InlineData("pending-approval", "pending_approval", "Waiting for approval")]
  [InlineData("automod-held", "automod_held", "Held by automod")]
  public async Task TheAuthorsPostDetailSaysWhyItIsHidden(string fixture, string state, string title)
  {
    var (viewModel, _) = Thread(
        new RecordedResponse(ApiFixtureLoader.LoadResponse($"native.posts.author-community-review.{fixture}")),
        Missing());

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Equal(state, viewModel.CommunityReviewState);
    Assert.True(viewModel.RootPost?.CanDelete);
    Assert.Null(viewModel.RootPost?.CanLock);
    var keys = CommunityReviewNotice.KeysFor(state);
    Assert.Equal(title, UiLocalization.English.Localize(keys.Title));
    Assert.NotEmpty(UiLocalization.English.Localize(keys.Description));
  }

  [Theory]
  [InlineData("native.posts.author-community-review.community-rejected", "community_rejected", "Off topic for this community.")]
  [InlineData("native.posts.moderator-removed-community-post", "community_removed", null)]
  public async Task ReadOnlyCommunityPostsRefuseActionsEvenFromPreviouslyVisibleControls(
      string fixture, string state, string? reason)
  {
    var (model, handler) = Thread(Ok(ApiFixtureLoader.LoadResponse(fixture)), Missing());
    var cancellation = TestContext.Current.CancellationToken;
    await model.LoadAsync(cancellation);

    Assert.Equal(state, model.CommunityReviewState);
    Assert.Equal(reason, model.CommunityRejectionReason);
    Assert.True(model.IsRootReadOnly);
    Assert.NotEmpty(UiLocalization.English.Localize(CommunityReviewNotice.KeysFor(state).Description));
    var id = model.RootPostId;
    await model.VotePostAsync(id, ElectionVoteChoice.Like, cancellation);
    await model.ToggleSavePostAsync(id, false, cancellation);
    Assert.False(await model.ReplyAsync(id, "Reply", cancellationToken: cancellation));
    await model.EditAsync(id, "Edit", cancellation);
    await model.DeleteAsync(id, cancellation);
    await model.ReportAsync(id, "Report", cancellationToken: cancellation);
    await model.LockAsync(id, cancellation);
    await model.UnlockAsync(id, cancellation);
    Assert.Equal(2, handler.Requests.Count);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ASecondDeleteRequiresARefreshedPostAndFreshConfirmation(bool conflict)
  {
    var token = TestContext.Current.CancellationToken;
    var removed = Post("Body", ", \"can_delete\": true, \"removed_from_community\": true");
    var (model, handler) = Thread(
        Ok(Detail(null)), Ok(Descendants),
        conflict ? new RecordedResponse("{}", HttpStatusCode.Conflict)
            : Ok(ApiFixtureLoader.LoadResponse("native.moderation.delete-post.removed-from-community")),
        Ok($$"""{ "post": {{removed}} }"""), Ok(Descendants),
        Ok(ApiFixtureLoader.LoadResponse("native.moderation.delete-post.deleted")), Missing(), Missing());
    await model.LoadAsync(token);

    if (conflict)
    {
      await Assert.ThrowsAsync<VouchaApiException>(() => model.DeleteAsync("root-1", token));
    }
    else
    {
      Assert.Equal(PostDeletionOutcome.RemovedFromCommunity, await model.DeleteAsync("root-1", token));
    }
    Assert.True(model.WasRemoved("root-1"));
    Assert.Null(await model.DeleteAsync("root-1", false, token));
    Assert.Equal(5, handler.Requests.Count);
    Assert.Equal(PostDeletionOutcome.Deleted, await model.DeleteAsync("root-1", true, token));
    Assert.Equal("/api/v1/posts/root-1?expected_removed=true", handler.Requests[5].PathAndQuery);
  }

  [Fact]
  public void AnUnknownStateReadsAsWaitingForApproval() => Assert.Equal(
      CommunityReviewNotice.KeysFor("pending_approval"), CommunityReviewNotice.KeysFor("a_later_state"));

  [Theory]
  [InlineData("automod_held", false)]
  [InlineData("community_rejected", false)]
  [InlineData("community_removed", false)]
  [InlineData(null, true)]
  public async Task TagVotingFollowsTheReviewState(string? state, bool showVoting)
  {
    var handler = new RecordingHandler([
        Ok(Detail(state)),
        Ok("""{ "results": [], "page_info": { "has_next_page": false }, "entity_relations": {} }"""),
    ]);
    var viewModel = new TagManagementViewModel(Client(handler));
    viewModel.SetContext(new TagManagementRouteContext("post", "root-1", "topic"));

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Null(viewModel.ErrorMessage);
    Assert.Equal(showVoting, viewModel.ShowVoting);
    var readOnly = state is "community_rejected" or "community_removed";
    Assert.Equal(!readOnly, viewModel.ShowTagSearch);
    if (readOnly)
    {
      await viewModel.AddTagAsync("topic-1", TestContext.Current.CancellationToken);
      await viewModel.VoteRelationAsync("relation-1", null, TestContext.Current.CancellationToken);
      Assert.Equal(2, handler.Requests.Count);
    }
  }

  private static (CommentThreadViewModel ViewModel, RecordingHandler Handler) Thread(params RecordedResponse[] responses)
  {
    var handler = new RecordingHandler(responses);
    var service = new ApiPostsService(Client(handler));
    return (new CommentThreadViewModel(service, service, "root-1", "user-1"), handler);
  }

  private static VouchaApiClient Client(RecordingHandler handler) =>
      new(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });

  private static RecordedResponse Ok(string body) => new(body);

  private static RecordedResponse Missing() => new("""{ "message": "Post not found" }""", HttpStatusCode.NotFound);

  private static string Post(string markdown, string permissions) =>
      $$"""
      {
        "id": "root-1", "post_type": "discussion", "title": "Root", "markdown": "{{markdown}}",
        "created_by_id": "user-1", "community_id": "community-1", "privacy": "public"{{permissions}}
      }
      """;

  private static string Detail(string? state, string markdown = "Body")
  {
    var field = state is null ? string.Empty : $", \"community_review_state\": \"{state}\"";
    return $$"""{ "post": {{Post(markdown, ", \"can_edit_content\": true, \"can_delete\": true")}}{{field}} }""";
  }

  // The write reply carries no viewer permissions.
  private static string Saved => $$"""{ "post": {{Post("Edited", string.Empty)}} }""";

  private const string Descendants =
      """
      {
        "results": [{ "__entity_type": "post", "id": "comment-1" }],
        "page_info": { "has_next_page": false },
        "posts": {
          "comment-1": {
            "id": "comment-1", "post_type": "comment", "markdown": "Reply", "created_by_id": "user-2",
            "parent_post_id": "root-1", "root_post_id": "root-1"
          }
        }
      }
      """;
}
