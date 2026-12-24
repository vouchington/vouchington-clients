using System.Reflection;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityHeldAutomodRowTests
{
  [Theory]
  [InlineData("No referral links", true, "Rule: No referral links")]
  [InlineData(null, true, null)]
  [InlineData(null, false, null)]
  public void ShowsTheHoldAndItsRuleOnlyWhenPresent(string? ruleText, bool held, string? rule)
  {
    var row = new CommunitySummaryRow("entry-1", "Held post", "", "")
    { AutomodHold = held ? new CommunityAutomodHold("rule-1", ruleText) : null };

    var view = Render(row);

    var label = Find<Label>(view, "community-row-automod-hold");
    Assert.Equal(held, ((VerticalStackLayout)label.Parent).IsVisible);
    if (held) Assert.Equal("Held by automod", label.Text);
    var ruleLabel = Find<Label>(view, "community-row-automod-rule");
    Assert.Equal(rule is not null, ruleLabel.IsVisible);
    if (rule is not null) Assert.Equal(rule, ruleLabel.Text);
  }

  [Theory]
  [InlineData("agent_moderation:post-1", true)]
  [InlineData(null, false)]
  public void OffersTheHoldLabelsOnlyForAHeldAction(string? sourceKey, bool offered)
  {
    var view = Render(new CommunitySummaryRow("entry-1", "Held post", "", "") { HeldAutomodSourceKey = sourceKey });

    var wrong = Find<Button>(view, "community-automod-wrong-hold");
    var correct = Find<Button>(view, "community-automod-correct-hold");

    Assert.Equal(["Wrong hold", "Correct hold"], new[] { wrong.Text, correct.Text });
    Assert.Equal(offered, ((VerticalStackLayout)wrong.Parent.Parent).IsVisible);
  }

  [Theory]
  [InlineData("community_prompt:post-1", true)]
  [InlineData(null, false)]
  public void OffersTheApprovalLabelsOnlyForAnApprovedAction(string? sourceKey, bool offered)
  {
    var view = Render(new CommunitySummaryRow("entry-1", "Approved post", "", "")
    { ApprovedAutomodSourceKey = sourceKey });

    var wrong = Find<Button>(view, "community-automod-wrong-approval");
    var correct = Find<Button>(view, "community-automod-correct-approval");

    Assert.Equal(["Wrong approval", "Correct approval"], new[] { wrong.Text, correct.Text });
    var labels = (VerticalStackLayout)wrong.Parent.Parent;
    Assert.Equal(offered, labels.IsVisible);
    Assert.Equal("If it should not be in the community, remove it from the post page.",
        Assert.IsType<Label>(labels.Children[0]).Text);
  }

  [Theory]
  [InlineData("Budget questions are welcome", "Rule: Budget questions are welcome")]
  [InlineData(null, null)]
  public void ShowsTheRuleBehindARecentAction(string? ruleText, string? shown)
  {
    var view = Render(new CommunitySummaryRow("entry-1", "Approved post", "", "")
    { RecentActionRuleText = ruleText });

    var label = Find<Label>(view, "community-row-automod-action-rule");

    Assert.Equal(shown is not null, label.IsVisible);
    if (shown is not null) Assert.Equal(shown, label.Text);
  }

  private static View Render(CommunitySummaryRow row)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application { Resources = { ["UiLocaleVersion"] = 0 } };
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    var session = new SessionStore();
    var model = new CommunityDetailViewModel(DispatchProxy.Create<ICommunitiesService, CommunityServiceProxy>(), session);
    var page = new CommunityModerationPage(model, session, new ServiceCollection().BuildServiceProvider());
    var view = (View)typeof(CommunitySectionPage).GetMethod("RowTemplate",
        BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(page, null)!;
    view.BindingContext = row;
    return view;
  }

  private static T Find<T>(Element root, string id) where T : Element =>
      Assert.Single(VisualTreeElements.Descendants<T>(root), element => element.AutomationId == id);

  private sealed class SessionStore : ISessionStore
  {
    public event EventHandler<SessionChangedEventArgs>? SessionChanged { add { } remove { } }
    public SessionSnapshot Current { get; } = new(new User(
        Id: "moderator-1", Username: "moderator", Roles: [],
        EmailAddress: "moderator@example.com", MembershipPlan: "free"));
    public Task RefreshAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
    public Task SignOutAsync(CancellationToken cancellationToken = default) => Task.CompletedTask;
  }
}
