using System.ComponentModel;
using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed class EmailCodeResendTests
{
  private const string LoginFixture = "native.auth.email-address.tokens";
  private const string ReAuthFixture = "native.auth.re-auth.email.tokens";
  private readonly ConfirmationClock clock = new();
  private readonly StubHandler handler = new();

  [Fact]
  public async Task SuccessfulSendDisablesResendUntilTheServerDeadline()
  {
    handler.Respond(HttpStatusCode.OK, ApiFixtureLoader.LoadResponse(LoginFixture));
    using var model = LoginModel();

    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    Assert.Equal(60, model.ResendSecondsRemaining);
    Assert.False(model.CanSendEmailOtp);
    Assert.Equal("Resend in 60s", model.ResendEmailOtpLabel);
    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);
    Assert.Equal(1, handler.Requests);

    var ticked = NextChange(model, nameof(AuthViewModel.ResendSecondsRemaining));
    clock.Advance(TimeSpan.FromSeconds(1));
    await ticked;
    Assert.Equal("Resend in 59s", model.ResendEmailOtpLabel);

    clock.Jump(TimeSpan.FromSeconds(59));
    Assert.True(model.CanSendEmailOtp);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.NativeDotnetAuthResendCode), model.ResendEmailOtpLabel);
  }

  [Fact]
  public async Task MissingResendIntervalMeansNoCountdown()
  {
    handler.Respond(HttpStatusCode.OK, """{"email_address":"a@example.com"}""");
    using var model = LoginModel();

    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    Assert.True(model.HasRequestedEmailOtp);
    Assert.True(model.CanSendEmailOtp);
    Assert.Equal(0, model.ResendSecondsRemaining);
  }

  [Theory]
  [InlineData("25", 25)]
  [InlineData(null, 0)]
  [InlineData("soon", 0)]
  public async Task RecentlySentOpensCodeEntryWithTheRetryAfterCountdown(string? retryAfter, int seconds)
  {
    handler.Respond(
        HttpStatusCode.TooManyRequests,
        ApiFixtureLoader.LoadResponse($"{LoginFixture}.recently-sent"),
        retryAfter);
    using var model = LoginModel();

    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    Assert.True(model.HasRequestedEmailOtp);
    Assert.Equal(seconds, model.ResendSecondsRemaining);
    Assert.Equal(seconds == 0, model.CanSendEmailOtp);
    Assert.Equal(
        UiLocalization.English.Localize(UiMessageKey.ExtractedEmailCodeResendRecentlySent),
        model.StatusMessage);
  }

  [Fact]
  public async Task OtherRateLimitStaysAnErrorWithoutACountdown()
  {
    handler.Respond(
        HttpStatusCode.TooManyRequests,
        """{"code":"RATE_LIMITED","message":"email_code_recently_sent"}""",
        "25");
    using var model = LoginModel();

    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    Assert.False(model.HasRequestedEmailOtp);
    Assert.Equal("email_code_recently_sent", model.StatusMessage);
    Assert.True(model.CanSendEmailOtp);
  }

  [Fact]
  public async Task CountdownAndNoticeDoNotFollowADifferentAddress()
  {
    handler.Respond(
        HttpStatusCode.TooManyRequests,
        ApiFixtureLoader.LoadResponse($"{LoginFixture}.recently-sent"),
        "25");
    using var model = LoginModel();
    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    model.Email = "b@example.com";

    Assert.True(model.CanSendEmailOtp);
    Assert.Equal(0, model.ResendSecondsRemaining);
    Assert.Null(model.StatusMessage);
    model.Email = " A@example.com ";
    Assert.Equal(25, model.ResendSecondsRemaining);
  }

  [Fact]
  public async Task SecondTapWhileTheBotCheckRunsSendsOneRequest()
  {
    handler.Respond(HttpStatusCode.OK, ApiFixtureLoader.LoadResponse(LoginFixture));
    using var model = LoginModel();
    var challenge = new TaskCompletionSource<string>();
    var challenges = 0;
    Task<string> Challenge() { challenges++; return challenge.Task; }

    var first = model.RequestEmailOtpWithChallengeAsync(Challenge, TestContext.Current.CancellationToken);
    Assert.False(model.CanSendEmailOtp);
    await model.RequestEmailOtpWithChallengeAsync(Challenge, TestContext.Current.CancellationToken);
    challenge.SetResult("turnstile");
    await first;
    await model.RequestEmailOtpWithChallengeAsync(Challenge, TestContext.Current.CancellationToken);

    Assert.Equal(1, challenges);
    Assert.Equal(1, handler.Requests);
    Assert.Empty(model.TurnstileToken);
  }

  [Fact]
  public async Task LeavingTheScreenStopsTheTickAndReturningResumesIt()
  {
    handler.Respond(HttpStatusCode.OK, ApiFixtureLoader.LoadResponse(LoginFixture));
    using var model = LoginModel();
    await model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);
    Assert.Equal(1, clock.ActiveTimers);

    model.StopResendCountdown();
    Assert.Equal(0, clock.ActiveTimers);
    clock.Jump(TimeSpan.FromSeconds(40));
    model.ResumeResendCountdown();

    Assert.Equal(20, model.ResendSecondsRemaining);
    Assert.Equal(1, clock.ActiveTimers);
  }

  [Fact]
  public async Task ResponseAfterLeavingTheScreenWaitsForItsReturnToTick()
  {
    handler.Respond(HttpStatusCode.OK, ApiFixtureLoader.LoadResponse(LoginFixture));
    var held = handler.Hold();
    using var model = LoginModel();
    var send = model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    model.StopResendCountdown();
    held.SetResult();
    await send;

    Assert.Equal(60, model.ResendSecondsRemaining);
    Assert.Equal(0, clock.ActiveTimers);
    model.ResumeResendCountdown();
    Assert.Equal(1, clock.ActiveTimers);
  }

  [Fact]
  public async Task RecentlySentResponseForAnEarlierAddressShowsNoNotice()
  {
    handler.Respond(
        HttpStatusCode.TooManyRequests,
        ApiFixtureLoader.LoadResponse($"{LoginFixture}.recently-sent"),
        "25");
    var held = handler.Hold();
    using var model = LoginModel();
    var send = model.RequestEmailOtpAsync(TestContext.Current.CancellationToken);

    model.Email = "b@example.com";
    held.SetResult();
    await send;

    Assert.Null(model.StatusMessage);
    Assert.True(model.CanSendEmailOtp);
    model.Email = "a@example.com";
    Assert.Equal(25, model.ResendSecondsRemaining);
  }

  [Fact]
  public async Task ReAuthSuccessDisablesResendUntilTheServerDeadline()
  {
    handler.Respond(HttpStatusCode.OK, ApiFixtureLoader.LoadResponse(ReAuthFixture));
    var service = ReAuthService();
    using var model = ReAuthModel(service);
    await model.InitializeAsync();

    await model.SendEmailAsync();
    await model.SendEmailAsync();

    Assert.Equal(1, service.EmailRequests);
    Assert.False(model.CanRequestEmail);
    Assert.Equal("Resend in 60s", model.ResendEmailLabel);
    Assert.Null(model.EmailNotice);
    clock.Jump(TimeSpan.FromSeconds(60));
    Assert.True(model.CanRequestEmail);
  }

  [Fact]
  public async Task ReAuthRecentlySentStaysOnCodeEntryWithTheRetryAfterCountdown()
  {
    handler.Respond(
        HttpStatusCode.TooManyRequests,
        ApiFixtureLoader.LoadResponse($"{ReAuthFixture}.recently-sent"),
        "25");
    using var model = ReAuthModel(ReAuthService());
    await model.InitializeAsync();

    await model.SendEmailAsync();

    Assert.True(model.HasSentEmail);
    Assert.Null(model.ErrorMessage);
    Assert.Equal(25, model.ResendSecondsRemaining);
    Assert.Equal(
        UiLocalization.English.Localize(UiMessageKey.ExtractedEmailCodeResendRecentlySent),
        model.EmailNotice);
    model.Cancel();
    Assert.Equal(0, clock.ActiveTimers);
  }

  [Fact]
  public async Task ReAuthOtherRateLimitShowsTheUsualError()
  {
    handler.Respond(HttpStatusCode.TooManyRequests, """{"code":"RATE_LIMITED"}""", "25");
    using var model = ReAuthModel(ReAuthService());
    await model.InitializeAsync();

    await model.SendEmailAsync();

    Assert.False(model.HasSentEmail);
    Assert.NotNull(model.ErrorMessage);
    Assert.True(model.CanRequestEmail);
  }

  [Fact]
  public async Task ReAuthSecondTapWhileInFlightSendsOneRequest()
  {
    var pending = new TaskCompletionSource<EmailCodeSendResult>();
    var service = new FreshAccountProofServiceStub { EmailSend = () => pending.Task };
    using var model = ReAuthModel(service);
    await model.InitializeAsync();

    var first = model.SendEmailAsync();
    Assert.False(model.CanRequestEmail);
    await model.SendEmailAsync();
    pending.SetResult(new EmailCodeSendResult(null, RecentlySent: false));
    await first;

    Assert.Equal(1, service.EmailRequests);
  }

  private VouchaApiClient Client() =>
      new(new HttpClient(handler) { BaseAddress = new Uri("https://api.test") });

  private AuthViewModel LoginModel()
  {
    var store = new ConfirmationSessionStore();
    return new AuthViewModel(
        new AuthenticationService(Client(), store, new UnusedPasskeys()), store, timeProvider: clock)
    {
      Email = "a@example.com",
      TurnstileToken = "turnstile",
    };
  }

  private FreshAccountProofServiceStub ReAuthService()
  {
    var client = Client();
    return new() { EmailSend = () => client.RequestReAuthEmailCodeAsync(TestContext.Current.CancellationToken) };
  }

  private FreshAccountConfirmationViewModel ReAuthModel(IFreshAccountProofService service) => new(
      service, () => "account/device/session", new ConfirmationSessionStore(), UiLocalization.English,
      timeProvider: clock);

  private static Task NextChange(INotifyPropertyChanged model, string name)
  {
    var changed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    model.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == name) changed.TrySetResult();
    };
    return changed.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
  }

  private sealed class StubHandler : HttpMessageHandler
  {
    private Func<HttpResponseMessage> response = () => new(HttpStatusCode.NotFound);
    private Task released = Task.CompletedTask;
    public int Requests { get; private set; }

    /// <summary>Keeps requests pending until the returned source completes.</summary>
    public TaskCompletionSource Hold()
    {
      var source = new TaskCompletionSource();
      released = source.Task;
      return source;
    }

    public void Respond(HttpStatusCode status, string body, string? retryAfter = null) => response = () =>
    {
      var message = new HttpResponseMessage(status) { Content = new StringContent(body) };
      if (retryAfter is not null) message.Headers.TryAddWithoutValidation("Retry-After", retryAfter);
      return message;
    };

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests++;
      await released.WaitAsync(cancellationToken);
      return response();
    }
  }

  private sealed class UnusedPasskeys : IPasskeyAssertionProvider
  {
    public Task<PasskeyAssertionResponse> GetAssertionAsync(
        PasskeyAuthenticationOptions options, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }
}
