using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed class ReviewRatingEdits
{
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
    this.post = post;
    ArgumentNullException.ThrowIfNull(session);
    this.session = session;
    viewer = session.Current.MemberBinding;
    this.client = client;
    original = Scores(post);
  }

  public bool CanEdit => AllowsEdits(post);
  public bool CanSave => CanEdit && !Saving && edits.Count > 0 && conflicts.Count == 0;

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
    // The thread can still carry the pre-save snapshot after a successful ratings PUT.
    var previous = Ratings;
    post = refreshed;
    if (previous.Select(Version).SequenceEqual(Ratings.Select(Version))) return true;
    var next = Scores(refreshed);
    if (original.SequenceEqual(next)) return true;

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
    Message = null;
    return true;
  }

  private static (string, int, int, DateTimeOffset) Version(ReviewRating rating) =>
      (rating.TopicId, rating.Rating, rating.OrderIndex, rating.UpdatedAt);

  public bool Saving { get; private set; }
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
    Message = null;
  }

  public async Task SaveAsync(CancellationToken cancellationToken = default)
  {
    if (!CanSave) return;
    var expected = original;
    var updated = expected.Select(r => r with { Rating = Value(r.TopicId) }).ToArray();
    Saving = true;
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
      Message = error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Conflict }
          ? UiMessageKey.SharedRequestErrorPostWriteConflict : UiMessageKey.NativeDotnetCsharpActionFailed;
    }
    finally
    {
      Saving = false;
    }
  }
}
