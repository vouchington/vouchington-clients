using System.Runtime.InteropServices;

namespace Voucha.Client.App;

// Microsoft webauthn.h: assertion options v3 / assertion v1 and creation options v4 / attestation v4.
internal static class WindowsPasskeyNative
{
  [StructLayout(LayoutKind.Sequential)]
  internal struct ClientData
  {
    internal uint Version, Length;
    internal nint Data, HashAlgorithm;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct Credential
  {
    internal uint Version, Length;
    internal nint Id, Type;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct BufferList
  {
    internal uint Count;
    internal nint Items;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct Options
  {
    internal uint Version, Timeout;
    internal BufferList Credentials, Extensions;
    internal uint Attachment, UserVerification, Flags;
    internal nint AppId, UsedAppId, CancellationId;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct Assertion
  {
    internal uint Version, AuthenticatorDataLength;
    internal nint AuthenticatorData;
    internal uint SignatureLength;
    internal nint Signature;
    internal Credential Credential;
    internal uint UserIdLength;
    internal nint UserId;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct RelyingParty
  {
    internal uint Version;
    internal nint Id, Name, Icon;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct RegistrationUser
  {
    internal uint Version, Length;
    internal nint Id, Name, Icon, DisplayName;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct CredentialParameter
  {
    internal uint Version;
    internal nint Type;
    internal int Algorithm;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct CreationOptions
  {
    internal uint Version, Timeout;
    internal BufferList Credentials, Extensions;
    internal uint Attachment, RequireResidentKey, UserVerification, Attestation, Flags;
    internal nint CancellationId, ExcludeList;
    internal uint EnterpriseAttestation, LargeBlobSupport, PreferResidentKey;
  }

  [StructLayout(LayoutKind.Sequential)]
  internal struct Attestation
  {
    internal uint Version;
    internal nint Format;
    internal uint AuthenticatorDataLength;
    internal nint AuthenticatorData;
    internal uint AttestationLength;
    internal nint AttestationData;
    internal uint DecodeType;
    internal nint Decoded;
    internal uint ObjectLength;
    internal nint Object;
    internal uint CredentialIdLength;
    internal nint CredentialId;
    internal BufferList Extensions;
    internal uint Transport, EnterpriseAttestation, LargeBlobSupported, ResidentKey;
  }

  [DllImport("webauthn.dll", ExactSpelling = true)]
  internal static extern int WebAuthNAuthenticatorMakeCredential(nint window, ref RelyingParty rp,
      ref RegistrationUser user, ref BufferList algorithms, ref ClientData clientData, ref CreationOptions options,
      out nint attestation);

  [DllImport("webauthn.dll", ExactSpelling = true)]
  internal static extern void WebAuthNFreeCredentialAttestation(nint attestation);

  [DllImport("webauthn.dll", ExactSpelling = true)]
  internal static extern uint WebAuthNGetApiVersionNumber();

  [DllImport("webauthn.dll", ExactSpelling = true)]
  internal static extern int WebAuthNGetCancellationId(out Guid cancellationId);

  [DllImport("webauthn.dll", ExactSpelling = true)]
  internal static extern int WebAuthNCancelCurrentOperation(ref Guid cancellationId);

  [DllImport("webauthn.dll", ExactSpelling = true, CharSet = CharSet.Unicode)]
  internal static extern int WebAuthNAuthenticatorGetAssertion(nint window, string rpId,
      ref ClientData clientData, ref Options options, out nint assertion);

  [DllImport("webauthn.dll", ExactSpelling = true)]
  internal static extern void WebAuthNFreeAssertion(nint assertion);

  internal static byte[] Read(nint pointer, uint length)
  {
    if (length > 1_048_576 || (length > 0 && pointer == 0))
      throw new InvalidOperationException("Windows returned invalid passkey data.");
    var bytes = new byte[checked((int)length)];
    if (bytes.Length > 0) Marshal.Copy(pointer, bytes, 0, bytes.Length);
    return bytes;
  }

  internal sealed class PasskeyMemory : IDisposable
  {
    private readonly List<nint> allocations = [];
    internal nint Allocate(int length)
    {
      var pointer = Marshal.AllocHGlobal(Math.Max(length, 1));
      allocations.Add(pointer);
      return pointer;
    }
    internal nint Bytes(byte[] bytes)
    {
      var pointer = Allocate(bytes.Length);
      Marshal.Copy(bytes, 0, pointer, bytes.Length);
      return pointer;
    }
    internal nint Text(string value)
    {
      var pointer = Marshal.StringToHGlobalUni(value);
      allocations.Add(pointer);
      return pointer;
    }
    public void Dispose()
    {
      foreach (var pointer in allocations) Marshal.FreeHGlobal(pointer);
    }
  }
}
