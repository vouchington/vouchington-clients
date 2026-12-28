using static Voucha.Client.App.WindowsPasskeyNative;

namespace Voucha.Client.App;

internal interface IWindowsPasskeyOperation
{
  uint Version();
  int NewCancellationId(out Guid id);
  int CancelOperation(ref Guid id);
}

internal interface IWindowsRegistrationApi : IWindowsPasskeyOperation
{
  int MakeCredential(nint window, ref RelyingParty rp, ref RegistrationUser user, ref BufferList algorithms,
      ref ClientData data, ref CreationOptions options, out nint attestation);
  void FreeAttestation(nint attestation);
}

internal interface IWindowsPasskeyApi : IWindowsPasskeyOperation
{
  int GetAssertion(nint window, string rpId, ref ClientData data, ref Options options, out nint assertion);
  void FreeAssertion(nint assertion);
}

internal sealed class WindowsPasskeyApi : IWindowsPasskeyApi, IWindowsRegistrationApi
{
  public uint Version() => WebAuthNGetApiVersionNumber();
  public int NewCancellationId(out Guid id) => WebAuthNGetCancellationId(out id);
  public int CancelOperation(ref Guid id) => WebAuthNCancelCurrentOperation(ref id);
  public int MakeCredential(nint window, ref RelyingParty rp, ref RegistrationUser user, ref BufferList algorithms,
      ref ClientData data, ref CreationOptions options, out nint attestation) =>
      WebAuthNAuthenticatorMakeCredential(window, ref rp, ref user, ref algorithms, ref data, ref options, out attestation);
  public void FreeAttestation(nint attestation) => WebAuthNFreeCredentialAttestation(attestation);
  public int GetAssertion(nint window, string rpId, ref ClientData data, ref Options options, out nint assertion) =>
      WebAuthNAuthenticatorGetAssertion(window, rpId, ref data, ref options, out assertion);
  public void FreeAssertion(nint assertion) => WebAuthNFreeAssertion(assertion);
}
