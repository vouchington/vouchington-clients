using System.Globalization;
using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.MembershipAdministration;

public sealed record StripeCaseDraft(string Price, string Currency, string Amount, string Start, string End)
{
  public StripeReversalCase? Parse()
  {
    const string format = "yyyy-MM-dd HH:mm:ss";
    if (Currency.Length != 3 || !Currency.All(char.IsAsciiLetter)) return null;
    if (!long.TryParse(Amount, NumberStyles.None, CultureInfo.InvariantCulture, out var units) ||
        units is < 1 or > MoneyContract.MaximumAmount || Amount.Any(c => !char.IsAsciiDigit(c)) ||
        Price.Length is < 1 or > 255 || Price.Any(char.IsWhiteSpace) ||
        !DateTime.TryParseExact(Start, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var start) ||
        !DateTime.TryParseExact(End, format, CultureInfo.InvariantCulture, DateTimeStyles.None, out var end) || end <= start)
      return null;
    // The Money wire format requires three lowercase ASCII currency letters.
#pragma warning disable CA1308
    return new(new Money(units, Currency.ToLowerInvariant()), Price, Start.Replace(' ', 'T') + "Z", End.Replace(' ', 'T') + "Z");
#pragma warning restore CA1308
  }
}

public sealed class StripeReviewsViewModel(VouchaApiClient client, ISessionStore session)
{
  private readonly (string? AccountId, long Epoch) binding = session.Current.MemberBinding;
  private readonly HashSet<string> resolved = new(StringComparer.Ordinal);
  private bool active = true;

  public static bool CanReview(SessionSnapshot? snapshot) =>
      snapshot is { IsStaffMfaRequired: false } && snapshot.Identity?.Roles?.Contains("administrator", StringComparer.Ordinal) == true;

  public bool Current => active && session.Current.MemberBinding == binding && CanReview(session.Current);
  public IReadOnlyList<StripePurchaseReview> Rows { get; private set; } = [];
  public string? After { get; private set; }
  public StripePurchaseReview? Detail { get; private set; }
  public bool Busy { get; private set; }
  public UiText? Notice { get; private set; }
  public UiMessageKey? Decision { get; private set; }
  public StripeReversalCase? Reversal { get; private set; }

  public void Invalidate()
  {
    active = false;
    Rows = [];
    After = null;
    Detail = null;
    Notice = null;
    Decision = null;
    Reversal = null;
  }

  public async Task LoadAsync(bool more = false, CancellationToken cancellationToken = default)
  {
    if (!Current || Busy || Detail is not null || (more && After is null)) return;
    var after = more ? After : null;
    await ReadAsync(async () =>
    {
      var page = await SendAsync<StripeReviewPage>(VouchaApiEndpoints.StripeReviews(after), cancellationToken).ConfigureAwait(true);
      if (!Current) return;
      if (page.Results is null || page.PageInfo is null || page.Results.Any(row => !Valid(row)))
        throw new InvalidDataException();
      var rows = more ? Rows : [];
      Rows = rows.Concat(page.Results).Where(row => !resolved.Contains(row.Id)).DistinctBy(row => row.Id).ToArray();
      After = page.PageInfo.HasNextPage && page.PageInfo.EndCursor != after ? page.PageInfo.EndCursor : null;
    }).ConfigureAwait(true);
  }

  private static bool Valid(StripePurchaseReview? row) =>
      row is { WinningSourceKind: "direct" or "family", WinningPlan: "plus" or "pro", OriginatingInvoiceId.Length: > 0 }
      && Guid.TryParseExact(row.Id, "D", out _);

  public Task SelectAsync(StripePurchaseReview row, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(row);
    if (!Current || Busy || Detail is not null || !Rows.Contains(row)) return Task.CompletedTask;
    return ReadAsync(async () =>
    {
      var detail = await SendAsync<StripePurchaseReview>(VouchaApiEndpoints.StripeReview(row.Id), cancellationToken).ConfigureAwait(true);
      if (!Current) return;
      if (!Valid(detail) || detail.Id != row.Id) throw new InvalidDataException();
      Detail = detail;
    }, row.Id);
  }

