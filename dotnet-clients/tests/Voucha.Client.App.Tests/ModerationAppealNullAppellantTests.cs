using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.App.Tests;

/// <summary>The server sends no appellant for an appeal about an anonymous post.</summary>
[Collection(MauiPageTestCollection.Name)]
public sealed class ModerationAppealNullAppellantTests
{
  private static readonly DateTimeOffset Instant =
      DateTimeOffset.Parse("2026-07-01T10:00:00Z");

  [Theory]
  [InlineData(false, "Unnamed user")]
  [InlineData(true, "Deleted user")]
  public void SummaryAndDetailRespectDeletionState(bool deleted, string expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    _ = new Application();
    using var viewModel = new ModerationAppealsViewModel(
        new ModerationModalAppealsService(), new NavigationViewer(true, ["moderator"]));
    var actor = new ModerationActorSummary("user-1", null, null, null, deleted);
    var summary = new ModerationAppealSummary(
        "appeal-1", ModerationAppealStatus.Pending, null, false, null, null, null, null, null,
        Instant, Instant, false, false, "user-1", "warning-1", null, null, null, null, null, null, actor);
    var row = new ModerationSummaryRow(viewModel, _ => Task.CompletedTask) { BindingContext = summary };
    Assert.Equal(expected, row.Children.OfType<Label>().First().Text);

    var appeal = new ModerationAppeal(
        "appeal-1", "case-1", "user-1", "warning-1", null, null, null, null,
        "Please reconsider", ModerationAppealStatus.Pending, null, null, null, null,
        null, null, null, null, null, null, null, null, null, null, null, null, null,
        Instant, Instant, false, null, null,
        new ModerationAppealStaffContext(actor, new(actor, null)));
    var rendered = ModerationAppealCardPresentation.Context(appeal);
    Assert.Contains($"Appellant {expected} | ", rendered);
    Assert.Contains($"Original decision by {expected}", rendered);
  }

  [Fact]
  public void SummaryRowNamesAMissingAppellantAnonymous()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    _ = new Application();
    using var viewModel = new ModerationAppealsViewModel(
        new ModerationModalAppealsService(), new NavigationViewer(true, ["moderator"]));
    var summary = new ModerationAppealSummary(
        "appeal-1", ModerationAppealStatus.Pending, null, false, null, null, null, null, null,
        Instant, Instant, false, false, null, "warning-1", null, null, null, null, null, null, null);

    var row = new ModerationSummaryRow(viewModel, _ => Task.CompletedTask) { BindingContext = summary };

    var name = row.Children.OfType<Label>().First();
    Assert.Equal("Anonymous", name.Text);
    Assert.DoesNotContain(row.Children.OfType<Label>(), label => label.Text == "Deleted user");
  }

  [Theory]
  [InlineData(null)]
  [InlineData("user-1")]
  public void DetailNamesAMissingAppellantAnonymousAndShowsNoId(string? appellantUserId)
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var appeal = new ModerationAppeal(
        "appeal-1", "case-1", appellantUserId, "warning-1", null, null, null, null,
        "Please reconsider", ModerationAppealStatus.Pending, null, null, null, null,
        null, null, null, null, null, null, null, null, null, null, null, null, null,
        Instant, Instant, false, null, null,
        new ModerationAppealStaffContext(null, new(null, "Internal policy rationale")));

    var rendered = ModerationAppealCardPresentation.Context(appeal);

    Assert.Contains("Appellant Anonymous | ", rendered);
    Assert.Contains($"{Environment.NewLine}Appellant Anonymous{Environment.NewLine}", rendered);
    Assert.DoesNotContain("Unknown", rendered, StringComparison.Ordinal);
    Assert.DoesNotContain("user-1", rendered, StringComparison.Ordinal);
  }
}
