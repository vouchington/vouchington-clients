using System.Buffers.Text;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using static Voucha.Client.App.WindowsPasskeyNative;

namespace Voucha.Client.App;

internal static class WindowsPasskeyRegistration
{
  internal static bool Supported(AppConfig config, IWindowsRegistrationApi native)
  {
    if (config.ApiBaseUrl is not { IsAbsoluteUri: true } api || api.AbsoluteUri != AppConfig.DefaultApiBaseUrl + "/" ||
        config.WebBaseUrl is not { IsAbsoluteUri: true } web || web.AbsoluteUri != AppConfig.DefaultWebBaseUrl + "/")
      return false;
    try
    {
      // WebAuthn API v3 supports the v4 resident-key preference and attestation fields.
      return native.Version() >= 3;
    }
    catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException)
    {
      return false;
    }
  }

  internal static JsonElement Create(AppConfig config, string accountId, PasskeyRegistrationOptions request,
      nint window, CancellationToken token, IWindowsRegistrationApi native)
  {
    token.ThrowIfCancellationRequested();
    if (window == 0 || !Supported(config, native) || request is null ||
        request.Rp is not { Name: "Vouchington" } rp || rp.Id != config.ApiBaseUrl.IdnHost ||
        request.User is not { } user || !ValidText(user.Name) || !ValidText(user.DisplayName) ||
        request.Attestation != "none" || request.Timeout is <= 0 or > 60_000 ||
        request.AuthenticatorSelection is not { ResidentKey: "preferred", RequireResidentKey: false } selection ||
        request.Extensions is not { CredProps: true } ||
        request.PubKeyCredParams is not { Count: > 0 and <= 3 } ||
        request.PubKeyCredParams.Any(parameter => parameter is not { Type: "public-key", Alg: -8 or -7 or -257 }) ||
        request.ExcludeCredentials is null)
      throw new InvalidOperationException("Unsupported passkey registration request.");

    var userId = Decode(user.Id, 64);
    if (!userId.AsSpan().SequenceEqual(Encoding.UTF8.GetBytes(accountId)) || Decode(request.Challenge, 64).Length < 16)
      throw new InvalidOperationException("Invalid passkey registration identity or challenge.");
    var client = JsonSerializer.SerializeToUtf8Bytes(new
    {
      type = "webauthn.create",
      challenge = request.Challenge,
      origin = config.ApiBaseUrl.GetLeftPart(UriPartial.Authority),
    });

    using var memory = new PasskeyMemory();
    var relyingParty = new RelyingParty { Version = 1, Id = memory.Text(rp.Id), Name = memory.Text(rp.Name) };
    var entity = new RegistrationUser
    {
      Version = 1,
      Id = memory.Bytes(userId),
      Length = (uint)userId.Length,
      Name = memory.Text(user.Name),
      DisplayName = memory.Text(user.DisplayName),
    };
    var data = new ClientData
    {
      Version = 1,
      Data = memory.Bytes(client),
      Length = (uint)client.Length,
      HashAlgorithm = memory.Text("SHA-256"),
    };
    var type = memory.Text("public-key");
    var algorithms = NativeList(memory, request.PubKeyCredParams.Select(parameter => new CredentialParameter
    {
      Version = 1,
      Type = type,
      Algorithm = parameter.Alg,
    }).ToArray());
    var options = new CreationOptions
    {
      Version = 4,
      Timeout = (uint)request.Timeout,
      PreferResidentKey = 1,
      Attestation = 1,
      UserVerification = selection.UserVerification switch
      {
        "required" => 1,
        "preferred" => 2,
        "discouraged" => 3,
        _ => throw new InvalidOperationException("Unknown user verification requirement."),
      },
      Credentials = NativeList(memory, request.ExcludeCredentials.Select(credential =>
      {
        if (credential is not { Type: "public-key" }) throw new InvalidOperationException("Invalid exclusion.");
        var id = Decode(credential.Id, 1023);
        return new Credential { Version = 1, Id = memory.Bytes(id), Length = (uint)id.Length, Type = type };
      }).ToArray()),
    };
    if (native.NewCancellationId(out var cancellationId) != 0)
      throw new InvalidOperationException("Windows could not prepare passkey registration.");
    options.CancellationId = memory.Allocate(Marshal.SizeOf<Guid>());
    Marshal.StructureToPtr(cancellationId, options.CancellationId, false);
    using var registration = token.Register(() => _ = native.CancelOperation(ref cancellationId));
    token.ThrowIfCancellationRequested();
    nint result = 0;
    try
    {
      var status = native.MakeCredential(window, ref relyingParty, ref entity, ref algorithms, ref data, ref options, out result);
      token.ThrowIfCancellationRequested();
      if (unchecked((uint)status) is 0x800704C7 or 0x80090036) throw new OperationCanceledException();
      if (status != 0 || result == 0 || Marshal.ReadInt32(result) < 4)
        throw new InvalidOperationException("Windows could not create the passkey.");
      return Complete(Marshal.PtrToStructure<Attestation>(result), client);
    }
    finally
    {
      if (result != 0) native.FreeAttestation(result);
    }
  }

  private static JsonElement Complete(Attestation value, byte[] client)
  {
    if (value.CredentialIdLength is 0 or > 1023 || value.ObjectLength is 0 or > 65536)
      throw new InvalidOperationException("Invalid Windows passkey attestation.");
    var id = Base64Url.EncodeToString(Read(value.CredentialId, value.CredentialIdLength));
    var transport = value.Transport switch
    {
      1 => "usb",
      2 => "nfc",
      4 => "ble",
      16 => "internal",
      32 => "hybrid",
      64 => "smart-card",
      _ => null,
    };
    return JsonSerializer.SerializeToElement(new
    {
      id,
      rawId = id,
      type = "public-key",
      response = new
      {
        clientDataJSON = Base64Url.EncodeToString(client),
        attestationObject = Base64Url.EncodeToString(Read(value.Object, value.ObjectLength)),
        transports = transport is null ? Array.Empty<string>() : [transport],
      },
      clientExtensionResults = new { credProps = new { rk = value.ResidentKey != 0 } },
    });
  }

  private static BufferList NativeList<T>(PasskeyMemory memory, T[] values) where T : struct
  {
    if (values.Length == 0) return default;
    var size = Marshal.SizeOf<T>();
    var pointer = memory.Allocate(checked(values.Length * size));
    for (var i = 0; i < values.Length; i++) Marshal.StructureToPtr(values[i], pointer + i * size, false);
    return new BufferList { Count = (uint)values.Length, Items = pointer };
  }

  private static bool ValidText(string value) => !string.IsNullOrWhiteSpace(value) && !value.Contains('\0');

  private static byte[] Decode(string value, int maximum)
  {
    if (string.IsNullOrEmpty(value) || value.Length > 2 * maximum || !Base64Url.IsValid(value))
      throw new InvalidOperationException("Invalid passkey data.");
    var bytes = Base64Url.DecodeFromChars(value);
    if (bytes.Length == 0 || bytes.Length > maximum || Base64Url.EncodeToString(bytes) != value)
      throw new InvalidOperationException("Invalid passkey data.");
    return bytes;
  }
}
