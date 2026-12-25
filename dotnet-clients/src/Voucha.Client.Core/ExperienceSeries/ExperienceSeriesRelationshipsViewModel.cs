using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.ExperienceSeries;

/// <summary>Unfollow and unsubscribe for the signed-in account's series.</summary>
public sealed class ExperienceSeriesRelationshipsViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore sessionStore;
  private readonly IUiLocalization localization;
  private readonly IDisposable? localeSubscription;
  private readonly CursorPaginationState<ExperienceSeriesRelationship, string> pages = new(row => row.Id);
  private string? accountId;
  private int generation;
  private bool isRemoving;
  private bool removalFailed;

  public ExperienceSeriesRelationshipsViewModel(
      VouchaApiClient client,
      ISessionStore sessionStore,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
    this.localization = localization ?? UiLocalization.English;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public IReadOnlyList<ExperienceSeriesRelationshipRow> Rows => pages.Items
      .Where(row => row.FollowedAt is not null || row.SubscribedAt is not null)
      .Select((row, index) => new ExperienceSeriesRelationshipRow(row, index + 1, !isRemoving, localization))
      .ToArray();

  public bool HasMore => pages.HasLoadedPage && pages.HasMore;

  public bool CanLoadMore => !pages.IsLoading;

  public bool IsVisible => Rows.Count > 0 || NeedsRetryOrMore;

  public bool HasError => removalFailed || pages.LastError is not null;

  public string? ErrorMessage =>
      HasError ? localization.Localize(UiMessageKey.NativeDotnetCsharpActionFailed) : null;

  public bool NeedsRetryOrMore => HasMore || pages.LastError is not null;

  public string MoreLabel => localization.Localize(
      pages.LastError is null ? UiMessageKey.NativeSwiftCommonLoadMore : UiMessageKey.NativeCommonRetry);

  /// <summary>Reads the first page again, so a series followed since the last visit is listed.</summary>
  public Task LoadAsync(CancellationToken cancellationToken = default)
  {
    ResetForAccount();
    pages.Reset();
    return LoadMoreAsync(cancellationToken);
  }

  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    ResetForAccount();
    if (accountId is null || pages.BeginNextPage() is not { } request) return;
    OnPropertyChanged(string.Empty);
    try
    {
      var response = await client.SendAsync<ExperienceSeriesRelationshipsResponse>(
          VouchaApiEndpoints.MyExperienceSeries(request.Cursor), cancellationToken).ConfigureAwait(true);
      pages.Complete(request, response.Results, response.PageInfo.EndCursor, response.PageInfo.HasMorePages);
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      pages.Cancel(request);
    }
    // HttpClient reports its own timeout as a cancellation too, which is a failure to retry.
    catch (Exception ex) when (ex is HttpRequestException or JsonException or IOException or OperationCanceledException)
    {
      pages.Fail(request, ex.Message);
    }
    OnPropertyChanged(string.Empty);
  }

  /// <summary>Drops one relationship from its row once the server confirms. Removing twice is harmless.</summary>
  public async Task RemoveAsync(string id, string predicate, CancellationToken cancellationToken = default)
  {
    if (isRemoving) return;
    var started = generation;
    isRemoving = true;
    removalFailed = false;
    OnPropertyChanged(string.Empty);
    var removed = false;
    try
    {
      await client.SendAsync(
          VouchaApiEndpoints.RemoveExperienceSeriesRelationship(id, predicate), cancellationToken)
          .ConfigureAwait(true);
      removed = true;
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
    {
      // Reported below, unless the account changed meanwhile.
    }
    if (started != generation) return;
    removalFailed = !removed;
    if (removed)
    {
      pages.ReplaceItems(pages.Items.Select(row => row.Id != id
          ? row
          : predicate == "follow" ? row with { FollowedAt = null } : row with { SubscribedAt = null }).ToArray());
    }
    isRemoving = false;
    OnPropertyChanged(string.Empty);
  }

  public void OnUiLocaleChanged() => OnPropertyChanged(string.Empty);

  public void Dispose() => localeSubscription?.Dispose();

  private void ResetForAccount()
  {
    var current = sessionStore.Current.Identity?.Id;
    if (current == accountId) return;
    accountId = current;
    generation++;
    isRemoving = false;
    removalFailed = false;
    pages.Reset();
    OnPropertyChanged(string.Empty);
  }
}
