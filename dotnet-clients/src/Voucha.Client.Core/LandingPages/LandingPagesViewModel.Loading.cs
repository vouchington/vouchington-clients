using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel
{
  public Task LoadAsync(CancellationToken cancellationToken = default) =>
      LoadAsync(null, cancellationToken);

  public Task DiscardAndReloadItemsAsync(CancellationToken cancellationToken = default) =>
      HasItemConflict && SelectedPage is { } page ? LoadAsync(page.Id, cancellationToken) : Task.CompletedTask;

  private async Task LoadAsync(string? discardItemsForPageId, CancellationToken cancellationToken)
  {
    if (IsLoading) return;
    BeginLoad();
    try
    {
      var pagesTask = service.FetchPagesAsync(cancellationToken);
      var candidatesTask = service.FetchCandidatesAsync(cancellationToken: cancellationToken);
      await Task.WhenAll(pagesTask, candidatesTask).ConfigureAwait(true);
      var stagedPages = (await pagesTask.ConfigureAwait(true)).Results;
      var candidateResponse = await candidatesTask.ConfigureAwait(true);
      var stagedCandidates = candidateResponse.Candidates;
      var stagedItemLimit = candidateResponse.ItemLimit;
      var requestedSlug = initialSlug;
      var selectedId = discardItemsForPageId ?? SelectStagedPageId(stagedPages);
      LandingPage? stagedPage = null;
      if (selectedId is not null)
      {
        var detail = await service.FetchDetailAsync(selectedId, cancellationToken).ConfigureAwait(true);
        stagedPage = detail.LandingPage;
        stagedItemLimit = detail.ItemLimit;
      }
      cancellationToken.ThrowIfCancellationRequested();
      if (discardItemsForPageId is not null && stagedPage?.Id != discardItemsForPageId)
      {
        State = LoadState.Error;
        return;
      }
      ItemLimit = stagedItemLimit;
      CandidatePageInfo = candidateResponse.PageInfo;
      CommitLoad(stagedPages, stagedCandidates, stagedPage, discardItemsForPageId is not null);
      RememberAddress(requestedSlug, stagedPage);
      CompleteLoad();
    }
    catch (OperationCanceledException)
    {
      State = LoadState.Idle;
    }
    catch (Exception ex) when (HandleLoadException(ex))
    {
    }
  }

  public async Task SelectPageAsync(string pageId, CancellationToken cancellationToken = default)
  {
    if (IsLoading) return;
    if (HasItemConflict && SelectedPage?.Id == pageId) return;
    BeginLoad();
    try
    {
      var requestedSlug = initialSlug;
      var detail = await service.FetchDetailAsync(pageId, cancellationToken).ConfigureAwait(true);
      ItemLimit = detail.ItemLimit;
      var page = detail.LandingPage;
      ApplySelected(page);
      RememberAddress(requestedSlug, page);
      CompleteLoad();
    }
    catch (OperationCanceledException)
    {
      State = LoadState.Idle;
    }
    catch (Exception ex) when (HandleLoadException(ex))
    {
    }
  }

  private void RememberAddress(string? requestedSlug, LandingPage? page)
  {
    // A new link can arrive while the previous page detail is in flight.
    if (page is not null && requestedSlug is not null && initialSlug == requestedSlug)
      initialSlug = page.Slug;
  }

  private string? SelectStagedPageId(IReadOnlyList<LandingPage> stagedPages)
  {
    if (!string.IsNullOrWhiteSpace(initialSlug) && (SelectedPage is null || initialSlug != persistedMetadataBaseline.Slug))
    {
      return stagedPages.FirstOrDefault(page =>
          string.Equals(page.Slug, initialSlug, StringComparison.Ordinal))?.Id;
    }
    if (SelectedPage is { } selected)
    {
      return stagedPages.FirstOrDefault(page =>
          string.Equals(page.Id, selected.Id, StringComparison.Ordinal))?.Id;
    }
    return stagedPages.FirstOrDefault(page => page.IsDefault)?.Id
        ?? (stagedPages.Count > 0 ? stagedPages[0].Id : null);
  }

  private async Task RefreshPagesAsync(CancellationToken cancellationToken)
  {
    var response = await service.FetchPagesAsync(cancellationToken).ConfigureAwait(true);
    Pages = response.Results.Select(LandingPageRow.FromPage).ToArray();
  }

  private async Task LoadSelectedAsync(string pageId, CancellationToken cancellationToken)
  {
    var response = await service.FetchDetailAsync(pageId, cancellationToken).ConfigureAwait(true);
    ItemLimit = response.ItemLimit;
    ApplySelected(response.LandingPage);
  }

  private void BeginLoad()
  {
    State = LoadState.Loading;
    SetError(null);
    IsItemLimitReached = false;
  }

  private void CompleteLoad() => State = LoadState.Loaded;

  private bool HandleLoadException(Exception ex)
  {
    if (ex is not (VouchaApiException or HttpRequestException or InvalidOperationException)) return false;
    SetError(Localization.UiText.Verbatim(ex.Message));
    State = LoadState.Error;
    return true;
  }

  private static JsonNullableString? NullableString(string? value) =>
      string.IsNullOrWhiteSpace(value) ? JsonNullableString.Null : JsonNullableString.FromString(value);
}
