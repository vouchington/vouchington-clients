using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed class ReviewRatingEdits
{
  private Post threadSnapshot;
  private Post post;
  private readonly (string? AccountId, long Epoch) viewer;
  private readonly ISessionStore session;
  private readonly VouchaApiClient client;
  private AddPostRatingBody[] original;
  private readonly HashSet<string> conflicts = new(StringComparer.Ordinal);
  private readonly Dictionary<string, int> edits = new(StringComparer.Ordinal);

  public ReviewRatingEdits(Post post, ISessionStore session, VouchaApiClient client)
  {
    ArgumentNullException.ThrowIfNull(post);
    threadSnapshot = post;
    this.post = post;
    ArgumentNullException.ThrowIfNull(session);
    this.session = session;
    viewer = session.Current.MemberBinding;
    this.client = client;
    original = Scores(post);
  }

  public bool CanEdit => AllowsEdits(post);
  public bool NeedsRefresh { get; private set; }
  public bool CanSave => CanEdit && !Saving && !NeedsRefresh && edits.Count > 0 && conflicts.Count == 0;

  private bool AllowsEdits(Post candidate) =>
      candidate is { CanEditContent: true, PostType: "review", CreatedById: not null, ReviewTopicRatings.Count: > 0 }
      && candidate.CreatedById == viewer.AccountId && viewer == session.Current.MemberBinding;

  private static AddPostRatingBody[] Scores(Post source) => source.ReviewTopicRatings?
      .Select(r => new AddPostRatingBody(r.TopicId, r.Rating, r.OrderIndex)).ToArray() ?? [];

  public bool HasConflict(string topicId) => conflicts.Contains(topicId);

  public bool TryRefresh(Post refreshed)
  {
    ArgumentNullException.ThrowIfNull(refreshed);
    if (refreshed.Id != post.Id || !AllowsEdits(refreshed)) return false;
    // A local row redraw can still carry the thread snapshot from before a conflict read.
    if (ReferenceEquals(threadSnapshot, refreshed)) return true;
    threadSnapshot = refreshed;
    ApplyRatings(refreshed);
    return true;
  }

  private void ApplyRatings(Post refreshed)
  {
    // The thread can still carry the pre-save snapshot after a successful ratings PUT.
    var previous = Ratings;
    if (refreshed.ReviewTopicRatings!.Any(row => previous.Any(old =>
        old.TopicId == row.TopicId && old.UpdatedAt > row.UpdatedAt))) return;
    post = refreshed;
    if (previous.Select(Version).SequenceEqual(Ratings.Select(Version))) return;
    var next = Scores(refreshed);
    if (original.OrderBy(r => r.TopicId, StringComparer.Ordinal)
        .SequenceEqual(next.OrderBy(r => r.TopicId, StringComparer.Ordinal))
        && !(NeedsRefresh && Ratings.Any(row => previous.Any(old =>
            old.TopicId == row.TopicId && old.UpdatedAt < row.UpdatedAt)))) return;

    foreach (var topicId in edits.Keys.ToArray())
    {
      var current = next.FirstOrDefault(r => r.TopicId == topicId);
      if (current is null || current.Rating == edits[topicId])
      {
        edits.Remove(topicId);
        conflicts.Remove(topicId);
      }
      else if (current.Rating != original.First(r => r.TopicId == topicId).Rating)
      {
        // Never overwrite a concurrently edited score without another explicit choice.
        conflicts.Add(topicId);
      }
    }
    original = next;
    NeedsRefresh = false;
    RetryAt = null;
    Message = null;
  }

  private static (string, int, int, DateTimeOffset) Version(ReviewRating rating) =>
      (rating.TopicId, rating.Rating, rating.OrderIndex, rating.UpdatedAt);

  public bool Saving { get; private set; }
  public DateTimeOffset? RetryAt { get; private set; }
  public UiMessageKey? Message { get; private set; }
  public IReadOnlyList<ReviewRating> Ratings => post.ReviewTopicRatings ?? [];

  public int Value(string topicId) =>
      edits.TryGetValue(topicId, out var value) ? value : original.First(r => r.TopicId == topicId).Rating;

  public void Select(string topicId, int score)
  {
    if (!CanEdit || Saving || score is < 1 or > 5) return;
    var prior = original.FirstOrDefault(r => r.TopicId == topicId);
    if (prior is null) return;
    conflicts.Remove(topicId);
    if (prior.Rating == score) edits.Remove(topicId);
    else edits[topicId] = score;
    RetryAt = null;
    Message = null;
  }

  public async Task SaveAsync(CancellationToken cancellationToken = default)
  {
    if (!CanSave) return;
    var expected = original;
    var updated = expected.Select(r => r with { Rating = Value(r.TopicId) }).ToArray();
    Saving = true;
    RetryAt = null;
    try
    {
      await client.ReplaceReviewRatingsAsync(post.Id, new(expected, updated), cancellationToken).ConfigureAwait(true);
      if (!CanEdit || !ReferenceEquals(original, expected)) return;
      original = updated;
      edits.Clear();
      Message = UiMessageKey.NativeDotnetCsharpSaved;
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
    {
      if (!CanEdit || !ReferenceEquals(original, expected)) return;
      if (error is VouchaApiException { StatusCode: HttpStatusCode.TooManyRequests, ErrorCode: "CONTRIBUTION_QUOTA_EXCEEDED" } quota)
      {
        var seconds = quota.RetryAfterSeconds is > 0 ? quota.RetryAfterSeconds : quota.RetryAfter?.TotalSeconds;
        if (seconds is > 0 and <= int.MaxValue)
          RetryAt = DateTimeOffset.UtcNow.AddSeconds(Math.Ceiling(seconds.Value));
        Message = UiMessageKey.SharedContributionRetryLater;
        return;
      }
      if (error is not HttpRequestException { StatusCode: HttpStatusCode.Conflict })
      {
        Message = UiMessageKey.NativeDotnetCsharpActionFailed;
        return;
      }
      Message = UiMessageKey.SharedRequestErrorPostWriteConflict;
      if (error is VouchaApiException { ErrorCode: "POST_WRITE_SERIALIZATION_CONFLICT" }) return;
      NeedsRefresh = true;
      await LoadCurrentAsync(cancellationToken).ConfigureAwait(true);
    }
    finally { Saving = false; }
  }

  public async Task RefreshAsync(CancellationToken cancellationToken = default)
  {
    if (!CanEdit || Saving || !NeedsRefresh) return;
    Saving = true;
    try
    {
      await LoadCurrentAsync(cancellationToken).ConfigureAwait(true);
    }
    finally { Saving = false; }
  }

  private void DisableEditing()
  {
    post = post with { CanEditContent = false };
    NeedsRefresh = false;
    Message = null;
  }

  private async Task LoadCurrentAsync(CancellationToken cancellationToken)
  {
    try
    {
      var detail = await client.FetchPostAsync(post.Id, cancellationToken).ConfigureAwait(true);
      if (!CanEdit || !NeedsRefresh) return;
      if (detail?.Post is not { } refreshed || refreshed.Id != post.Id)
      {
        Message = UiMessageKey.NativeDotnetCsharpActionFailed;
        return;
      }
      if (CommunityReviewNotice.IsReadOnly(detail.CommunityReviewState) || !AllowsEdits(refreshed))
      {
        DisableEditing();
        return;
      }
      ApplyRatings(refreshed);
      // An eventually consistent read may still contain the rejected scores.
      if (NeedsRefresh || CanEdit && conflicts.Count == 0 && edits.Count > 0)
        Message = UiMessageKey.SharedRequestErrorPostWriteConflict;
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException or JsonException or IOException)
    {
      if (!CanEdit || !NeedsRefresh) return;
      if (error is HttpRequestException { StatusCode: HttpStatusCode.Forbidden or HttpStatusCode.NotFound or HttpStatusCode.Gone })
        DisableEditing();
      else Message = UiMessageKey.NativeDotnetCsharpActionFailed;
    }
  }
}
