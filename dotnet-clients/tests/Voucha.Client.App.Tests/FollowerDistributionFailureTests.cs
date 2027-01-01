using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.FollowerDistributions;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class FollowerDistributionRecipientAvatarTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ComposerShowsOnlySafeFailureGuidanceAndKeepsTheNoteAndAudience(bool share)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var session = new Member();
    var clock = new FailureClock();
    using var handler = new Refusals();
    using var http = new HttpClient(new ViewerIdentity(handler)) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "post-1", session, clock);
    if (share) await state.CheckAudienceAsync(TestContext.Current.CancellationToken);
    await state.LoadRecipientLimitAsync(TestContext.Current.CancellationToken);
    if (!share)
    {
      state.SetAudience(true);
      state.ToggleSelection(new User("01900000-0000-7000-8000-000000000550", "recipient"));
    }
    var page = new FollowerDistributionSendPage(state, "viewer", session, new AppConfig(http.BaseAddress), share);
    var send = Assert.Single(Descendants<Button>(page), b => b.Text == (share ? "Share with followers" : "Send"));
    var cancel = Assert.Single(Descendants<Button>(page), b => b.AutomationId == "follower-distribution-cancel");
    var error = Assert.Single(Descendants<Label>(page), b => b.AutomationId == "follower-distribution-error");
    var note = Assert.Single(Descendants<Editor>(page));
    note.Text = "draft";
    var deadline = clock.Now.AddSeconds(65).ToString("G", UiCopy.CurrentLocalization.Culture);
    await TryAsync("Too many requests. Please try again later. " + deadline);
    clock.Now = clock.Now.AddSeconds(15);
    note.Text = "updated";
    Assert.Equal("Too many requests. Please try again later. " + deadline, error.Text);
    await TryAsync("Service temporarily unavailable. Please try again later.");
    await TryAsync("Unable to connect. Please try again.");
    await TryAsync("This note violates the content policy. Edit it and try again.");
    await TryAsync("Service temporarily unavailable. Please try again later.");
    await TryAsync("Service temporarily unavailable. Please try again later.");
    await TryAsync(share ? "Unable to share with followers." : "Unable to send to followers.");
    Assert.Equal(7, handler.Submissions);

    async Task TryAsync(string expected)
    {
      var draft = note.Text;
      var restored = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
      cancel.PropertyChanged += (_, args) =>
      {
        if (args.PropertyName == nameof(Button.IsEnabled) && cancel.IsEnabled) restored.TrySetResult();
      };
      Assert.True(send.IsEnabled);
      ((IButtonController)send).SendClicked();
      await AwaitComposerTransitionAsync(restored.Task, "failure restores Cancel", TestContext.Current.CancellationToken);
      Assert.Equal(expected, error.Text);
      Assert.Equal(draft, note.Text);
      Assert.Equal(draft, state.Note);
      if (share) Assert.Equal("On your profile: Mutual followers", FollowerDistributionActions.ActionTitle(state));
      else Assert.Equal("01900000-0000-7000-8000-000000000550", Assert.Single(state.SelectedRecipients).Id);
    }
  }

  private sealed class FailureClock : TimeProvider
  {
    public DateTimeOffset Now { get; set; } = new(2027, 1, 1, 14, 0, 0, TimeSpan.Zero);
    public override TimeZoneInfo LocalTimeZone => TimeZoneInfo.Utc;
    public override DateTimeOffset GetUtcNow() => Now;
  }

  private sealed class Refusals : HttpMessageHandler
  {
    public int Submissions { get; private set; }
    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
      if (request.Method == HttpMethod.Get)
        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
        {
          Content = new StringContent("""{"follower_distribution_note_max":20,"follower_distribution_recipients_max":2}"""),
        });

      var code = ++Submissions switch
      {
        1 => HttpStatusCode.TooManyRequests,
        2 => HttpStatusCode.ServiceUnavailable,
        3 => throw new HttpRequestException("private network details"),
        4 => HttpStatusCode.BadRequest,
        5 => HttpStatusCode.BadGateway,
        6 => HttpStatusCode.GatewayTimeout,
        _ => HttpStatusCode.UnprocessableEntity,
      };
      var response = new HttpResponseMessage(code)
      {
        Content = new StringContent(code == HttpStatusCode.BadRequest
            ? """{"message":"private details","code":"MODERATION_VIOLATION"}"""
            : """{"error":{"message":"private details"}}"""),
      };
      if (code == HttpStatusCode.TooManyRequests)
        response.Headers.RetryAfter = new(TimeSpan.FromSeconds(65));
      return Task.FromResult(response);
    }
  }
}
