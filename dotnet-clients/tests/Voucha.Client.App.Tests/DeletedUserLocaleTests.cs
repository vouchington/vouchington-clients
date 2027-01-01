using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.FollowerDistributions;
using Voucha.Client.Core.Friends;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.App.Tests;

/// <summary>Views that set "Deleted user" in code follow a language change.</summary>
[Collection(MauiPageTestCollection.Name)]
public sealed class DeletedUserLocaleTests
{
  private static readonly DateTimeOffset Instant = DateTimeOffset.Parse("2026-07-01T10:00:00Z");

  [Fact]
  public async Task FollowerSendPageTranslatesDeletedUserAgainAndShowsUsernames()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var application = new Application();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var scope = UiCopy.PushLocalization(new UiLocalization(locale));
    application.Resources["UiLocaleVersion"] = new UiLocaleVersion(locale);
    using var state = new FollowerDistributionViewModel(
        new FriendsService([new User("unnamed", null), new User("named", "ana-one", Name: "Ana")]),
        new VouchaApiClient(new HttpClient()),
        FollowerDistributionTargetKind.Post,
        "post-1", new SessionStore());
    state.SetAudience(true);
    var page = new FollowerDistributionSendPage(
        state, "viewer", new SessionStore(), new AppConfig(new Uri("https://api.test")));
    await state.SearchFollowersAsync("viewer", "", TestContext.Current.CancellationToken);
    typeof(FollowerDistributionSendPage)
        .GetMethod("OnAppearing", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)!
        .Invoke(page, null);
    typeof(FollowerDistributionSendPage)
        .GetMethod("Refresh", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(page, null);

    var handle = Assert.Single(page.GetVisualTreeDescendants().OfType<Label>(),
        label => label.AutomationId == "follower-recipient-handle" && label.IsVisible);
    Assert.Equal("@ana-one", handle.Text);
    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Deleted user");

    locale.ApplySavedLocale("es");

    Assert.Contains(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Usuario eliminado");
    Assert.DoesNotContain(page.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Deleted user");
  }

  [Fact]
  public async Task AppealCardTranslatesDeletedUserAgain()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var application = new Application();
    using var locale = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var scope = UiCopy.PushLocalization(new UiLocalization(locale));
    application.Resources["UiLocaleVersion"] = new UiLocaleVersion(locale);
    var appeal = new ModerationAppeal(
        "appeal-1", "case-1", "appellant-id", null, null, null, null, null,
        "Please reconsider", ModerationAppealStatus.Pending, null, null, null, null,
        null, null, null, null, null, null, null, null, null, null, null, null, null,
        Instant, Instant, false, null, null,
        new ModerationAppealStaffContext(
            new("appellant-id", null, null, null),
            new(new("moderator-id", null, null, null), "Internal policy rationale")));
    using var viewModel = new ModerationAppealsViewModel(
        new ModerationModalAppealsService { Current = appeal }, new NavigationViewer(true, ["administrator"]));
    await viewModel.FetchDetailAsync(appeal.Id, TestContext.Current.CancellationToken);
    var card = new ModerationAppealCardView(viewModel) { BindingContext = Assert.Single(viewModel.Appeals) };
    typeof(ModerationAppealCardView)
        .GetMethod("OnLoaded", BindingFlags.Instance | BindingFlags.NonPublic)!
        .Invoke(card, [null, EventArgs.Empty]);
    Assert.Contains(card.Children.OfType<Label>(), label => label.Text?.Contains("Deleted user") == true);

    locale.ApplySavedLocale("es");

    Assert.Contains(card.Children.OfType<Label>(), label => label.Text?.Contains("Usuario eliminado") == true);
    Assert.DoesNotContain(card.Children.OfType<Label>(), label => label.Text?.Contains("Deleted user") == true);
  }

  private sealed class FriendsService(IReadOnlyList<User> users) : IFriendsService
  {
    public Task<UserFollowersResponse> FetchFollowersAsync(
        string userId,
        string? query = null,
        string? after = null,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new UserFollowersResponse(users, new PageInfo(null, false, null)));

    public Task<UserFollowingResponse> FetchFollowingAsync(
        string userId,
        string? after = null,
        CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task SetFollowAsync(string userId, bool following, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }

  private sealed class SessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current => SessionSnapshot.Anonymous;
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
