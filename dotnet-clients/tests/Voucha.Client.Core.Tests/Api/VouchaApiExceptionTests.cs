using System.Net;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class VouchaApiExceptionTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public void ResolvesFutureRetryInTheLocalZone(bool absolute)
  {
    var clock = new RetryClock();
    var deadline = clock.GetUtcNow().AddSeconds(65);
    var error = new VouchaApiException(HttpStatusCode.TooManyRequests, null, absolute ? null : TimeSpan.FromSeconds(65))
    {
      RetryAfterDate = absolute ? deadline : null,
    };
    var local = Assert.IsType<DateTimeOffset>(error.GetRetryAt(clock));
    Assert.Equal(deadline, local);
    Assert.Equal(TimeSpan.FromHours(3), local.Offset);
  }

  [Fact]
  public void DoesNotShowExpiredOverflowingOrUnrelatedDeadlines()
  {
    var clock = new RetryClock();
    Assert.Null(new VouchaApiException(HttpStatusCode.TooManyRequests, null, TimeSpan.MaxValue).GetRetryAt(clock));
    Assert.Null(new VouchaApiException(HttpStatusCode.TooManyRequests, null, TimeSpan.Zero).GetRetryAt(clock));
    Assert.Null(new VouchaApiException(HttpStatusCode.BadRequest, null, TimeSpan.FromSeconds(30)).GetRetryAt(clock));
    Assert.Null(new VouchaApiException(HttpStatusCode.TooManyRequests, null)
    {
      RetryAfterDate = clock.GetUtcNow().AddSeconds(-1),
    }.GetRetryAt(clock));
  }

  private sealed class RetryClock : TimeProvider
  {
    public override DateTimeOffset GetUtcNow() => DateTimeOffset.UnixEpoch;
    public override TimeZoneInfo LocalTimeZone { get; } =
        TimeZoneInfo.CreateCustomTimeZone("test", TimeSpan.FromHours(3), "test", "test");
  }

  [Fact]
  public void ParsesTypedErrorCodeFromApiPayload()
  {
    var exception = new VouchaApiException(
        HttpStatusCode.Forbidden,
        "{\"error\":{\"code\":\"EMAIL_VERIFICATION_REQUIRED\",\"message\":\"Verify an email address.\"}}");

    Assert.Equal("EMAIL_VERIFICATION_REQUIRED", exception.ErrorCode);
    Assert.Equal("Verify an email address.", exception.ApiMessage);
    Assert.True(exception.IsEmailVerificationRequired);
  }

  [Fact]
  public void InvalidPayloadDoesNotProduceTypedError()
  {
    var exception = new VouchaApiException(HttpStatusCode.BadRequest, "not-json");

    Assert.Null(exception.ErrorCode);
    Assert.Null(exception.ApiMessage);
    Assert.False(exception.IsEmailVerificationRequired);
  }

  [Fact]
  public void ConstructorPreservesMessageInnerExceptionAndStatusCode()
  {
    var innerException = new InvalidOperationException("inner");

    var exception = new VouchaApiException(
        "Request failed.",
        innerException,
        HttpStatusCode.TooManyRequests);

    Assert.Equal("Request failed.", exception.Message);
    Assert.Same(innerException, exception.InnerException);
    Assert.Equal(HttpStatusCode.TooManyRequests, exception.StatusCode);
    Assert.Null(exception.ResponseBody);
  }
}
