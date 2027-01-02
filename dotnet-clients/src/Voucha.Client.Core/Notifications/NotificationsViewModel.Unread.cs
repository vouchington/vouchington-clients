using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Notifications;

public sealed partial class NotificationsViewModel
{
  private readonly Auth.ISessionStore? sessionStore;
  private (string? AccountId, long Epoch)? CurrentMember => sessionStore?.Current.MemberBinding;
  private (string? AccountId, long Epoch)? badgeMember;
  private long observedAt;
  private UiCappedCount? unreadBadge;

  public UiCappedCount? UnreadBadge
  {
    get => unreadBadge;
    private set => SetProperty(ref unreadBadge, value);
  }

  private void ResetMember()
  {
    var current = CurrentMember;
    if (badgeMember == current) return;
    badgeMember = current;
    observedAt = 0;
    UnreadBadge = null;
  }

  private void ApplyCount(
      NotificationCount? count,
      (string? AccountId, long Epoch)? member,
      CancellationToken cancellationToken)
  {
    if (cancellationToken.IsCancellationRequested) return;
    ResetMember();
    if (member != badgeMember ||
        count is not { Count: int value, Capped: bool capped, ObservedAtUs: long timestamp } ||
        value < 0 || timestamp <= observedAt) return;

    observedAt = timestamp;
    UnreadBadge = value == 0 ? null : new UiCappedCount(value, capped);
  }

  public async Task PollUnreadAsync(
      CancellationToken cancellationToken,
      Func<TimeSpan, CancellationToken, Task>? delay = null)
  {
    delay ??= Task.Delay;
    var interval = 60;
    while (!cancellationToken.IsCancellationRequested)
    {
      ResetMember();
      var member = badgeMember;
      await ClientLoadAttempt.RunAsync(
          async () =>
          {
            var result = await notificationsService.FetchUnreadAsync(cancellationToken).ConfigureAwait(true);
            ApplyCount(result, member, cancellationToken);
            if (result.PollIntervalSeconds is int seconds) interval = Math.Clamp(seconds, 30, 3600);
          },
          () => { },
          _ => { }).ConfigureAwait(true);

      try
      {
        await delay(TimeSpan.FromSeconds(interval), cancellationToken).ConfigureAwait(true);
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        return;
      }
    }
  }
}
