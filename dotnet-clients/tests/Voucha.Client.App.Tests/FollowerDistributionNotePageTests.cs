using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class FollowerDistributionRecipientAvatarTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task NoteEditorUsesPublishedLimitAndShowsProfileAudienceOnlyForShares(bool share)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var session = new Member();
    using var http = new HttpClient(new ViewerIdentity(new LimitsHandler())) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "post-1", session);
    if (share) await state.CheckAudienceAsync(TestContext.Current.CancellationToken);
    await state.LoadRecipientLimitAsync(TestContext.Current.CancellationToken);
    var page = new FollowerDistributionSendPage(state, "viewer", session, new AppConfig(http.BaseAddress), share);
    var action = Assert.Single(Descendants<Button>(page), b => b.Text == (share ? "Share with followers" : "Send"));
    var note = Assert.Single(Descendants<Editor>(page), input => input.AutomationId == "follower-note");
    var audience = Assert.Single(Descendants<Label>(page), label => label.AutomationId == "follower-profile-audience");
    Assert.Equal(share, audience.IsVisible);
    if (share) Assert.Equal("On your profile: Mutual followers", FollowerDistributionActions.ActionTitle(state));
    if (share) Assert.Equal(FollowerDistributionActions.ActionTitle(state), audience.Text);
    Assert.Contains(Descendants<Label>(page), label => label.Text == "Use 3 characters or fewer.");
    Assert.True(note.IsEnabled);
    Assert.True(action.IsEnabled);
    note.Text = "four";
    Assert.False(action.IsEnabled);
    note.Text = "🐬hi";
    Assert.True(action.IsEnabled);
    Assert.Equal(note.Text, state.Note);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task FailedWithdrawalNeedsAnotherExplicitChoice(bool retry)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var handler = new WithdrawalHandler();
    using var http = new HttpClient(new ViewerIdentity(handler)) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "post-1", new Member());
    await state.CheckAudienceAsync(TestContext.Current.CancellationToken);
    Assert.True(await state.ShareAsync(TestContext.Current.CancellationToken));
    var choices = new Queue<bool>([true, retry]);
    var failures = 0;
    await FollowerDistributionActions.OfferWithdrawalAsync(state,
        () => Task.FromResult(choices.Dequeue()),
        () =>
        {
          Assert.True(state.CanWithdraw);
          Assert.Equal(1, handler.Deletes);
          failures++;
          return Task.CompletedTask;
        });
    Assert.Empty(choices);
    Assert.Equal(1, failures);
    Assert.Equal(retry ? 2 : 1, handler.Deletes);
    Assert.Equal(!retry, state.CanWithdraw);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ComposerCannotCancelDuringPostAndRestoresCancelOnRefusal(bool share)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var session = new Member();
    var handler = new PendingPostHandler();
    using var http = new HttpClient(new ViewerIdentity(handler)) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "post-1", session);
    var token = TestContext.Current.CancellationToken;
    if (share) await state.CheckAudienceAsync(TestContext.Current.CancellationToken);
    await state.LoadRecipientLimitAsync(token);
    var page = new FollowerDistributionSendPage(state, "viewer", session, new AppConfig(http.BaseAddress), share);
    var action = Assert.Single(Descendants<Button>(page), b => b.Text == (share ? "Share with followers" : "Send"));
    var cancel = Assert.Single(Descendants<Button>(page), b => b.AutomationId == "follower-distribution-cancel");
    var note = Assert.Single(Descendants<Editor>(page));
    note.Text = "abc";
    Assert.True(cancel.IsEnabled);
    ((IButtonController)action).SendClicked();
    await handler.Started.Task.WaitAsync(token);
    Assert.False(cancel.IsEnabled);
    Assert.False(action.IsEnabled);
    Assert.False(note.IsEnabled);

    var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    cancel.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(Button.IsEnabled) && cancel.IsEnabled) restored.TrySetResult();
    };
    handler.Response.SetResult(new HttpResponseMessage(HttpStatusCode.BadRequest));
    await restored.Task.WaitAsync(token);
    Assert.True(cancel.IsEnabled);
    Assert.True(action.IsEnabled);
    Assert.True(note.IsEnabled);
    Assert.Equal("abc", note.Text);
  }

  private sealed class PendingPostHandler : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<HttpResponseMessage> Response { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent("""{"follower_distribution_note_max":3,"follower_distribution_recipients_max":2}"""),
        });
      Assert.Equal(HttpMethod.Post, request.Method);
      Started.SetResult();
      return Response.Task.WaitAsync(cancellationToken);
    }
  }

  private sealed class WithdrawalHandler : HttpMessageHandler
  {
    public int Deletes { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Post)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Accepted)
        {
          Content = new StringContent("""{"status":"accepted","distribution_id":"01900000-0000-7000-8000-000000000501"}"""),
        });
      Assert.Equal(HttpMethod.Delete, request.Method);
      Assert.Equal("/api/v1/shares/01900000-0000-7000-8000-000000000501", request.RequestUri!.AbsolutePath);
      return Task.FromResult(new HttpResponseMessage(++Deletes == 1 ? HttpStatusCode.ServiceUnavailable : HttpStatusCode.NoContent));
    }
  }

  private sealed class Member : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("viewer", "viewer", SharesVisibility: "mutual_followers"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class ViewerIdentity(HttpMessageHandler handler) : DelegatingHandler(handler)
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        request.RequestUri!.AbsolutePath == "/api/v1/my/identity"
            ? Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
              Content = new StringContent("""{"identity":{"id":"viewer","username":"viewer","shares_visibility":"mutual_followers"}}"""),
            })
            : base.SendAsync(request, cancellationToken);
  }

  private sealed class LimitsHandler : HttpMessageHandler
  {
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent("""{"follower_distribution_note_max":3,"follower_distribution_recipients_max":2}"""),
        });
  }
}
