using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed class FreshAccountRecoveryTests
{
  private const string Coded = """{"code":"MFA_REAUTH_REQUIRED"}""";

  public static TheoryData<HttpStatusCode, string, UiMessageKey> Rejections => new()
  {
    { HttpStatusCode.Forbidden, Coded, UiMessageKey.SharedReauthConfirmationChooseAnotherMethod },
    { HttpStatusCode.Gone, Coded, UiMessageKey.SharedReauthConfirmationExpired },
    { HttpStatusCode.Unauthorized, Coded, UiMessageKey.SharedReauthConfirmationExpired },
    { HttpStatusCode.Forbidden, """{"code":"ACCOUNT_SUSPENDED"}""",
        UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96 },
  };

  [Theory]
  [MemberData(nameof(Rejections))]
  public async Task LinkedProofFailuresNameTheRecoveryAndKeepMethodSelection(
      HttpStatusCode status, string body, UiMessageKey expected)
  {
    var service = new FreshAccountProofServiceStub
    {
      Verification = () => Task.FromException<string>(new VouchaApiException(status, body)),
    };
    using var model = New(service);
    await model.InitializeAsync();

    await model.VerifyProviderAsync("github");

    Assert.Equal(UiLocalization.English.Localize(expected), model.ErrorMessage);
    Assert.False(model.IsBusy);
    Assert.False(model.Completion.IsCompleted);
    service.Verification = () => Task.FromResult("other-proof");
    await model.VerifyProviderAsync("google");
    Assert.Equal("other-proof", (await model.Completion).Consume());
  }

  public static TheoryData<ReAuthInterruption, UiMessageKey> Interruptions => new()
  {
    { ReAuthInterruption.Expired, UiMessageKey.SharedReauthConfirmationExpired },
    { ReAuthInterruption.Canceled, UiMessageKey.SharedReauthConfirmationCanceled },
  };

  [Theory]
  [MemberData(nameof(Interruptions))]
  public async Task InterruptedProviderStaysOpenWithItsMessage(ReAuthInterruption reason, UiMessageKey expected)
  {
    var service = new FreshAccountProofServiceStub
    {
      Verification = () => Task.FromException<string>(new ReAuthInterruptedException(reason)),
    };
    using var model = New(service);
    await model.InitializeAsync();

    await model.VerifyProviderAsync("github");

    Assert.Equal(UiLocalization.English.Localize(expected), model.ErrorMessage);
    Assert.False(model.Completion.IsCompleted);
  }

  [Fact]
  public async Task NetworkTimeoutStaysOpenWithoutClaimingTheUserCanceled()
  {
    var service = new FreshAccountProofServiceStub
    {
      Verification = () => Task.FromException<string>(new TaskCanceledException("timeout", new TimeoutException())),
    };
    using var model = New(service);
    await model.InitializeAsync();

    await model.VerifyProviderAsync("github");

    Assert.Equal(UiLocalization.English.Localize(
        UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96), model.ErrorMessage);
    Assert.False(model.Completion.IsCompleted);
  }

  private static FreshAccountConfirmationViewModel New(FreshAccountProofServiceStub service) =>
      new(service, () => "session", new ConfirmationSessionStore(), UiLocalization.English);
}
