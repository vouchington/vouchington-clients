using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Tags;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

/// <summary>The author's community post while it waits for approval or is held by automod.</summary>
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

  [Fact]
  public void AnUnknownStateReadsAsWaitingForApproval() => Assert.Equal(
      CommunityReviewNotice.KeysFor("pending_approval"), CommunityReviewNotice.KeysFor("a_later_state"));

  [Theory]
  [InlineData("automod_held", false)]
  [InlineData(null, true)]
  public async Task TagVotingFollowsTheReviewState(string? state, bool showVoting)
  {
    var client = Client(new RecordingHandler([
        Ok(Detail(state)),
        Ok("""{ "results": [], "page_info": { "has_next_page": false }, "entity_relations": {} }"""),
    ]));
    var viewModel = new TagManagementViewModel(client);
    viewModel.SetContext(new TagManagementRouteContext("post", "root-1", "topic"));

    await viewModel.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Null(viewModel.ErrorMessage);
    Assert.Equal(showVoting, viewModel.ShowVoting);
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
