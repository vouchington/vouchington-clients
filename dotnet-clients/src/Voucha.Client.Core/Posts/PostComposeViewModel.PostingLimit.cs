using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed partial class PostComposeViewModel
{
  private readonly TimeProvider clock;
  private PostingLimit? postingLimit;

  public bool CanViewPlans => postingLimit?.CanUpgrade == true;

  private void ShowPostingLimit(VouchaApiException error)
  {
    var seconds = error.RetryAfterSeconds is > 0 ? error.RetryAfterSeconds : error.RetryAfter?.TotalSeconds;
    DateTimeOffset? retryAt = seconds is > 0 and <= int.MaxValue
        ? clock.GetLocalNow().AddSeconds(Math.Ceiling(seconds.Value))
        : null;
    postingLimit = new PostingLimit(retryAt, error.ErrorCode == "CONTRIBUTION_QUOTA_EXCEEDED" && error.CanUpgrade);
    OnPropertyChanged(nameof(ErrorMessage));
    OnPropertyChanged(nameof(CanViewPlans));
    State = LoadState.Error;
  }

  private string PostingLimitMessage()
  {
    var retry = postingLimit?.RetryAt is { } retryAt
        ? localization.Format(UiMessageKey.SharedContributionRetryAfter,
            ("wait", TimeZoneInfo.ConvertTime(retryAt, clock.LocalTimeZone).ToString("G", localization.Culture)))
        : localization.Localize(UiMessageKey.SharedContributionRetryLater);
    return string.Join(" ", localization.Localize(UiMessageKey.SharedContributionLimitPost), retry);
  }

  private sealed record PostingLimit(DateTimeOffset? RetryAt, bool CanUpgrade);
}