  private async Task ReadAsync(Func<Task> read, string? reviewId = null)
  {
    Busy = true;
    Notice = null;
    try { await read().ConfigureAwait(true); }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidDataException or UnauthorizedAccessException)
    {
      if (!Current) return;
      if (reviewId is not null && ex is VouchaApiException { StatusCode: HttpStatusCode.NotFound })
        RemoveUnavailable(reviewId);
      else Notice = ClientErrorText.For(ex, UiMessageKey.NativeSwiftModerationReportsActionFailed);
    }
    finally { Busy = false; }
  }

  private void RemoveUnavailable(string id)
  {
    Rows = Rows.Where(row => row.Id != id).ToArray();
    Notice = UiText.Localized(UiMessageKey.SharedMembershipStripeReviewUnavailable);
  }

  public void PrepareDismissal()
  {
    if (!Current || Busy || Detail is null || Decision is not null) return;
    Notice = null;
    Decision = UiMessageKey.SharedMembershipStripeReviewDismiss;
  }

  public void PrepareReversal(StripeCaseDraft draft)
  {
    if (!Current || Busy || Detail is null || Decision is not null) return;
    ArgumentNullException.ThrowIfNull(draft);
    Reversal = draft.Parse();
    Notice = Reversal is null ? UiText.Localized(UiMessageKey.SharedMembershipStripeReviewInvalid) : null;
    if (Reversal is not null) Decision = UiMessageKey.SharedMembershipStripeReviewCreate;
  }

  public void Cancel()
  {
    if (Busy) return;
    Notice = null;
    if (Decision is null) Detail = null;
    Decision = null;
    Reversal = null;
  }

  public async Task ConfirmAsync(CancellationToken cancellationToken = default)
  {
    if (!Current || Busy || Detail is not { } detail || Decision is null) return;
    var request = Reversal is { } reversal
        ? VouchaApiEndpoints.CreateStripeReversalCase(detail.Id, reversal)
        : VouchaApiEndpoints.DismissStripeReview(detail.Id);
    Busy = true;
    var correctable = false;
    try
    {
      var receipt = await SendAsync<StripeReviewReceipt>(request, cancellationToken).ConfigureAwait(true);
      if (!Current) return;
      if (!receipt.Disposed || receipt.ReversalCaseCreated != (Reversal is not null)) throw new InvalidDataException();
      resolved.Add(detail.Id);
      Rows = Rows.Where(row => row.Id != detail.Id).ToArray();
      Notice = UiText.Localized(receipt.ReversalCaseCreated
          ? UiMessageKey.SharedMembershipStripeReviewCaseCreated : UiMessageKey.SharedMembershipStripeReviewDismissed);
    }
    catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException or InvalidDataException or UnauthorizedAccessException)
    {
      if (!Current) return;
      switch (ex)
      {
        case VouchaApiException { StatusCode: HttpStatusCode.NotFound }:
          RemoveUnavailable(detail.Id);
          break;
        case VouchaApiException { StatusCode: HttpStatusCode.BadRequest, ErrorCode: "INVALID_INPUT" } when Reversal is not null:
          Notice = UiText.Localized(UiMessageKey.SharedMembershipStripeReviewInvalid);
          correctable = true;
          break;
        case VouchaApiException { StatusCode: HttpStatusCode.Conflict, ErrorCode: "CONFLICT" } when Reversal is not null:
          Notice = UiText.Localized(UiMessageKey.SharedMembershipStripeReviewDuplicate);
          break;
        default:
          Notice = ex is HttpRequestException http && http.IsRefusal()
              ? ClientErrorText.For(ex, UiMessageKey.NativeSwiftModerationReportsActionFailed)
              : UiText.Localized(UiMessageKey.SharedMembershipStripeReviewUnknown);
          break;
      }
    }
    finally
    {
      if (!correctable) Detail = null;
      Reversal = null;
      Decision = null;
      Busy = false;
    }
  }

  private Task<T> SendAsync<T>(ApiRequest request, CancellationToken token) =>
      client.SendAsync<T>(request with { ExpectedSessionEpoch = binding.Epoch }, token);
}
