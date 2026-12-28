using System.Runtime.InteropServices;
using System.Text;
using System.Text.Json;
using Voucha.Client.App;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
using Xunit;
using static Voucha.Client.App.WindowsPasskeyNative;

namespace Voucha.Client.Core.Tests.Auth;

public sealed class WindowsPasskeyRegistrationTests
{
  private static readonly Uri Web = new("https://voucha.ai");
  private static readonly AppConfig Trusted = new(Web, WebBaseUrl: Web);

  private static PasskeyRegistrationOptions Options() =>
      JsonSerializer.Deserialize<PasskeyRegistrationOptionsResponse>(
          ApiFixtureLoader.LoadResponse("native.auth.passkeys.registration.options"), VouchaApiJson.Options)!.Options;

  [Fact]
  public void RegistrationBindsTheCeremonyToTheCurrentMemberOriginAndExclusionList()
  {
    using var fake = new Adapter();
    var credential = WindowsPasskeyRegistration.Create(Trusted, "user-1", Options(), 42, CancellationToken.None, fake);
    var fixture = ApiFixtureLoader.ManifestFixtures.Single(item => item.Id == "native.auth.passkeys.registration.verify");
    var expected = fixture.RequestBody!.Value.GetProperty("response");
    Assert.Equal(expected.GetProperty("id").GetString(), credential.GetProperty("id").GetString());
    Assert.Equal(expected.GetProperty("rawId").GetString(), credential.GetProperty("rawId").GetString());
    Assert.Equal("public-key", credential.GetProperty("type").GetString());
    Assert.True(JsonElement.DeepEquals(expected.GetProperty("response"), credential.GetProperty("response")));
    Assert.True(credential.GetProperty("clientExtensionResults").GetProperty("credProps").GetProperty("rk").GetBoolean());
    Assert.Equal(1, fake.Freed);
  }

  [Fact]
  public void OtherOriginsAndUnsupportedApisNeverActivateRegistration()
  {
    using var fake = new Adapter();
    foreach (var config in new[]
    {
      new AppConfig(Web),
      Trusted with { ApiBaseUrl = new Uri("https://other.example") },
      Trusted with { WebBaseUrl = new Uri("http://voucha.ai") },
      Trusted with { WebBaseUrl = new Uri("https://voucha.ai:8443") },
      Trusted with { WebBaseUrl = new Uri("https://name@voucha.ai") },
    })
    {
      Assert.False(WindowsPasskeyRegistration.Supported(config, fake));
      Assert.Throws<InvalidOperationException>(() =>
          WindowsPasskeyRegistration.Create(config, "user-1", Options(), 42, CancellationToken.None, fake));
    }
    fake.ApiVersion = 2;
    Assert.False(WindowsPasskeyRegistration.Supported(Trusted, fake));
    fake.MissingApi = true;
    Assert.False(WindowsPasskeyRegistration.Supported(Trusted, fake));
    Assert.Equal(0, fake.Calls);
  }

  [Fact]
  public void InvalidChallengeMemberOriginOrSelectionNeverReachesWindows()
  {
    using var fake = new Adapter();
    var options = Options();
    foreach (var invalid in new[]
    {
      options with { Rp = options.Rp with { Id = "other.example" } },
      options with { User = options.User with { Id = "AQID" } },
      options with { User = options.User with { Name = "invalid\0name" } },
      options with { Challenge = "AQID" },
      options with { Challenge = "bad data!" },
      options with { Attestation = "direct" },
      options with { ExcludeCredentials = [new("bad!", "public-key", null)] },
      options with { PubKeyCredParams = [new("public-key", 0)] },
      options with { AuthenticatorSelection = options.AuthenticatorSelection with { UserVerification = "invalid" } },
      options with { AuthenticatorSelection = options.AuthenticatorSelection with { RequireResidentKey = true } },
    })
    {
      Assert.Throws<InvalidOperationException>(() =>
          WindowsPasskeyRegistration.Create(Trusted, "user-1", invalid, 42, CancellationToken.None, fake));
    }
    Assert.Equal(0, fake.Calls);
  }

  [Theory]
  [InlineData(0x800704C7u, true)]
  [InlineData(0x80090036u, true)]
  [InlineData(0x80004005u, false)]
  [InlineData(0u, false)]
  public void WindowsRefusalAndMissingOutputFailClosedAndFreeBuffers(uint status, bool cancelled)
  {
    using var fake = new Adapter { Status = unchecked((int)status), Invalid = true };
    var error = Record.Exception(() =>
        WindowsPasskeyRegistration.Create(Trusted, "user-1", Options(), 42, CancellationToken.None, fake));
    if (cancelled) Assert.IsType<OperationCanceledException>(error);
    else Assert.IsType<InvalidOperationException>(error);
    Assert.Equal(1, fake.Freed);
  }

