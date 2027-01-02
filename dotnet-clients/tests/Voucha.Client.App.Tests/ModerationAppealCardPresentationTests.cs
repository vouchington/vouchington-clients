using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ModerationAppealCardPresentationTests
{
  private static readonly DateTimeOffset Instant =
      DateTimeOffset.Parse("2026-07-01T10:00:00Z");

  [Fact]
  public void TypedTargetContextsRenderEnrichedValuesWithoutRawIds()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var contexts = new (ModerationAppealTargetContext Context, string[] Expected)[]
    {
      (new ModerationAppealWarningContext(
          "warning-rich", "Please keep replies civil",
          new("community-1", "Gardeners"), Instant),
        ["Warning appeal", "Decision: Please keep replies civil", "Community: Gardeners"]),
      (new ModerationAppealCommunityBanContext(
          "ban-rich", new("community-2", "Book Club"),
          "Repeated personal attacks", null, Instant),
        ["Community ban appeal", "Decision: Repeated personal attacks", "Community: Book Club"]),
      (new ModerationAppealPostRemovalContext(
          "post-rich", "A thoughtful title", ModerationAppealPostRemovalKind.Platform,
          null, "Violates the site rules", Instant),
        ["Platform post removal appeal", "Decision: Violates the site rules"]),
      (new ModerationAppealPostRemovalContext(
          "community-post-rich", "Local announcement",
          ModerationAppealPostRemovalKind.Community,
          new("community-3", "Neighborhood"), "Off topic", Instant),
        ["Community post removal appeal", "Decision: Off topic", "Community: Neighborhood"]),
      (new ModerationAppealSuspensionContext(
          "suspension-rich", "Repeated policy violations", Instant),
        ["Suspension appeal", "Decision: Repeated policy violations"]),
    };

    foreach (var (context, expected) in contexts)
    {
      var rendered = ModerationAppealCardPresentation.Context(Appeal(context));

      Assert.All(expected, value => Assert.Contains(value, rendered));
      Assert.DoesNotContain(context switch
      {
        ModerationAppealWarningContext warning => warning.Id,
        ModerationAppealCommunityBanContext ban => ban.Id,
        ModerationAppealPostRemovalContext removal => removal.Id,
        ModerationAppealSuspensionContext suspension => suspension.Id,
        _ => throw new InvalidOperationException(),
      }, rendered, StringComparison.Ordinal);
    }
  }

  [Fact]
  public void StaffContextUsesDisplayNamesAndOriginalDecisionDetails()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var staff = new ModerationAppealStaffContext(
        new("appellant-id", "appellant-user", "Alicia Reviewer", null),
        new(
            new("moderator-id", "moderator-user", null, null),
            "Internal policy rationale"));
    var rendered = ModerationAppealCardPresentation.Context(Appeal(
        new ModerationAppealSuspensionContext(
            "suspension-rich", "Repeated policy violations", Instant),
        staff));

    Assert.Contains("Appellant Alicia Reviewer", rendered);
    Assert.Contains("Original decision reason: Internal policy rationale", rendered);
    Assert.Contains("Original decision by moderator-user", rendered);
    Assert.DoesNotContain("appellant-id", rendered, StringComparison.Ordinal);
    Assert.DoesNotContain("moderator-id", rendered, StringComparison.Ordinal);
  }

  [Fact]
  public void StaffContextNamesAccountsWithoutAnyNameAsDeletedNeverById()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var staff = new ModerationAppealStaffContext(
        new("appellant-id", null, null, null),
        new(new("moderator-id", null, null, null), "Internal policy rationale"));
    var rendered = ModerationAppealCardPresentation.Context(Appeal(
        new ModerationAppealSuspensionContext("suspension-rich", "Repeated policy violations", Instant),
        staff));

    Assert.Contains("Appellant Deleted user", rendered);
    Assert.Contains("Original decision by Deleted user", rendered);
    Assert.DoesNotContain("appellant-id", rendered, StringComparison.Ordinal);
    Assert.DoesNotContain("moderator-id", rendered, StringComparison.Ordinal);
  }

  [Fact]
  public void LifecycleNamesTheDraftingModelAndNoAccount()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var rendered = ModerationAppealCardPresentation.Lifecycle(Appeal(null) with
    {
      AiDraftedAt = Instant,
      Model = "drafting-model",
      EditedAt = Instant,
      EditedById = "editor-id",
      ApprovedAt = Instant,
      ApprovedById = "approver-id",
      ResolvedAt = Instant,
      ResolvedById = "resolver-id",
    });

    var lines = rendered.Split(Environment.NewLine);
    Assert.Single(lines, line => line.Contains("by drafting-model", StringComparison.Ordinal));
    Assert.Single(lines, line => line.Contains(" by ", StringComparison.Ordinal));
    foreach (var label in new[] { "Edited", "Approved", "Resolved" })
      Assert.Single(lines, line => line.StartsWith(label, StringComparison.Ordinal));
    Assert.DoesNotContain("editor-id", rendered, StringComparison.Ordinal);
    Assert.DoesNotContain("approver-id", rendered, StringComparison.Ordinal);
    Assert.DoesNotContain("resolver-id", rendered, StringComparison.Ordinal);
  }

  [Fact]
  public void RawIdsRemainAsLegacyBackendFallback()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var rendered = ModerationAppealCardPresentation.Context(Appeal(
        targetContext: null,
        warningId: "legacy-warning",
        appellantId: "legacy-appellant"));

    Assert.Contains(
        "Appellant legacy-appellant | Warning legacy-warning | Pending",
        rendered);
  }

  [Fact]
  public void EnrichedContextUsesTheActiveLocale()
  {
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    controller.ApplySavedLocale("es");
    using var scope = UiCopy.PushLocalization(new UiLocalization(controller));
    var staff = new ModerationAppealStaffContext(
        new("appellant-id", "alicia", "Alicia", null),
        new(null, "Motivo interno"));
    var rendered = ModerationAppealCardPresentation.Context(Appeal(
        new ModerationAppealPostRemovalContext(
            "post-rich", "Un título", ModerationAppealPostRemovalKind.Community,
            new("community-id", "Vecindario"), "Fuera de tema", Instant),
        staff));

    Assert.Contains("Apelación por eliminación de publicación de comunidad", rendered);
    Assert.Contains("Decisión: Fuera de tema", rendered);
    Assert.Contains("Comunidad: Vecindario", rendered);
    Assert.Contains("Motivo de la decisión original: Motivo interno", rendered);
  }

  [Fact]
  public async Task PendingAIRerunRendersReadOnlyRefreshAndDisablesDuplicatePost()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    _ = new Application
    {
      Resources =
    {
      [UiMessageKey.NativeSwiftModerationAppealsRerunAi.Value] = UiCopy.Localize(
          UiMessageKey.NativeSwiftModerationAppealsRerunAi),
      [UiMessageKey.NativeSwiftReviewDisputesRefreshStatus.Value] = UiCopy.Localize(
          UiMessageKey.NativeSwiftReviewDisputesRefreshStatus),
      [UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing.Value] = UiCopy.Localize(
          UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing),
    }
    };
    var appeal = Appeal(null) with
    {
      AiDraftedAt = Instant,
      AiDraftRequestedRunId = "00000000-0000-7000-8000-000000000201",
      IsStaffDetail = true,
      LatestLifecycleChangeId = "initial-change",
    };
    var service = new PendingAIRerunService(appeal);
    using var viewModel = new ModerationAppealsViewModel(
        service, new NavigationViewer(true, ["administrator"]));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    await viewModel.FetchDetailAsync(appeal.Id, TestContext.Current.CancellationToken);
    await viewModel.RerunAsync(appeal, TestContext.Current.CancellationToken);
    var card = new ModerationAppealCardView(viewModel)
    {
      BindingContext = viewModel.Appeals.Single(),
    };

    var rerun = card.Children.OfType<HorizontalStackLayout>()
        .SelectMany(layout => layout.Children.OfType<Button>())
        .Single(button => button.Text == UiCopy.Localize(UiMessageKey.NativeSwiftModerationAppealsRerunAi));
    var refresh = card.Children.OfType<Button>()
        .Single(button => button.Text == UiCopy.Localize(UiMessageKey.NativeSwiftReviewDisputesRefreshStatus));
    Assert.False(rerun.IsEnabled);
    Assert.True(refresh.IsVisible);
    Assert.True(refresh.IsEnabled);
    Assert.Contains(card.Children.OfType<Label>(), label =>
        label.IsVisible && label.Text == UiCopy.Localize(UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing));
  }

  [Fact]
  public async Task TerminalAIRerunFailureRendersRetryAfterReleasingAdmission()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    _ = new Application { Resources =
    {
      [UiMessageKey.NativeSwiftModerationAppealsRerunAi.Value] = UiCopy.Localize(
          UiMessageKey.NativeSwiftModerationAppealsRerunAi),
      [UiMessageKey.NativeSwiftReviewDisputesRefreshStatus.Value] = UiCopy.Localize(
          UiMessageKey.NativeSwiftReviewDisputesRefreshStatus),
    } };
    var appeal = Appeal(null) with
    {
      AiDraftRequestedRunId = "00000000-0000-7000-8000-000000000201",
      IsStaffDetail = true,
    };
    using var viewModel = new ModerationAppealsViewModel(
        new PendingAIRerunService(appeal, runStatus: ModerationRunStatus.Failed),
        new NavigationViewer(true, ["administrator"]));
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    await viewModel.FetchDetailAsync(appeal.Id, TestContext.Current.CancellationToken);
    await viewModel.RerunAsync(appeal, TestContext.Current.CancellationToken);
    var card = new ModerationAppealCardView(viewModel) { BindingContext = viewModel.Appeals.Single() };
    var buttons = card.Children.OfType<HorizontalStackLayout>()
        .SelectMany(layout => layout.Children.OfType<Button>()).ToArray();

    Assert.False(viewModel.IsAIRerunPending(appeal));
    Assert.True(buttons.Single(button => button.Text == UiCopy.Localize(
        UiMessageKey.NativeSwiftModerationAppealsRerunAi)).IsEnabled);
    Assert.False(card.Children.OfType<Button>().Single(button => button.Text == UiCopy.Localize(
        UiMessageKey.NativeSwiftReviewDisputesRefreshStatus)).IsVisible);
  }

  [Fact]
  public async Task AmbiguousDeliveryRetainsItsLocalizedRefreshAction()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    _ = new Application { Resources =
    {
      [UiMessageKey.NativeSwiftModerationAppealsRefreshDelivery.Value] = UiCopy.Localize(
          UiMessageKey.NativeSwiftModerationAppealsRefreshDelivery),
    } };
    var appeal = Appeal(null) with
    {
      AiDraftRequestedRunId = "00000000-0000-7000-8000-000000000201",
      IsStaffDetail = true,
      PublicResponse = "Approved reply", ApprovedAt = Instant,
    };
    using var viewModel = new ModerationAppealsViewModel(new PendingAIRerunService(appeal, ambiguousDelivery: true),
        new NavigationViewer(true, ["administrator"]));
    await viewModel.FetchDetailAsync(appeal.Id, TestContext.Current.CancellationToken);
    await viewModel.DeliverAsync(appeal, TestContext.Current.CancellationToken);
    Assert.True(viewModel.IsDeliveryAmbiguous(appeal));
    var card = new ModerationAppealCardView(viewModel) { BindingContext = Assert.Single(viewModel.Appeals) };
    var refresh = Assert.Single(card.Children.OfType<Button>(), button => button.IsVisible);
    Assert.Equal(UiCopy.Localize(UiMessageKey.NativeSwiftModerationAppealsRefreshDelivery), refresh.Text);
  }

  [Fact]
  public async Task ReplacingAppealsPageDisposesViewerSubscription()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var owner = new NavigationViewer(true, ["administrator"], IdentityId: "staff-1");
    var provider = new MutableNavigationViewerProvider();
    provider.SetViewer(owner);
    var viewModel = new ModerationAppealsViewModel(
        new PendingAIRerunService(Appeal(null)), owner, viewerProvider: provider);
    var page = new ModerationAppealsPage(viewModel);
    await page.ReloadAsync();
    await viewModel.FetchDetailAsync("appeal-1", TestContext.Current.CancellationToken);
    var original = Assert.Single(viewModel.Appeals);
    var content = new ShellContent { Content = page };

    ModerationDisputesPageLifetime.Replace(content, new ContentPage());
    provider.SetViewer(new NavigationViewer(true, ["administrator"], IdentityId: "staff-2"));

    Assert.Null(page.BindingContext);
    Assert.Same(original, Assert.Single(viewModel.Appeals));
    page.Dispose();
  }

  [Fact]
  public async Task OpenDetailClearsPrivateContentWhenViewerChanges()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var owner = new NavigationViewer(true, ["administrator"], IdentityId: "staff-1");
    var provider = new MutableNavigationViewerProvider();
    provider.SetViewer(owner);
    var appeal = Appeal(null) with { AiInternalResponse = "Private analysis", InternalNotes = "Private note" };
    using var model = new ModerationAppealsViewModel(new PendingAIRerunService(appeal),
        owner, viewerProvider: provider);
    await model.FetchDetailAsync(appeal.Id, TestContext.Current.CancellationToken);
    var card = new ModerationAppealCardView(model) { BindingContext = appeal };
    typeof(ModerationAppealCardView).GetMethod("OnLoaded",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
        .Invoke(card, new object?[] { null, EventArgs.Empty });
    Assert.Contains(card.Children.OfType<Label>(), label => label.Text?.Contains("Private analysis", StringComparison.Ordinal) == true);

    provider.SetViewer(new NavigationViewer(true, ["administrator"], IdentityId: "staff-2"));

    Assert.Null(card.BindingContext);
    Assert.Empty(card.Children);
  }

  [Theory]
  [InlineData(ModerationRunStatus.Active)]
  [InlineData(ModerationRunStatus.Succeeded)]
  [InlineData(ModerationRunStatus.Failed)]
  [InlineData(ModerationRunStatus.Expired)]
  public async Task CardRendersTheExactRunStatusCopyAndHidesItWhenAbsent(ModerationRunStatus status)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var owner = new NavigationViewer(true, ["administrator"], IdentityId: "staff-1");
    var appeal = Appeal(null) with { AiDraftRequestedRunStatus = status };
    using var model = new ModerationAppealsViewModel(new PendingAIRerunService(appeal), owner);
    await model.FetchDetailAsync(appeal.Id, TestContext.Current.CancellationToken);
    var card = new ModerationAppealCardView(model) { BindingContext = appeal };
    typeof(ModerationAppealCardView).GetMethod("OnLoaded",
        System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
        .Invoke(card, new object?[] { null, EventArgs.Empty });

    var label = card.Children.OfType<Label>().Single(item => item.AutomationId == "moderation-appeal-aiDraftStatus");
    Assert.True(label.IsVisible);
    var expected = status switch
    {
      ModerationRunStatus.Succeeded => UiMessageKey.NativeSwiftAiRunStatusAppealDraftSucceeded,
      ModerationRunStatus.Failed => UiMessageKey.NativeSwiftAiRunStatusAppealDraftFailed,
      ModerationRunStatus.Expired => UiMessageKey.NativeSwiftAiRunStatusAppealDraftExpired,
      _ => UiMessageKey.NativeSwiftAiRunStatusAppealDraftActive,
    };
    Assert.Equal(UiCopy.Localize(expected), label.Text);
    Assert.Equal(string.Empty, ModerationAppealCardPresentation.AIDraftStatus(null));
  }

  [Fact]
  public void CardWithoutAccessRendersNoRunStatus()
  {
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var appeal = Appeal(null) with { AiDraftRequestedRunStatus = ModerationRunStatus.Failed };
    using var model = new ModerationAppealsViewModel(
        new PendingAIRerunService(appeal), new NavigationViewer(false, []));
    var card = new ModerationAppealCardView(model) { BindingContext = appeal };

    Assert.Null(card.BindingContext);
    Assert.DoesNotContain(card.Children.OfType<Label>(), item => item.AutomationId == "moderation-appeal-aiDraftStatus");
  }

  private sealed class PendingAIRerunService(
      ModerationAppeal appeal,
      bool ambiguousDelivery = false,
      ModerationRunStatus? runStatus = null) : IModerationAppealsService
  {
    private bool detailOpened;
    public Task<StaffModerationAppealListResponse> FetchAppealsAsync(
        ModerationAppealStatus status, string? after = null, int limit = 25,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new StaffModerationAppealListResponse([], new PageInfo(null, false, null)));

    public Task<ModerationAppealResponse> FetchAppealAsync(
        string id, bool primary = false, CancellationToken cancellationToken = default) =>
        !detailOpened && (detailOpened = true)
            ? Task.FromResult(new ModerationAppealResponse(appeal))
            : throw new HttpRequestException("status unavailable");

    public Task<ModerationAppealResolutionDraftRunResponse> FetchAIRerunAsync(
        string appealId, string runId, CancellationToken cancellationToken = default) =>
        runStatus is { } status
            ? Task.FromResult(new ModerationAppealResolutionDraftRunResponse(
                null, null, runId, status))
            : throw new HttpRequestException("run status unavailable");

    public Task<ModerationAppealQueueResponse> RerunResolutionDraftAsync(
        string id, CancellationToken cancellationToken = default) =>
        Task.FromResult(new ModerationAppealQueueResponse(
            true, "staff-1", "00000000-0000-7000-8000-000000000202"));

    public Task<ModerationAppealResponse> UpdatePublicResponseAsync(
        string id, string response, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ModerationAppealResponse> ApproveAsync(
        string id, string publicResponse, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<ModerationAppealResponse> DeliverAsync(
        string id, CancellationToken cancellationToken = default) =>
        throw (ambiguousDelivery
            ? new HttpRequestException("delivery outcome unavailable", null, System.Net.HttpStatusCode.BadGateway)
            : new NotSupportedException());

    public Task<ModerationAppealResponse> ResolveAsync(
        string id, ModerationAppealAction action, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }

  private static ModerationAppeal Appeal(
      ModerationAppealTargetContext? targetContext,
      ModerationAppealStaffContext? staffContext = null,
      string? warningId = "legacy-warning",
      string? appellantId = "legacy-appellant") =>
      new(
          "appeal-1", "case-1", appellantId, warningId, null, null, null, null,
          "Please reconsider", ModerationAppealStatus.Pending, null, null, null, null,
          null, null, null, null, null, null, null, null, null, null, null, null, null,
          Instant, Instant, false, null, targetContext, staffContext);

}
