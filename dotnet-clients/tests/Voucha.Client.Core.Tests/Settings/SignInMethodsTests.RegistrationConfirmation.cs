using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Settings;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Settings;

public sealed partial class SignInMethodsTests
{
  [Theory]
  [InlineData(29, "first")]
  [InlineData(30, "second")]
  public async Task PlatformCancellationRetainsOnlyUnusedUnexpiredConfirmation(int elapsed, string expected)
  {
    using var handler = new RecordingHandler([
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    var clock = new RegistrationClock();
    var confirmation = new Confirmation("first", "second") { Clock = clock };
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    await model.AddPasskeyAsync((_, _) => throw new OperationCanceledException());
    Assert.Single(handler.Requests);
    clock.Seconds = elapsed;
    await model.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "opaque" })));
    Assert.Equal(expected, Field(handler.Requests[2], "re_auth_token"));
    Assert.Equal(elapsed == 30 ? 2 : 1, confirmation.Prompts.Count);
    Assert.Single(model.Methods);
  }

  [Fact]
  public async Task RemovalConfirmationDiscardsCanceledRegistrationProof()
  {
    using var handler = new RecordingHandler([
        Fixture("passkeys.list"),
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.options"),
        Fixture("passkeys.registration.verify"),
    ]);
    using var http = Client(handler);
    var confirmation = new Confirmation("first", null, "second") { Clock = new RegistrationClock() };
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    await model.LoadMoreAsync();
    await model.AddPasskeyAsync((_, _) => throw new OperationCanceledException());
    await model.RemoveAsync(Assert.Single(model.Methods));
    await model.AddPasskeyAsync((_, _) => Task.FromResult(JsonSerializer.SerializeToElement(new { id = "opaque" })));
    Assert.Equal("second", Field(handler.Requests[3], "re_auth_token"));
  }

  [Fact]
  public async Task ExpiryWhileFetchingOptionsDoesNotStartCredentialCreation()
  {
    using var handler = new RecordingHandler([Fixture("passkeys.registration.options")]);
    using var http = Client(handler);
    var clock = new RegistrationClock();
    var confirmation = new Confirmation("first")
    {
      Clock = clock,
      SameBinding = () =>
      {
        if (handler.Requests.Count > 0) clock.Seconds = 30;
        return true;
      },
    };
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    var invoked = false;
    await model.AddPasskeyAsync((_, _) =>
    {
      invoked = true;
      throw new OperationCanceledException();
    });
    Assert.False(invoked);
    Assert.Equal("/api/v1/auth/passkeys/registration/options", Assert.Single(handler.Requests).PathAndQuery);
  }

  [Fact]
  public async Task ProofExpiringInsidePlatformPromptNeverReachesVerification()
  {
    using var handler = new RecordingHandler([Fixture("passkeys.registration.options"), Fixture("passkeys.list")]);
    using var http = Client(handler);
    var clock = new RegistrationClock();
    var confirmation = new Confirmation("first") { Clock = clock };
    using var model = new SignInMethodsViewModel(new VouchaApiClient(http, confirmation), new Sessions(), true, Recovery());
    await model.AddPasskeyAsync((_, _) =>
    {
      clock.Seconds = 30;
      return Task.FromResult(JsonSerializer.SerializeToElement(new { id = "opaque" }));
    });
    Assert.Equal(["/api/v1/auth/passkeys/registration/options", "/api/v1/auth/passkeys"],
        handler.Requests.Select(request => request.PathAndQuery));
  }

  private sealed class RegistrationClock : TimeProvider
  {
    public int Seconds { get; set; }
    public override long GetTimestamp() => Seconds * TimestampFrequency;
  }
}