  [Fact]
  public void CancellationDismissesThePromptAndDiscardsEvenASuccessfulResult()
  {
    using var cancellation = new CancellationTokenSource();
    using var fake = new Adapter { DuringCall = cancellation.Cancel };
    Assert.Throws<OperationCanceledException>(() =>
        WindowsPasskeyRegistration.Create(Trusted, "user-1", Options(), 42, cancellation.Token, fake));
    Assert.True(fake.Cancelled);
    Assert.Equal(1, fake.Freed);
    Assert.Throws<OperationCanceledException>(() =>
        WindowsPasskeyRegistration.Create(Trusted, "user-1", Options(), 42, cancellation.Token, fake));
    Assert.Equal(1, fake.Calls);
  }

  private sealed class Adapter : IWindowsRegistrationApi, IDisposable
  {
    private readonly PasskeyMemory memory = new();
    private readonly Guid operation = Guid.NewGuid();
    public uint ApiVersion { get; set; } = 3;
    public bool MissingApi { get; set; }
    public bool Cancelled { get; private set; }
    public int Calls { get; private set; }
    public int Freed { get; private set; }
    public bool Invalid { get; init; }
    public int Status { get; init; }
    public Action? DuringCall { get; init; }
    public uint Version() => MissingApi ? throw new EntryPointNotFoundException() : ApiVersion;
    public int NewCancellationId(out Guid id) { id = operation; return 0; }
    public int CancelOperation(ref Guid id) { Assert.Equal(operation, id); Cancelled = true; return 0; }

    public int MakeCredential(nint window, ref RelyingParty rp, ref RegistrationUser user, ref BufferList algorithms,
        ref ClientData data, ref CreationOptions options, out nint attestation)
    {
      Calls++;
      Assert.Equal(42, window);
      Assert.Equal("voucha.ai", Marshal.PtrToStringUni(rp.Id));
      Assert.Equal("testuser", Marshal.PtrToStringUni(user.DisplayName));
      Assert.Equal("user-1", Encoding.UTF8.GetString(Read(user.Id, user.Length)));
      Assert.Equal(3u, algorithms.Count);
      var items = algorithms.Items;
      Assert.Equal([-8, -7, -257], Enumerable.Range(0, 3).Select(index =>
          Marshal.PtrToStructure<CredentialParameter>(items + index * Marshal.SizeOf<CredentialParameter>()).Algorithm));
      Assert.Equal("SHA-256", Marshal.PtrToStringUni(data.HashAlgorithm));
      using var json = JsonDocument.Parse(Read(data.Data, data.Length));
      Assert.Equal("webauthn.create", json.RootElement.GetProperty("type").GetString());
      Assert.Equal(WindowsPasskeyRegistrationTests.Options().Challenge, json.RootElement.GetProperty("challenge").GetString());
      Assert.Equal("https://voucha.ai", json.RootElement.GetProperty("origin").GetString());
      Assert.Equal(4u, options.Version);
      Assert.Equal(60_000u, options.Timeout);
      Assert.Equal(1u, options.PreferResidentKey);
      Assert.Equal(1u, options.Attestation);
      Assert.Equal(2u, options.UserVerification);
      Assert.Equal(operation, Marshal.PtrToStructure<Guid>(options.CancellationId));
      Assert.Equal(1u, options.Credentials.Count);
      var excluded = Marshal.PtrToStructure<Credential>(options.Credentials.Items);
      Assert.Equal("synthetic-existing-credential", Encoding.UTF8.GetString(Read(excluded.Id, excluded.Length)));
      var id = "synthetic-new-credential"u8.ToArray();
      var encoded = "fixture-attestation"u8.ToArray();
      var result = new Attestation
      {
        Version = 4,
        ResidentKey = 1,
        Transport = 16,
        CredentialId = memory.Bytes(id),
        CredentialIdLength = (uint)id.Length,
        Object = Invalid ? 0 : memory.Bytes(encoded),
        ObjectLength = (uint)encoded.Length,
      };
      attestation = memory.Allocate(Marshal.SizeOf<Attestation>());
      Marshal.StructureToPtr(result, attestation, false);
      DuringCall?.Invoke();
      return Status;
    }

    public void FreeAttestation(nint attestation) { Assert.NotEqual(0, attestation); Freed++; }
    public void Dispose() => memory.Dispose();
  }
}
