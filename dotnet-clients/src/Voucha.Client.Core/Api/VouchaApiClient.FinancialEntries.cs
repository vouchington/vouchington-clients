namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  private async Task DeleteFinancialEntryAsync(ApiRequest request, CancellationToken cancellationToken)
  {
    try { await SendAsync(request, cancellationToken).ConfigureAwait(false); }
    catch (VouchaApiException error) when (error.StatusCode == System.Net.HttpStatusCode.NotFound)
    {
      // A previous delete may have succeeded even if its response was lost.
    }
  }
}
