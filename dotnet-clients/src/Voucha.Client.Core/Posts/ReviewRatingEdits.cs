using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

public sealed class ReviewRatingEdits
{
  private readonly Post post;
  private readonly (string? AccountId, long Epoch) viewer;
  private readonly ISessionStore session;
  private readonly VouchaApiClient client;
  private AddPostRatingBody[] original;
  private readonly Dictionary<string, int> edits = new(StringComparer.Ordinal);

  public ReviewRatingEdits(Post post, ISessionStore session, VouchaApiClient client)
  {
    ArgumentNullException.ThrowIfNull(post);
    this.post = post;
    ArgumentNullException.ThrowIfNull(session);
    this.session = session;
    viewer = session.Current.MemberBinding;
    this.client = client;
    original = post.ReviewTopicRatings?.Select(r => new AddPostRatingBody(r.TopicId, r.Rating, r.OrderIndex)).ToArray() ?? [];
  }

  public bool CanEdit => post is { CanEditContent: true, PostType: "review", CreatedById: not null }
      && post.CreatedById == viewer.AccountId && viewer == session.Current.MemberBinding && original.Length > 0;
  public bool CanSave => CanEdit && !Saving && edits.Count > 0;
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
    if (prior.Rating == score) edits.Remove(topicId);
    else edits[topicId] = score;
    Message = null;
  }

  public async Task SaveAsync(CancellationToken cancellationToken = default)
  {
    if (!CanSave) return;
    var updated = original.Select(r => r with { Rating = Value(r.TopicId) }).ToArray();
    Saving = true;
    try
    {
      await client.ReplaceReviewRatingsAsync(post.Id, new(original, updated), cancellationToken).ConfigureAwait(true);
      if (!CanEdit) return;
      original = updated;
      edits.Clear();
      Message = UiMessageKey.NativeDotnetCsharpSaved;
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
    {
      if (CanEdit) Message = error is HttpRequestException { StatusCode: System.Net.HttpStatusCode.Conflict }
          ? UiMessageKey.SharedRequestErrorPostWriteConflict : UiMessageKey.NativeDotnetCsharpActionFailed;
    }
    finally
    {
      Saving = false;
    }
  }
}
