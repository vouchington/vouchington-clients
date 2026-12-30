using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Moderation;

public sealed class EmbeddingCalibrationViewModel
{
  private readonly VouchaApiClient client;
  private readonly ISessionStore session;
  private readonly Func<bool> authorized;
  private readonly (string? AccountId, long Epoch) owner;
  private int revision;
  private bool confirming;

  internal EmbeddingCalibrationViewModel(VouchaApiClient client, ISessionStore session, SessionSnapshot snapshot, Func<bool> authorized)
  {
    this.client = client;
    this.session = session;
    this.authorized = authorized;
    owner = snapshot.MemberBinding;
  }

  public event EventHandler? Changed;
  public bool CanAccess => authorized() && session.Current.MemberBinding == owner;
  public bool IsBusy { get; private set; }
  public CalibrationField Field { get; private set; }
  public CalibrationReport? Report { get; private set; }
  public UiText? Status { get; private set; }
  public bool CanUpdate => CanAccess && !IsBusy && Report is not null;
  public bool CanApply => CanUpdate && !confirming && Report is
  { SetId.Length: > 0, Suggestion: { Precision: not null, Recall: not null } point } report &&
      point.Threshold != report.Current;

  public void Reset()
  {
    revision++;
    IsBusy = confirming = false;
    Report = null;
    Status = null;
    Changed?.Invoke(this, EventArgs.Empty);
  }

  public Task LoadAsync(CalibrationField field, CancellationToken token = default)
  {
    if (!CanAccess || IsBusy) return Task.CompletedTask;
    Field = field;
    Report = null;
    return PerformAsync(VouchaApiEndpoints.Calibration(field), token);
  }

  public Task SampleAsync(CancellationToken token = default) =>
      CanUpdate ? PerformAsync(VouchaApiEndpoints.SampleCalibration(Field), token) : Task.CompletedTask;

  public Task LabelAsync(CalibrationPair pair, CalibrationLabel label, CancellationToken token = default)
  {
    ArgumentNullException.ThrowIfNull(pair);
    if (!CanUpdate || pair.Stale || pair.Label == label || !Report!.Rows.Any(row => ReferenceEquals(row, pair)))
      return Task.CompletedTask;
    return PerformAsync(VouchaApiEndpoints.LabelCalibration(Field, pair.Id, label), token);
  }

  public async Task ApplyAsync(Func<CalibrationField, double, Task<bool>> confirm, CancellationToken token = default)
  {
    ArgumentNullException.ThrowIfNull(confirm);
    if (!CanApply) return;
    var threshold = Report!.Suggestion!.Threshold;
    var expected = revision;
    confirming = true;
    try
    {
      if (!await confirm(Field, threshold).ConfigureAwait(true) ||
          revision != expected || !CanAccess || token.IsCancellationRequested)
        return;
      await PerformAsync(VouchaApiEndpoints.ApplyCalibration(Field, threshold), token, threshold).ConfigureAwait(true);
    }
    finally
    {
      if (revision == expected) confirming = false;
    }
  }

  private async Task PerformAsync(ApiRequest request, CancellationToken token, double? applying = null)
  {
    var expected = ++revision;
    confirming = false;
    IsBusy = true;
    Status = null;
    Changed?.Invoke(this, EventArgs.Empty);
    try
    {
      if (!CanAccess || revision != expected || token.IsCancellationRequested) return;
      var report = await client.SendAsync<CalibrationReport>(request with { ExpectedSessionEpoch = owner.Epoch }, token)
          .ConfigureAwait(true);
      if (revision != expected || !CanAccess || token.IsCancellationRequested) return;
      if (report.Rows is null || report.RateScope != "sample" ||
          (applying is not null && report.Current != applying))
        throw new JsonException();
      Report = report;
      if (applying is not null) Status = UiText.Localized(UiMessageKey.EvalsThresholdApplied);
    }
    catch (Exception ex) when (ex is HttpRequestException or JsonException or OperationCanceledException
        or NotSupportedException or UnauthorizedAccessException)
    {
      if (revision != expected) return;
      Report = null;
      if (!CanAccess) return;
      Status = applying is not null && ex is HttpRequestException { StatusCode: HttpStatusCode.Conflict }
          ? UiText.Localized(UiMessageKey.EvalsCalibrationRefreshSuggestion)
          : ClientErrorText.For(ex, UiMessageKey.NativeDotnetCsharpActionFailed);
    }
    finally
    {
      if (revision == expected)
      {
        IsBusy = false;
        Changed?.Invoke(this, EventArgs.Empty);
      }
    }
  }
}
