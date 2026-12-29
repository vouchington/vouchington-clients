using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Notifications;

public sealed class ClaimDecisionViewModel
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private readonly string? viewer;
  private readonly string topicId;
  private readonly string claimId;
  private string? after;
  private CancellationTokenSource? active;

  public ClaimDecisionViewModel(VouchaApiClient client, ISessionStore session, string topicId, string claimId)
  {
    ArgumentNullException.ThrowIfNull(session);
    this.client = client;
    this.session = session;
    viewer = session.Current.Identity?.Id;
    this.topicId = topicId;
    this.claimId = claimId;
  }

  public bool IsCurrentViewer => viewer is not null && viewer == session.Current.Identity?.Id;
  public bool IsLoading => active is not null;
  public bool CanLoadMore { get; private set; }
  public bool CanRetry { get; private set; }
  public TopicClaim? Claim { get; private set; }

  public void Clear()
  {
    var previous = active;
    active = null;
    after = null;
    Claim = null;
    CanLoadMore = CanRetry = false;
    previous?.Cancel();
  }

  public async Task LoadAsync(CancellationToken cancellationToken = default)
  {
    if (!IsCurrentViewer)
    {
      Clear();
      return;
    }
    if (IsLoading) return;
    using var request = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
    active = request;
    Claim = null;
    CanLoadMore = CanRetry = false;
    try
    {
      var page = await client.FetchTopicClaimsAsync(topicId, mineOnly: true, after: after,
          cancellationToken: request.Token).ConfigureAwait(true);
      if (active != request || !IsCurrentViewer || request.IsCancellationRequested) return;
      // The scoped endpoint follows topic merges. The notification keeps the original topic ID.
      Claim = page.Results.FirstOrDefault(item => item.Id == claimId);
      if (Claim is null && page.PageInfo.HasNextPage && page.PageInfo.EndCursor is { Length: > 0 } cursor && cursor != after)
      {
        after = cursor;
        CanLoadMore = true;
      }
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
    {
      if (active == request && IsCurrentViewer && !request.IsCancellationRequested) CanRetry = true;
    }
    finally
    {
      if (active == request) active = null;
    }
  }
}
