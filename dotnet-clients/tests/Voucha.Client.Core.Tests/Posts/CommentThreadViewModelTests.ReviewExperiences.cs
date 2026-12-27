using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed partial class CommentThreadViewModelTests
{
  private static PostResponse EditableReview => JsonSerializer.Deserialize<PostResponse>(
      ApiFixtureLoader.LoadResponse("native.posts.review-editable-experiences"), VouchaApiJson.Options)!;

  private static async Task<CommentThreadViewModel> ReviewThread(ReviewExperienceStub stub, PostResponse detail)
  {
    var reads = new RecordingPostsService { RootResponse = detail, DescendantsResponse = MakeThreadResponse() };
    var model = new CommentThreadViewModel(reads, stub.Service(), detail.Post.Id, "user-1");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    return model;
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ReviewExperienceEditDistinguishesClearedSelectionFromBodyOnly(bool clear)
  {
    using var stub = new ReviewExperienceStub();
    var detail = EditableReview;
    var model = await ReviewThread(stub, detail);
    var picker = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    var saved = Assert.Single(picker.Choices);
    Assert.True(saved.IsSelected);
    Assert.Equal("Applied", saved.Title);
    picker.SetSelected(saved.Id, false);
    Assert.False(Assert.Single(picker.Choices).IsSelected);
    if (!clear) picker.SetSelected(saved.Id, true);

    await model.EditAsync(detail.Post.Id, "Edited", picker, TestContext.Current.CancellationToken);

    using var body = JsonDocument.Parse(Assert.Single(stub.Bodies));
    Assert.Equal("Edited", body.RootElement.GetProperty("markdown").GetString());
    Assert.Equal(clear, body.RootElement.TryGetProperty("review_experience_ids", out var ids));
    if (clear) Assert.Equal(0, ids.GetArrayLength());
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ReviewExperienceEditReservesHiddenLinksAndOnlySubmitsMatchingChoices(bool anonymous)
  {
    using var stub = new ReviewExperienceStub
    {
      Limits = """{"post_images_max":20,"review_experience_links_max_items":2,"copyright_claimant_targets_max":20,"follower_distribution_recipients_max":100}""",
    };
    var detail = EditableReview;
    var model = await ReviewThread(stub, detail with { Post = detail.Post with { IsAnonymous = anonymous } });
    var picker = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    var saved = Assert.Single(picker.Choices);
    const string candidate = "70000000-0000-7000-8000-000000005603";
    stub.Page(ReviewExperienceStub.Feed(null, (saved.Id, anonymous), (candidate, anonymous), ("other", !anonymous)));
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.Equal([saved.Id, candidate], picker.Choices.Select(item => item.Id));
    Assert.False(picker.Choices[1].CanChange);
    picker.SetSelected(candidate, true);
    Assert.Equal([saved.Id], picker.SubmittedIds);
    picker.SetSelected(saved.Id, false);
    picker.SetSelected(candidate, true);

    await model.EditAsync(detail.Post.Id, "Edited", picker, TestContext.Current.CancellationToken);

    using var body = JsonDocument.Parse(Assert.Single(stub.Bodies));
    Assert.Equal(candidate, Assert.Single(body.RootElement.GetProperty("review_experience_ids").EnumerateArray()).GetString());
  }

  [Fact]
  public async Task ReviewExperienceEditRequiresTheAuthorsCurrentReviewAndSession()
  {
    using var stub = new ReviewExperienceStub();
    var detail = EditableReview;
    var model = await ReviewThread(stub, detail);
    Assert.Null(model.BeginReviewEdit("comment", stub, UiLocalization.English));
    var picker = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    picker.AttachSession();
    stub.Current = new(new User("user-2", "other"));
    Assert.False(picker.IsAvailable);
    Assert.Empty(picker.Choices);
    Assert.Null(model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English));
    await model.EditAsync(detail.Post.Id, "Edited", picker, TestContext.Current.CancellationToken);
    picker.DetachSession();
    Assert.Empty(stub.Bodies);
  }

  [Fact]
  public async Task ReviewExperienceEditRefreshesLinkStateAndRejectsSupersededSelections()
  {
    using var stub = new ReviewExperienceStub();
    var detail = EditableReview;
    var reads = new RecordingPostsService { RootResponse = detail, DescendantsResponse = MakeThreadResponse() };
    var model = new CommentThreadViewModel(reads, stub.Service(), detail.Post.Id, "user-1");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var picker = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    picker.SetSelected(Assert.Single(picker.Choices).Id, false);
    reads.RootResponse = detail with { ReviewLinkedExperiences = [], ReviewEditableLinkedExperiences = [], ReviewSavedExperienceLinkCount = 1 };

    await model.EditAsync(detail.Post.Id, "Edited", picker, TestContext.Current.CancellationToken);

    Assert.Empty(model.ReviewLinkedExperiences!);
    Assert.Empty(model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!.Choices);
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        model.EditAsync(detail.Post.Id, "Old", picker, TestContext.Current.CancellationToken));
    Assert.Single(stub.Bodies);
  }

  [Fact]
  public async Task ReloadDuringEditRejectsTheStaleSubmissionWithALocalizedFailure()
  {
    using var stub = new ReviewExperienceStub();
    var detail = EditableReview;
    var reads = new RecordingPostsService { RootResponse = detail, DescendantsResponse = MakeThreadResponse() };
    var model = new CommentThreadViewModel(reads, stub.Service(), detail.Post.Id, "user-1");
    var cancellation = TestContext.Current.CancellationToken;
    await model.LoadAsync(cancellation);
    var picker = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    reads.RootResponse = detail with { ReviewEditableLinkedExperiences = [], ReviewSavedExperienceLinkCount = 0 };
    await model.ReloadAsync(cancellation);

    var failure = await Assert.ThrowsAsync<InvalidOperationException>(() =>
        model.EditAsync(detail.Post.Id, "Stale", picker, cancellation));

    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeSwiftModerationReportsReviewQueueUpdateFailed), failure.Message);
    Assert.Empty(stub.Bodies);
  }

  [Fact]
  public async Task ConcurrentEditCannotSupersedeTheSavedReviewLinks()
  {
    var cancellation = TestContext.Current.CancellationToken;
    var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    using var stub = new ReviewExperienceStub { PendingPatch = pending.Task };
    var detail = EditableReview;
    var reads = new RecordingPostsService { RootResponse = detail, DescendantsResponse = MakeThreadResponse() };
    var model = new CommentThreadViewModel(reads, stub.Service(), detail.Post.Id, "user-1");
    await model.LoadAsync(cancellation);
    var picker = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    picker.SetSelected(Assert.Single(picker.Choices).Id, false);
    var stale = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    reads.RootResponse = detail with { ReviewLinkedExperiences = [], ReviewEditableLinkedExperiences = [], ReviewSavedExperienceLinkCount = 0 };

    var saving = model.EditAsync(detail.Post.Id, "Saved", picker, cancellation);
    Assert.Single(stub.Bodies);
    stub.PendingPatch = null;
    await model.EditAsync(detail.Post.Id, "Concurrent", stale, cancellation);
    pending.SetResult();
    await saving;

    Assert.Empty(model.ReviewLinkedExperiences!);
    var refreshed = model.BeginReviewEdit(detail.Post.Id, stub, UiLocalization.English)!;
    Assert.Empty(refreshed.Choices);
    await Assert.ThrowsAsync<InvalidOperationException>(() =>
        model.EditAsync(detail.Post.Id, "Stale", stale, cancellation));
    Assert.Single(stub.Bodies);
    await model.EditAsync(detail.Post.Id, "Next", refreshed, cancellation);
    Assert.Equal(2, stub.Bodies.Count);
  }

  [Fact]
  public async Task ReviewExperienceEditNeverUsesPublicLinksAsEditableSelections()
  {
    using var stub = new ReviewExperienceStub();
    var detail = EditableReview;
    foreach (var root in new[]
    {
      detail with { ReviewEditableLinkedExperiences = null },
      detail with { Post = detail.Post with { CreatedById = "another" } },
      detail with { Post = detail.Post with { CanEditContent = false } },
    })
    {
      var model = await ReviewThread(stub, root);
      Assert.Null(model.BeginReviewEdit(root.Post.Id, stub, UiLocalization.English));
    }
  }
}
