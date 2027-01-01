using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Content;

public sealed record ReportableNote(string DeliveryId, string SenderId, string Preview)
{
  internal static ReportableNote? Create(string? id, string? sender, string? preview) =>
      string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(sender) || string.IsNullOrWhiteSpace(preview)
          ? null : new(id, sender, preview);
}

public sealed class DeliveryReports(ISessionStore session, TimeProvider? clock = null)
{
  private readonly Dictionary<(string Delivery, string Sender), DeliveryReport> reports = [];
  private SessionSnapshot actor = session.Current;

  public DeliveryReport? For(ReportableNote? target) => Track(target) is { IsCurrent: true } report ? report : null;

  // Keep the original member binding while a mounted button waits for staff MFA to clear.
  public DeliveryReport? Track(ReportableNote? target)
  {
    var current = session.Current;
    if (current.MemberBinding != actor.MemberBinding)
    {
      reports.Clear();
      actor = current;
    }
    if (target is null || string.IsNullOrWhiteSpace(actor.Identity?.Id) ||
        actor.Identity.Id == target.SenderId) return null;

    var key = (target.DeliveryId, target.SenderId);
    if (!reports.TryGetValue(key, out var report))
      reports[key] = report = new(session, actor, target.DeliveryId, target.SenderId, clock ?? TimeProvider.System);
    return report;
  }
}

public sealed class DeliveryReport : ObservableObject
{
  private readonly ISessionStore session;
  private readonly SessionSnapshot actor;
  private readonly string deliveryId;
  private readonly string senderId;
  private readonly TimeProvider clock;
  private bool pending;

  internal DeliveryReport(ISessionStore session, SessionSnapshot actor, string deliveryId, string senderId, TimeProvider clock)
  {
    this.session = session;
    this.actor = actor;
    this.deliveryId = deliveryId;
    this.senderId = senderId;
    this.clock = clock;
  }

  public event EventHandler<SessionChangedEventArgs>? SessionChanged
  {
    add => session.SessionChanged += value;
    remove => session.SessionChanged -= value;
  }

  public bool IsCurrent
  {
    get
    {
      var current = session.Current;
      return current.MemberBinding == actor.MemberBinding && !current.IsStaffMfaRequired;
    }
  }
  public DateTimeOffset? RetryAt { get; private set; }
  public UiMessageKey? FailureKey { get; private set; }
  public bool Submitted { get; private set; }
  public bool CanSubmit => IsCurrent && !Submitted && !pending;

  public async Task<bool> SubmitAsync(
      VouchaApiClient client, string reason, string? comment, string token, CancellationToken cancellationToken = default)
  {
    ArgumentNullException.ThrowIfNull(client);
    if (!CanSubmit) return false;
    FailureKey = null;
    RetryAt = null;
    if (string.IsNullOrWhiteSpace(token))
    {
      FailureKey = UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96;
      return false;
    }
    pending = true;
    OnPropertyChanged(nameof(CanSubmit));
    try
    {
      var body = new ReportBody("user", senderId, reason, TrimmedText.NonEmpty(comment), token, deliveryId);
      await client.SendAsync(VouchaApiEndpoints.Report(body) with
      {
        ExpectedSessionEpoch = actor.NativeSessionEpoch,
      }, cancellationToken).ConfigureAwait(true);
      if (!IsCurrent) return false;
      Submitted = true;
      OnPropertyChanged(nameof(Submitted));
      return true;
    }
    catch (Exception ex) when (!cancellationToken.IsCancellationRequested &&
        ex is IOException or OperationCanceledException { InnerException: TimeoutException })
    {
      if (IsCurrent) FailureKey = UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233;
      return false;
    }
    catch (Exception ex) when (ex is HttpRequestException or UnauthorizedAccessException or InvalidDataException)
    {
      if (IsCurrent && ex is HttpRequestException request)
      {
        FailureKey = (int?)request.StatusCode switch
        {
          400 when request is VouchaApiException { ErrorCode: null } =>
              UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96,
          400 or 422 => UiMessageKey.SharedExperienceFormSubmitInvalid,
          429 => UiMessageKey.SharedRateLimitRetryLater,
          502 or 503 or 504 => UiMessageKey.ExtractedCommunitiesPersonalEvalsUnavailable,
          null or 408 => UiMessageKey.ExtractedAuthLoginFormUnableToConnectPleaseTryAgainA2f03233,
          _ => null,
        };
        if (request is VouchaApiException { StatusCode: System.Net.HttpStatusCode.TooManyRequests } throttled)
        {
          var now = clock.GetUtcNow();
          var deadline = throttled.RetryAfter is { } delay && delay > TimeSpan.Zero && delay <= DateTimeOffset.MaxValue - now
              ? now + delay : throttled.RetryAfterDate;
          if (deadline is { } time && time > now) RetryAt = TimeZoneInfo.ConvertTime(time, clock.LocalTimeZone);
        }
      }
      return false;
    }
    finally
    {
      pending = false;
      OnPropertyChanged(nameof(CanSubmit));
    }
  }
}
