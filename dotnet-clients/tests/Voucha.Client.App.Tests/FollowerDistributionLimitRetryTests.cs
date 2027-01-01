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
  [InlineData(true, false)]
  [InlineData(false, false)]
  [InlineData(true, true)]
  [InlineData(false, true)]
  public async Task RetryNoteLimitPreservesDraftAndAudienceUntilAccountChanges(bool share, bool changeAccount)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var session = new LimitSession();
    using var handler = new RetriedLimits();
    using var http = new HttpClient(new ViewerIdentity(handler)) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "post-1", session);
    var token = TestContext.Current.CancellationToken;
    if (share) await state.CheckAudienceAsync(TestContext.Current.CancellationToken);
    await state.LoadRecipientLimitAsync(token);
    if (!share)
    {
      state.SetAudience(true);
      Assert.True(state.ToggleSelection(new User("chosen", "recipient")));
    }
    var page = new FollowerDistributionSendPage(state, "viewer", session, new AppConfig(http.BaseAddress), share);
    var retry = Assert.Single(Descendants<Button>(page), b => b.AutomationId == "follower-note-retry");
    var explanation = Assert.Single(Descendants<Label>(page), label => label.AutomationId == "follower-note-limit");
    var note = Assert.Single(Descendants<Editor>(page));
    var send = Assert.Single(Descendants<Button>(page), b => b.Text == (share ? "Share with followers" : "Send"));
    var audience = Assert.Single(Descendants<Label>(page), label => label.AutomationId == "follower-profile-audience");
    Assert.False(note.IsEnabled);
    Assert.True(retry.IsVisible && retry.IsEnabled);
    Assert.Equal("Service temporarily unavailable. Please try again later.", explanation.Text);
    note.Text = "draft";
    Assert.False(send.IsEnabled);
    var failedAgain = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var hidden = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    retry.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName == nameof(Button.IsEnabled) && retry.IsEnabled) failedAgain.TrySetResult();
      if (args.PropertyName == nameof(Button.IsVisible) && !retry.IsVisible) hidden.TrySetResult();
    };

    ((IButtonController)retry).SendClicked();
    await AwaitComposerTransitionAsync(failedAgain.Task, "retry button re-enabled after failure", token);
    Assert.Equal(2, handler.Requests);
    Assert.True(retry.IsVisible);
    Assert.False(note.IsEnabled);
    Assert.Equal("draft", note.Text);
    ((IButtonController)retry).SendClicked();
    await AwaitComposerTransitionAsync(handler.Started.Task, "next limit request started", token);
    Assert.False(retry.IsEnabled);
    ((IButtonController)retry).SendClicked();
    Assert.Equal(3, handler.Requests);
    if (changeAccount) session.SwitchAccount();
    handler.Release.SetResult();
    await AwaitComposerTransitionAsync(hidden.Task, "retry button hidden", token);

    Assert.Equal(!changeAccount, note.IsEnabled);
    Assert.False(send.IsEnabled);
    if (changeAccount)
    {
      Assert.Null(state.NoteLimit);
      Assert.Empty(explanation.Text);
      return;
    }

    Assert.Equal("Use 3 characters or fewer.", explanation.Text);
    Assert.Equal("draft", note.Text);
    Assert.Equal("draft", state.Note);
    if (share) Assert.Equal("On your profile: Mutual followers", audience.Text);
    else Assert.Equal("chosen", Assert.Single(state.SelectedRecipients).Id);
    note.Text = "abc";
    Assert.True(send.IsEnabled);
  }

  private static async Task AwaitComposerTransitionAsync(Task signal, string transition, CancellationToken token)
  {
    var transitionDeadline = TimeSpan.FromSeconds(5);
    try { await signal.WaitAsync(transitionDeadline, token); }
    catch (TimeoutException error) { throw new TimeoutException($"Missing composer transition: {transition}", error); }
  }

  private sealed class LimitSession : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged;
    public SessionSnapshot Current { get; private set; } = new(new User("viewer", "viewer", SharesVisibility: "mutual_followers"));
    public void RestoreSilently(SessionSnapshot snapshot) => Current = snapshot;
    public void SwitchAccount(bool notify = false)
    {
      Current = new(new User("other", "other"));
      if (notify) SessionChanged?.Invoke(this, new SessionChangedEventArgs(Current));
    }
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }

  private sealed class RetriedLimits : HttpMessageHandler
  {
    public int Requests { get; private set; }
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource Release { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      Assert.Equal(HttpMethod.Get, request.Method);
      Assert.Equal("/api/v1/content-limits", request.RequestUri!.AbsolutePath);
      if (++Requests <= 2) return new HttpResponseMessage(HttpStatusCode.ServiceUnavailable);
      Started.SetResult();
      await Release.Task.WaitAsync(cancellationToken);
      return new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent("""{"follower_distribution_note_max":3,"follower_distribution_recipients_max":2}"""),
      };
    }
  }
}
