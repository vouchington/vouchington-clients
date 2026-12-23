using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.Core.Auth;

public sealed partial class FreshAccountConfirmationViewModel
{
  private static UiMessageKey FailureKey(Exception exception, bool emailVerification) => exception switch
  {
    ReAuthInterruptedException { Reason: ReAuthInterruption.Canceled } =>
        UiMessageKey.SharedReauthConfirmationCanceled,
    ReAuthInterruptedException => UiMessageKey.SharedReauthConfirmationExpired,
    // A coded failure names its recovery; a 403 means only another method can work.
    _ => AccountChangeFailureMessage.KeyFor(exception, AccountChangeContext.ProviderReAuth)
        ?? (emailVerification && exception is VouchaApiException
        {
          StatusCode: System.Net.HttpStatusCode.BadRequest or
              System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.Gone
        }
            ? UiMessageKey.ExtractedMyEmailManagerInvalidOrExpiredVerificationCode9b5b98fe
            : UiMessageKey.ExtractedAuthMfaStepUnableToVerifyPleaseTryAgainB7979b96),
  };
}
