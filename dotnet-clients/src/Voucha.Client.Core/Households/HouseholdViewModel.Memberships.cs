using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Households;

public sealed partial class HouseholdViewModel
{
  public Task RetryMembershipsAsync(string householdId, CancellationToken cancellationToken = default)
  {
    var section = Sections.FirstOrDefault(item => item.Id == householdId);
    if (section is not null && !section.HasError) section.ResetForReload();
    return LoadMembershipsAsync(householdId, cancellationToken);
  }

  public Task LoadMembershipsAsync(string householdId, CancellationToken cancellationToken = default) =>
      LoadMembershipsAsync(householdId, CurrentBinding, cancellationToken);

  /// <summary>Reads members for the account that started the operation, and for no other.</summary>
  private async Task LoadMembershipsAsync(
      string householdId,
      (string? AccountId, long Epoch)? account,
      CancellationToken cancellationToken)
  {
    if (!IsSignedInAs(account)) return;
    var section = Sections.FirstOrDefault(item => item.Id == householdId);
    var request = section?.BeginNextPage();
    if (section is null || request is null) return;
    try
    {
      var response = await service.FetchMembershipsPageAsync(
          householdId,
          request.Cursor,
          PageLimit,
          cancellationToken).ConfigureAwait(true);
      if (!Sections.Any(item => ReferenceEquals(item, section))) return;
      if (!IsSignedInAs(account))
      {
        section.CancelLoad(request);
        return;
      }
      section.ApplyMembers(request, response.Results, response.PageInfo, PendingRemovalIds(householdId));
    }
    catch (OperationCanceledException)
    {
      section.CancelLoad(request);
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException
        or UnauthorizedAccessException)
    {
      if (IsSignedInAs(account)) section.FailLoad(request, ex.Message);
      else section.CancelLoad(request);
    }
  }

  private (string? AccountId, long Epoch)? CurrentBinding => sessionStore?.Current.MemberBinding;

  private bool IsSignedInAs((string? AccountId, long Epoch)? account) =>
      CurrentBinding == account && (account is null || account.Value.AccountId == currentUserId);
}
