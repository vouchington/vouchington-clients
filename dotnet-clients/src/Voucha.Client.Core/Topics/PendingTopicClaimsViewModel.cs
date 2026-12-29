using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Topics;

public sealed class PendingTopicClaimsViewModel
{
  private readonly CursorPaginationState<TopicClaim, string> pages = new(claim => claim.Id);
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private readonly string? viewer;

  public PendingTopicClaimsViewModel(VouchaApiClient client, ISessionStore session)
  {
    ArgumentNullException.ThrowIfNull(session);
    this.client = client;
    this.session = session;
    viewer = session.Current.Identity?.Id;
  }

  public bool IsAuthorized => Allows(session.Current);
  public bool Allows(SessionSnapshot snapshot) => CanReview(snapshot) && viewer == snapshot.Identity?.Id;
  public static bool CanReview(SessionSnapshot snapshot) => snapshot?.IsAuthenticated == true &&
      snapshot.Identity?.Roles?.Any(role => role is "administrator" or "moderator") == true;
  public bool IsLoading => pages.IsLoading;
  public bool HasMore => pages.HasMore;
  public bool HasError => pages.LastError is not null;
  public IReadOnlyList<TopicClaim> Claims => pages.Items;

  public void Clear() => pages.Reset();

  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    if (!IsAuthorized)
    {
      Clear();
      return;
    }
    var request = pages.BeginNextPage();
    while (request is not null)
    {
      try
      {
        var page = await client.FetchPendingTopicClaimsAsync(request.Cursor, cancellationToken: cancellationToken)
            .ConfigureAwait(true);
        if (!pages.IsCurrent(request)) return;
        if (!IsAuthorized)
        {
          Clear();
          return;
        }
        var cursor = page.PageInfo?.EndCursor;
        var more = page.PageInfo?.HasNextPage == true && !string.IsNullOrEmpty(cursor) && cursor != request.Cursor;
        pages.Complete(request, page.Claims, cursor, more);
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        pages.Cancel(request);
        return;
      }
      catch (Exception error) when (error is HttpRequestException or OperationCanceledException)
      {
        pages.Fail(request, nameof(LoadMoreAsync));
        return;
      }
      request = pages.ContinueThroughEmptyPage();
    }
  }
}
