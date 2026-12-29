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

  private sealed class RegistrationClock : TimeProvider
  {
    public int Seconds { get; set; }
    public override long GetTimestamp() => Seconds * TimestampFrequency;
  }
}
