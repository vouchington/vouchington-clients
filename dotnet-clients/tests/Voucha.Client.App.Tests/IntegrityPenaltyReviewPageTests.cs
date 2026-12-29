using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.ModerationIntegrity;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.ModerationIntegrity;
using Xunit;
using static Voucha.Client.Core.Tests.ModerationIntegrity.PenaltyReviewFixtures;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class IntegrityPenaltyReviewPageTests
{
  private static readonly ModerationIntegrityTestService Ledger = new()
  {
    FetchReportPenalties = (_, _, _) => Task.FromResult(
        new ReportIntegrityPenaltiesResponse([], new PageInfo(null, false, null))),
  };

  [Theory]
  [InlineData(false, "Unnamed user", "Deleted user")]
  [InlineData(true, "Deleted user", "Unnamed user")]
  public async Task ReviewAndLedgerRenderAccountStates(bool deleted, string name, string other)
  {
    Setup();
    var source = ReportDue();
    var user = source.Results[0] with
    {
      UserIsDeleted = deleted,
      UserDisplayName = deleted ? "Former member" : null,
      UserUsername = deleted ? "former_member" : null,
    };
    var reviews = new PenaltyReviewTestService();
    reviews.ReportDue.Enqueue(() => Task.FromResult(source with { Results = [user] }));
    var model = new ReportIntegrityPenaltyReviewViewModel(Ledger, reviews, Admin);
    var ledger = new ModerationIntegrityTestService
    {
      FetchReportPenalties = (_, _, _) => Task.FromResult(source with
      {
        Results = [user with
        {
          CreatorDisplayName = deleted ? null : "Former creator",
          CreatorUsername = deleted ? null : "former_creator",
          CreatorIsDeleted = !deleted,
          RevokerDisplayName = deleted ? "Former revoker" : null,
          RevokerUsername = deleted ? "former_revoker" : null,
          RevokerIsDeleted = deleted,
          RevokedAt = DateTimeOffset.UnixEpoch,
        }],
      }),
    };
    var page = Create(new ReportIntegrityPenaltiesPage(new ReportIntegrityPenaltyViewModel(ledger, Admin), model));
    await page.ReloadAsync();
    await model.LoadAsync(TestContext.Current.CancellationToken);
    Assert.Equal(2, VisualTreeElements.Descendants<Button>(page).Count(button => button.Text == name));
    var labels = VisualTreeElements.Descendants<Label>(page).Select(label => label.Text).ToArray();
    var buttons = VisualTreeElements.Descendants<Button>(page).Select(button => button.Text);
    Assert.DoesNotContain(labels.Concat(buttons), text => text?.Contains("former", StringComparison.OrdinalIgnoreCase) == true);
    Assert.Contains(other, labels);
    Assert.Contains(name, labels);
  }

  [Fact]
  public async Task ReportPageRendersDueQueueMoreConfirmAndCommittedReviewDate()
  {
    Setup();
    var reviews = new PenaltyReviewTestService();
    reviews.ReportDue.Enqueue(() => Task.FromResult(ReportDue(".page-1")));
    reviews.ReportReviews.Enqueue(() => Task.FromResult(ReportReviewed()));
    var model = new ReportIntegrityPenaltyReviewViewModel(Ledger, reviews, Admin);
    var page = Create(new ReportIntegrityPenaltiesPage(
        new ReportIntegrityPenaltyViewModel(Ledger, Admin), model));
    await page.ReloadAsync();
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var id = model.Rows[0].Id;

    AssertLabel(page, UiMessageKey.ModerationPenaltyReviewsTitle);
    AssertLabel(page, UiMessageKey.ModerationPenaltyReviewsDescription);
    AssertLabel(page, UiMessageKey.ModerationPenaltyReviewsMore);
    AssertLabel(page, UiMessageKey.ModerationPenaltyReviewsDue);
    Assert.Equal(
        UiLocalization.English.Localize(UiMessageKey.ModerationPenaltyReviewsRefresh),
        Find<Button>(page, "report-integrity-penalty-reviews-refresh").Text);
    Assert.True(Find<Button>(page, "report-integrity-penalty-reviews-load-more").IsVisible);
    Assert.Equal(
        UiLocalization.English.Localize(UiMessageKey.ModerationPenaltyReviewsConfirm),
        Find<Button>(page, $"report-integrity-penalty-reviews-confirm-{id}").Text);
    Assert.Equal(1, VisualTreeElements.Descendants<Button>(page).Count(button =>
        button.AutomationId == $"report-integrity-penalty-reviews-revoke-{id}"));

    Find<Button>(page, $"report-integrity-penalty-reviews-confirm-{id}").SendClicked();
    await PageTestWait.WaitUntilAsync(() => !VisualTreeElements.Descendants<Button>(page).Any(button =>
        button.AutomationId == $"report-integrity-penalty-reviews-confirm-{id}"));

    Assert.Single(reviews.ReviewCalls);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label =>
        label.Text == UiCopy.FormatDateTime(ReportReviewed().Penalty.ReviewDueAt!.Value));
  }

  [Fact]
  public async Task LoadFailureShowsLocalizedErrorAndNonAdministratorSeesNoReviewSection()
  {
    Setup();
    var reviews = new PenaltyReviewTestService();
    reviews.ReportDue.Enqueue(() => Task.FromException<ReportIntegrityPenaltiesResponse>(
        Http(HttpStatusCode.BadGateway)));
    var model = new ReportIntegrityPenaltyReviewViewModel(Ledger, reviews, Admin);
    var page = Create(new ReportIntegrityPenaltiesPage(
        new ReportIntegrityPenaltyViewModel(Ledger, Admin), model));
    await model.LoadAsync(TestContext.Current.CancellationToken);

    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text ==
        UiLocalization.English.Localize(UiMessageKey.ModerationPenaltyReviewsLoadFailed));

    var moderator = new NavigationViewer(true, ["moderator"]);
    var deniedModel = new ReportIntegrityPenaltyReviewViewModel(Ledger, reviews, moderator);
    var denied = Create(new ReportIntegrityPenaltiesPage(
        new ReportIntegrityPenaltyViewModel(Ledger, moderator), deniedModel));
    Assert.False(Assert.Single(VisualTreeElements.Descendants<IntegrityPenaltyReviewSection>(denied)).IsVisible);
  }

  private static void AssertLabel(Page page, UiMessageKey key) =>
      Assert.Contains(VisualTreeElements.Descendants<Label>(page), label =>
          label.Text == UiLocalization.English.Localize(key) ||
          label.GetValue(Label.TextProperty) as string == UiLocalization.English.Localize(key));

  private static T Find<T>(Element root, string automationId) where T : Element =>
      Assert.Single(VisualTreeElements.Descendants<T>(root), element => element.AutomationId == automationId);

  private static T Create<T>(T page) where T : Page => page;

  private static void Setup()
  {
    var localization = UiLocalization.English;
    UiCopy.UseLocalization(localization);
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
      },
    };
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = localization.Localize(key);
  }
}
