using System.Text.Json.Serialization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;

namespace Voucha.Client.Core.Search;

public sealed partial class OmnisearchViewModel
{
  private sealed record Address(string Id, string Url);
  private sealed record Hit(Address Url, string? Snippet);
  private sealed record WebPageInfo(
      [property: JsonPropertyName("has_next_page"), JsonRequired] bool HasNextPage,
      [property: JsonPropertyName("end_cursor")] string? EndCursor);
  private sealed record WebPage(
      IReadOnlyList<Hit> Results,
      [property: JsonPropertyName("page_info")] WebPageInfo PageInfo);
  private readonly CursorPaginationState<Hit, string> webPages = new(hit => hit.Url.Id);
  private string? webQuery;

  public bool HasWebPageAction => webQuery is not null && Query.Trim() == webQuery &&
      !webPages.IsLoading && webPages.HasMore && (webPages.HasLoadedPage || webPages.LastError is not null);
  public string WebPageAction => L(localization, webPages.LastError is null
      ? UiMessageKey.NativeSwiftCommonLoadMore : UiMessageKey.NativeCommonRetry);

  private void NotifyWebPage()
  {
    OnPropertyChanged(nameof(HasWebPageAction));
    OnPropertyChanged(nameof(WebPageAction));
  }

  private void ResetWebPage()
  {
    webPages.Reset();
    webQuery = null;
    NotifyWebPage();
  }

  public Task SearchWebAsync(CancellationToken cancellationToken = default)
  {
    if (!SupportsWebSearchNavigation) return Task.CompletedTask;
    if (string.IsNullOrWhiteSpace(Query)) return SearchAsync(cancellationToken);
    ResetWebPage();
    webQuery = Query.Trim();
    remapGroups = null;
    Groups = [];
    return LoadWebPageAsync(cancellationToken);
  }

  public Task MoreWebResultsAsync(CancellationToken cancellationToken = default) =>
      HasWebPageAction ? LoadWebPageAsync(cancellationToken) : Task.CompletedTask;

  private Task LoadWebPageAsync(CancellationToken cancellationToken)
  {
    if (webQuery is not { } term || webPages.BeginNextPage() is not { } request) return Task.CompletedTask;
    NotifyWebPage();
    return RunWebSearchLoadAsync(OmnisearchWebSearchSurface.Search, async (token, apply) =>
    {
      try
      {
        var response = await client.SendAsync<WebPage>(
            VouchaApiEndpoints.WebSearch(term, 10, request.Cursor), token).ConfigureAwait(true);
        token.ThrowIfCancellationRequested();
        if (response is not { PageInfo: not null, Results: not null } ||
            response.Results.Any(hit => hit?.Url is null || string.IsNullOrWhiteSpace(hit.Url.Id) ||
                string.IsNullOrWhiteSpace(hit.Url.Url)))
          throw new System.Text.Json.JsonException();
        apply(() =>
        {
          var cursor = response.PageInfo.EndCursor;
          if (!webPages.Complete(request, response.Results.Where(IsWebAddress), cursor,
              response.PageInfo.HasNextPage && !string.IsNullOrEmpty(cursor) && cursor != request.Cursor)) return;
          remapGroups = MapWebResults;
          Groups = MapWebResults();
          NotifyWebPage();
        });
      }
      catch (OperationCanceledException) when (token.IsCancellationRequested)
      {
        apply(() => { webPages.Cancel(request); NotifyWebPage(); });
      }
      catch (Exception error) when (error is HttpRequestException or IOException or
          System.Text.Json.JsonException or OperationCanceledException)
      {
        apply(() =>
        {
          if (!webPages.Fail(request, error.Message)) return;
          ErrorMessage = localization.Resolve(UiText.Verbatim(error.Message));
          NotifyWebPage();
        });
      }
    }, cancellationToken);
  }

  private static bool IsWebAddress(Hit hit) =>
      Uri.TryCreate(hit.Url.Url, UriKind.Absolute, out var uri) && uri.Scheme is "https" or "http" && uri.Host.Length > 0;

  private IReadOnlyList<OmnisearchResultGroup> MapWebResults()
  {
    var title = L(localization, UiMessageKey.ExtractedIntentsProductSearchWebSearchD04fc7d7);
    return webPages.Items.Count == 0 ? [] : [new(title, webPages.Items.Select(hit =>
        new OmnisearchResultRow(title, localization.Resolve(UiText.Verbatim(hit.Url.Url)),
            localization.Resolve(UiText.Verbatim(hit.Snippet?
                .Replace("⟦MARK⟧", string.Empty, StringComparison.Ordinal)
                .Replace("⟦/MARK⟧", string.Empty, StringComparison.Ordinal) ?? string.Empty)),
            ExternalUrl: new Uri(hit.Url.Url))).ToArray())];
  }
}
