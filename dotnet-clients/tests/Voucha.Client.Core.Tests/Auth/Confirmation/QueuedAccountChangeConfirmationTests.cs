using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Auth;

public sealed class QueuedAccountChangeConfirmationTests
{
  [Fact]
  public async Task QueuedRequestWhoseAccountChangedOpensNoDialogAndSendsNothing()
  {
    using var confirmation = new QueuedConfirmation();
    var handler = new CountingHandler();
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var client = new VouchaApiClient(http, confirmation);
    var first = client.SendAsync(VouchaApiEndpoints.DisconnectBlueskyAccount(), TestContext.Current.CancellationToken);
    var queued = client.SendAsync(VouchaApiEndpoints.RotateApiKey("key"), TestContext.Current.CancellationToken);

    confirmation.Binding = "account-b";
    confirmation.Finish.SetResult(new AccountChangeProof("first-proof", () => false));

    await Assert.ThrowsAsync<AccountChangeNotSentException>(() => first);
    await Assert.ThrowsAsync<AccountChangeNotSentException>(() => queued);
    Assert.Equal(1, confirmation.Dialogs);
    Assert.Equal(0, handler.Requests);
  }

  [Fact]
  public async Task QueuedRequestForTheSameAccountOpensItsDialogAfterTheFirst()
  {
    using var queue = new QueuedAccountChangeConfirmation();
    var held = new TaskCompletionSource<AccountChangeProof>(TaskCreationOptions.RunContinuationsAsynchronously);
    var shown = 0;
    Task<AccountChangeProof> Confirm() => queue.ConfirmAsync(() => "account-a",
        _ => ++shown == 1 ? held.Task : Task.FromResult(new AccountChangeProof("second", () => true)),
        TestContext.Current.CancellationToken);

    var first = Confirm();
    var second = Confirm();
    Assert.Equal(1, shown);
    held.SetResult(new AccountChangeProof("first", () => true));

    Assert.Equal("first", (await first).Consume());
    Assert.Equal("second", (await second).Consume());
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AccountChangeBeforeTheDialogOpensIsNeverRebound(bool signedOut)
  {
    using var queue = new QueuedAccountChangeConfirmation();
    string? binding = "account-a";

    await Assert.ThrowsAsync<OperationCanceledException>(() => queue.ConfirmAsync(() => binding, async bound =>
    {
      // The hop to the main thread: the session changes before the dialog is built.
      binding = signedOut ? null : "account-b";
      using var model = new FreshAccountConfirmationViewModel(new FreshAccountProofServiceStub(), bound,
          new ConfirmationSessionStore(), UiLocalization.English);
      return await model.Completion;
    }, TestContext.Current.CancellationToken));
  }

  [Fact]
  public async Task SignedOutRequestIsCancelledBeforeAnyDialog()
  {
    using var queue = new QueuedAccountChangeConfirmation();
    await Assert.ThrowsAsync<OperationCanceledException>(() => queue.ConfirmAsync(() => null,
        _ => throw new InvalidOperationException("No dialog may open"), TestContext.Current.CancellationToken));
  }

  private sealed class QueuedConfirmation : IAccountChangeConfirmation, IDisposable
  {
    private readonly QueuedAccountChangeConfirmation queue = new();
    public string Binding { get; set; } = "account-a";
    public int Dialogs { get; private set; }
    public TaskCompletionSource<AccountChangeProof> Finish { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<AccountChangeProof> ConfirmAsync(
        UiMessageKey? description = null, CancellationToken cancellationToken = default) =>
        queue.ConfirmAsync(() => Binding, _ => { Dialogs++; return Finish.Task; }, cancellationToken);

    public Func<bool> PinSession() => QueuedAccountChangeConfirmation.PinSession(() => Binding);

    public void Dispose() => queue.Dispose();
  }

  private sealed class CountingHandler : HttpMessageHandler
  {
    public int Requests { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests++;
      return Task.FromResult(new HttpResponseMessage { Content = new StringContent("{}"), RequestMessage = request });
    }
  }
}
