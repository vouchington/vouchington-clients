using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  private readonly IAccountChangeConfirmation accountChangeConfirmation;

  public VouchaApiClient(HttpClient httpClient, IAccountChangeConfirmation accountChangeConfirmation)
      : this(httpClient, null, accountChangeConfirmation)
  {
  }

  internal Func<bool> PinAccountSession() => accountChangeConfirmation.PinSession();

  internal Task<AccountChangeProof> ConfirmPasskeyRegistrationAsync(CancellationToken cancellationToken) =>
      accountChangeConfirmation.ConfirmAsync(
          Localization.UiMessageKey.ExtractedMyPasskeyManagerAddPasskeyFfc92f64, cancellationToken);

  internal Task<AccountChangeProof> ConfirmAuthenticatorVerificationAsync(CancellationToken cancellationToken) =>
      accountChangeConfirmation.ConfirmAsync(
          Localization.UiMessageKey.ExtractedTotpManagerSetupFlowVerifyAndSave42090fcb, cancellationToken);

  internal Task<ConfirmationPasskeyPage> FetchConfirmationPasskeysAsync(
      string? after, CancellationToken cancellationToken) =>
      SendAsync<ConfirmationPasskeyPage>(VouchaApiEndpoints.ConfirmationPasskeys(after), cancellationToken);

  private async Task<ApiRequest> ConfirmAccountChangeAsync(ApiRequest request, CancellationToken cancellationToken)
  {
    if (request.ConfirmationFactory is not { } createRequest) return request;
    try
    {
      var proof = await accountChangeConfirmation.ConfirmAsync(request.ConfirmationDescription, cancellationToken)
          .ConfigureAwait(false);
      cancellationToken.ThrowIfCancellationRequested();
      var confirmed = createRequest(proof.Consume());
      return request.BindConfirmedSession is { } bind ? confirmed with { ExpectedSessionEpoch = bind() } : confirmed;
    }
    // A network timeout is reported as a cancellation too; it stays an ordinary failure.
    catch (OperationCanceledException ex) when (ex.InnerException is not TimeoutException)
    {
      throw new AccountChangeNotSentException(ex.Message, ex);
    }
    catch (Exception ex)
    {
      UnsentRequest.Mark(ex);
      throw;
    }
  }
}
