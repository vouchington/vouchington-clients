using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Settings;

/// <summary>One view's catalog request. A cancellation releases the slot even if transport has not returned.</summary>
public sealed class MembershipPlanLoader(Func<CancellationToken, Task<MembershipPlansResponse>> fetch)
{
  private CancellationTokenSource? active;

  public bool IsLoading => active is not null;
  public bool Failed { get; private set; }

  public void Cancel()
  {
    var previous = active;
    active = null;
    Failed = false;
    previous?.Cancel();
  }

  public async Task<MembershipBenefitCatalog?> LoadAsync()
  {
    if (IsLoading) return null;
    using var request = new CancellationTokenSource();
    active = request;
    Failed = false;
    try
    {
      var response = await fetch(request.Token).ConfigureAwait(true);
      if (active != request) return null;
      if (response.BenefitCatalog is { Groups: not null } catalog) return catalog;
      Failed = true;
      return null;
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or JsonException or InvalidDataException
        or UnauthorizedAccessException or OperationCanceledException)
    {
      if (active == request) Failed = true;
      return null;
    }
    finally
    {
      if (active == request) active = null;
    }
  }
}
