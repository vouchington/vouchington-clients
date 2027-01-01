using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class FollowerDistributionRecipientAvatarTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task SessionDismissalDiscardsAnIdentityBodyDeliveredAfterCancellation(bool restoreOriginal)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var token = TestContext.Current.CancellationToken;
    using var body = new LateIdentityBody(token);
    using var handler = new LateIdentity(body);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var session = new LimitSession();
    var original = session.Current;
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "target", session);
    var page = new FollowerDistributionChooserPage(state, "target", session);
    var navigation = new ContentPage().Navigation;
    var choice = page.ShowAsync(navigation, false);
    var lookup = page.LoadAudienceAsync();
    await AwaitComposerTransitionAsync(body.Started.Task, "reading identity response", token);

    session.SwitchAccount(notify: true);
    await AwaitComposerTransitionAsync(choice, "dismissed before reading identity", token);
    Assert.Null(await choice);
    Assert.Empty(navigation.ModalStack);
    Assert.False(lookup.IsCompleted);
    // With the original member eligible again, only cancellation can reject these bytes.
    if (restoreOriginal) session.RestoreSilently(original);
    Assert.Equal(restoreOriginal, state.IsCurrent);
    body.Release.SetResult();
    await AwaitComposerTransitionAsync(lookup, "late identity lookup finished", token);

    Assert.True(body.DeliveredAfterCancellation);
    Assert.False(state.IsCheckingAudience);
    Assert.Null(state.ProfileAudience);
    Assert.False(state.CanShare);
    Assert.Equal(restoreOriginal, state.CanSubmit);
    Assert.False(ChooserButton(page, QuickShare).IsEnabled);
    Assert.Null(await page.Choice);
    Assert.Empty(navigation.ModalStack);
    Assert.Equal(1, handler.Requests);
  }

  private sealed class LateIdentity(Stream body) : HttpMessageHandler
  {
    public int Requests { get; private set; }

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Requests++;
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/my/identity", request.RequestUri!.AbsolutePath);
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StreamContent(body) });
    }
  }

  // Simulate bytes already in transit. The test token still bounds the held read.
  private sealed class LateIdentityBody(CancellationToken testToken) : MemoryStream(
      """{"identity":{"id":"viewer","username":"name","shares_visibility":"followers"}}"""u8.ToArray())
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public bool DeliveredAfterCancellation { get; private set; }

    public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
    {
      Started.TrySetResult();
      await AwaitComposerTransitionAsync(Release.Task, "late identity bytes released", testToken);
      var count = Read(buffer.Span);
      if (count > 0 && cancellationToken.IsCancellationRequested && Position == Length)
        DeliveredAfterCancellation = true;
      return count;
    }
  }
}
