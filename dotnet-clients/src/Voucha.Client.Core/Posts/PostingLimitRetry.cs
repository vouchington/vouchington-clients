using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

internal static class PostingLimitRetry
{
  internal static DateTimeOffset? PostingRetryDeadline(this VouchaApiException error, DateTimeOffset receivedAt)
  {
    var seconds = error.RetryAfterSeconds is > 0 ? error.RetryAfterSeconds :
        error.RetryAfter?.TotalSeconds ?? (error.RetryAfterDate - receivedAt)?.TotalSeconds;
    if (seconds is not (> 0 and <= int.MaxValue)) return null;
    var delay = TimeSpan.FromSeconds(Math.Ceiling(seconds.Value));
    return delay <= DateTimeOffset.MaxValue - receivedAt ? receivedAt + delay : null;
  }
}
