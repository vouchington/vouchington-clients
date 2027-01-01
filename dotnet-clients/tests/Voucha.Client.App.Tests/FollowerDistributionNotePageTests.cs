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
    using var http = new HttpClient(new LimitsHandler()) { BaseAddress = new Uri("https://api.test") };
    using var state = new FollowerDistributionViewModel(new FriendsService([]), new VouchaApiClient(http),
        FollowerDistributionTargetKind.Post, "post-1", session);
    await state.LoadRecipientLimitAsync(TestContext.Current.CancellationToken);
    var page = new FollowerDistributionSendPage(state, "viewer", session, new AppConfig(http.BaseAddress), share);
    var action = Assert.Single(Descendants<Button>(page), b => b.Text == (share ? "Share with followers" : "Send"));
    var note = Assert.Single(Descendants<Editor>(page), input => input.AutomationId == "follower-note");
    var audience = Assert.Single(Descendants<Label>(page), label => label.AutomationId == "follower-profile-audience");
    Assert.Equal(share, audience.IsVisible);
    Assert.Equal("On your profile: Mutual followers", FollowerDistributionActions.ActionTitle(state));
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

  private sealed class Member : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User("viewer", "viewer", SharesVisibility: "mutual_followers"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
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
