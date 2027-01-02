using System.Text.Json;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Support;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ModerationDisputesPageTests
{
  [Theory]
  [InlineData(false, "Unnamed user")]
  [InlineData(true, "Deleted user")]
  public async Task DisputantLabelRespectsDeletionState(bool deleted, string expected)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var service = new Service();
    var actor = new ModerationActorSummary("user-1", null, null, null, deleted);
    service.Current = service.Current with { StaffContext = service.Current.StaffContext! with { Disputant = actor } };
    var model = new ModerationDisputesViewModel(service, new NavigationViewer(true, ["moderator"]));
    var page = new ModerationDisputesPage(model);
    await page.ReloadAsync();
    var list = Find<CollectionView>(page, "review-disputes-list");
    var row = Assert.IsAssignableFrom<VerticalStackLayout>(list.ItemTemplate.CreateContent());
    row.BindingContext = model.Summaries.Single() with { Disputant = actor };
    Assert.Contains(row.Children.OfType<Label>(), label => label.Text == expected);
    var card = new ModerationDisputeCardView(model, () => TestContext.Current.CancellationToken)
    { BindingContext = service.Current };
    Assert.Contains(card.Children.OfType<Label>(), label => label.Text?.Contains(expected, StringComparison.Ordinal) == true);
  }

  [Fact]
  public async Task StaffPageRendersImmutableClaimOneResponseAndLifecycleActions()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var viewModel = new ModerationDisputesViewModel(
        new Service(),
        new NavigationViewer(true, ["moderator"]));
    var page = new ModerationDisputesPage(viewModel);

    await page.ReloadAsync();

    var list = Find<CollectionView>(page, "review-disputes-list");
    var summary = Assert.IsAssignableFrom<VerticalStackLayout>(list.ItemTemplate.CreateContent());
    summary.BindingContext = viewModel.Summaries.Single();
    Assert.Empty(summary.Children.OfType<Editor>());
    var detail = await viewModel.FetchDetailAsync(viewModel.Summaries.Single().Id, TestContext.Current.CancellationToken);
    var card = new ModerationDisputeCardView(viewModel, () => TestContext.Current.CancellationToken)
    { BindingContext = detail };
    Assert.Contains(
        card.Children.OfType<Label>(),
        label => label.Text?.Contains("The review is inaccurate", StringComparison.Ordinal) == true);
    Assert.Contains(
        card.Children.OfType<Label>(),
        label => label.Text?.Contains("4", StringComparison.Ordinal) == true);
    var response = Assert.Single(card.Children.OfType<Editor>());
    response.Text = new string('a', 2001);
    Assert.False(Find<Button>(card, "review-dispute-save").IsEnabled);
    Assert.False(Find<Button>(card, "review-dispute-approve").IsEnabled);
    Assert.True(response.IsEnabled);
    Assert.True(card.GetVisualTreeDescendants().OfType<Button>().Count() >= 7);
    Assert.DoesNotContain(card.Children.OfType<Editor>(), editor =>
        editor.Text?.Contains("The review is inaccurate", StringComparison.Ordinal) == true);
  }

  [Fact]
  public async Task ResponseCountAndActionsFollowUnicodeScalarsThroughEditsAndApproval()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var localization = UiCopy.PushLocalization(UiLocalization.English);
    using var model = new ModerationDisputesViewModel(new Service(), new NavigationViewer(true, ["moderator"]));
    var page = new ModerationDisputesPage(model);
    await page.ReloadAsync();
    var token = TestContext.Current.CancellationToken;
    var detail = await model.FetchDetailAsync(model.Summaries.Single().Id, token);
    var card = new ModerationDisputeCardView(model, () => token) { BindingContext = detail };
    var response = Assert.Single(card.Children.OfType<Editor>());
    var hint = Find<Label>(card, "review-dispute-response-length");
    var save = Find<Button>(card, "review-dispute-save");
    var approve = Find<Button>(card, "review-dispute-approve");
    Assert.Equal($"14 characters{Environment.NewLine}Use 2,000 characters or fewer.", hint.Text);
    var originalColor = hint.TextColor;
    var prefix = new string('a', 1998) + "😀";
    foreach (var (draft, count, valid) in new[]
    {
      (prefix, "1,999", true),
      (prefix + "x", "2,000", true),
      (prefix + "xy", "2,001", false),
      (prefix + "x", "2,000", true),
    })
    {
      response.Text = draft;
      Assert.Equal(draft, response.Text);
      Assert.True(hint.IsVisible);
      Assert.Equal($"{count} characters{Environment.NewLine}Use 2,000 characters or fewer.", hint.Text);
      Assert.Equal(valid ? originalColor : Microsoft.Maui.Graphics.Colors.IndianRed, hint.TextColor);
      Assert.Equal(valid, save.IsEnabled);
      Assert.Equal(valid, approve.IsEnabled);
    }
    await model.ApproveAsync(Assert.Single(model.Disputes), token);
    card.BindingContext = Assert.Single(model.Disputes);
    Assert.False(response.IsEnabled);
    Assert.False(hint.IsVisible);
    Assert.Empty(hint.Text);
  }

  [Theory]
  [InlineData("no_action", "No action")]
  [InlineData("remove", "Remove")]
  [InlineData("annotate", "Annotate")]
  [InlineData("dismiss", "Dismiss")]
  public void ProtocolActionsUseLocalizedLabels(string action, string expected)
  {
    var dispute = new Service().Dispute with
    {
      RecommendedAction = action,
      ResolutionAction = action == "no_action" ? null : action,
      ResolvedAt = DateTimeOffset.UtcNow,
    };
    Assert.Contains(expected, ModerationDisputeCardPresentation.Recommendation(dispute));
    if (action == "no_action") return;
    Assert.Contains(expected, ModerationDisputeCardPresentation.Lifecycle(dispute));
    Assert.DoesNotContain(
        $": {action}",
        ModerationDisputeCardPresentation.Lifecycle(dispute),
        StringComparison.Ordinal);
  }

  [Theory]
  [InlineData(ModerationRunStatus.Active, true)]
  [InlineData(ModerationRunStatus.Succeeded, false)]
  [InlineData(ModerationRunStatus.Failed, true)]
  [InlineData(ModerationRunStatus.Expired, true)]
  [InlineData(null, false)]
  public async Task CardRendersTheRunStatusCopyAndHidesItWhenThereIsNone(
      ModerationRunStatus? status, bool visible)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var service = new Service();
    service.Current = service.Dispute with { AiDraftRequestedRunStatus = status };
    var viewModel = new ModerationDisputesViewModel(service, new NavigationViewer(true, ["moderator"]));
    var detail = await viewModel.FetchDetailAsync(service.Current.Id, TestContext.Current.CancellationToken);
    var card = new ModerationDisputeCardView(viewModel, () => TestContext.Current.CancellationToken)
    { BindingContext = detail };

    var label = card.Children.OfType<Label>().Single(item => item.AutomationId == "moderation-dispute-aiDraftStatus");
    Assert.Equal(visible, label.IsVisible);
    Assert.Equal(visible, label.Text.Length > 0);
    Assert.Equal(string.Empty, ModerationDisputeCardPresentation.AIDraftStatus(null));
  }

  [Fact]
  public async Task ReopenedCardKeepsThePendingRunLabelAndOffersARefreshInsteadOfARerun()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var scope = UiCopy.PushLocalization(UiLocalization.English);
    var store = new ReportJudgementAdmissionStore();
    var service = new Service { LoseRerunResponse = true };
    var viewer = new NavigationViewer(true, ["moderator"], IdentityId: "staff-1");
    var api = new Uri("https://api.example");
    var first = new ModerationDisputesViewModel(service, viewer, admissionStore: store, apiBaseUrl: api);
    await first.RerunAsync(
        await first.FetchDetailAsync(service.Current.Id, TestContext.Current.CancellationToken),
        TestContext.Current.CancellationToken);
    service.LoseRerunResponse = false;
    var reopened = new ModerationDisputesViewModel(service, viewer, admissionStore: store, apiBaseUrl: api);
    var detail = await reopened.FetchDetailAsync(service.Current.Id, TestContext.Current.CancellationToken);
    var card = new ModerationDisputeCardView(reopened, () => TestContext.Current.CancellationToken)
    { BindingContext = detail };

    var label = card.Children.OfType<Label>().Single(item => item.AutomationId == "moderation-dispute-aiDraftStatus");
    Assert.Equal(
        UiLocalization.English.Localize(UiMessageKey.NativeSwiftReviewDisputesRerunStillProcessing),
        label.Text);
    Assert.False(Find<Button>(card, "review-dispute-rerun").IsEnabled);
    Assert.True(Find<Button>(card, "review-dispute-refresh").IsVisible);
  }

  [Fact]
  public void CanonicalPostContentReplacesTheStaffContextPostTitle()
  {
    var dispute = new Service().Dispute with
    {
      PostContent = new ModerationDisputePostContent("Card review", "ar"),
    };

    var context = ModerationDisputeCardPresentation.Context(dispute);

    Assert.DoesNotContain("Card review", context, StringComparison.Ordinal);
    Assert.DoesNotContain("post-1", context, StringComparison.Ordinal);
    Assert.Contains("Travel", context, StringComparison.Ordinal);
  }

  [Fact]
  public async Task DisappearingPageCancelsInFlightCardMutation()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var service = new Service { BlockUpdates = true };
    var viewModel = new ModerationDisputesViewModel(
        service,
        new NavigationViewer(true, ["moderator"]));
    var page = new ModerationDisputesPage(viewModel);
    await page.ReloadAsync();
    var list = Find<CollectionView>(page, "review-disputes-list");
    var detailPage = new ModerationDetailPage<ModerationDispute>(
        token => viewModel.FetchDetailAsync(viewModel.Summaries.Single().Id, token),
        (detail, token) => new ModerationDisputeCardView(viewModel, () => token) { BindingContext = detail });
    var lifecycle = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.DeclaredOnly;
    detailPage.GetType().GetMethod("OnAppearing", lifecycle)!.Invoke(detailPage, null);
    var card = Assert.Single(VisualTreeElements.Descendants<ModerationDisputeCardView>(detailPage));
    card.Children.OfType<Editor>().First().Text = "Updated response";

    Find<Button>(card, "review-dispute-approve").SendClicked();
    await WaitForBarrierAsync(service.UpdateStarted.Task, "the card mutation to start its public-response update");
    detailPage.GetType().GetMethod("OnDisappearing", lifecycle)!.Invoke(detailPage, null);

    await WaitForBarrierAsync(service.CancellationObserved.Task, "page disappearance to cancel the public-response update");

    static async Task WaitForBarrierAsync(Task barrier, string expectation)
    {
      try
      {
        await barrier.WaitAsync(TimeSpan.FromSeconds(10), TestContext.Current.CancellationToken);
      }
      catch (TimeoutException exception)
      {
        throw new TimeoutException($"Timed out waiting for {expectation}.", exception);
      }
    }
  }

  [Fact]
  public void MemberRoleGetsDedicatedDenialWithoutStaffControls()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var page = new ModerationDisputesPage(new ModerationDisputesViewModel(
        new Service(),
        new NavigationViewer(true, ["member"])));

    Assert.NotNull(Find<Label>(page, "review-disputes-role-denied"));
    Assert.Empty(page.GetVisualTreeDescendants().OfType<Editor>());
    Assert.Empty(page.GetVisualTreeDescendants().OfType<Button>());
  }

  [Fact]
  public async Task ReloadWaitsForCanceledLoadBeforeStartingItsReplacement()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    var service = new Service { BlockFirstLoad = true };
    var page = new ModerationDisputesPage(new ModerationDisputesViewModel(
        service,
        new NavigationViewer(true, ["moderator"])));

    var first = page.ReloadAsync();
    await service.LoadStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
    var replacement = page.ReloadAsync();

    await Task.WhenAll(first, replacement);
    Assert.Equal(2, service.FetchCount);
    Assert.Equal(
        LoadState.Loaded,
        Assert.IsType<ModerationDisputesViewModel>(page.BindingContext).State);
  }

  [Fact]
  public async Task LocaleChangeRefreshesStatusOptionsAndEmptyCopy()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var localization = UiCopy.PushLocalization(new UiLocalization(controller));
    using var viewModel = new ModerationDisputesViewModel(
        new Service { Empty = true },
        new NavigationViewer(true, ["moderator"]),
        controller);
    var page = new ModerationDisputesPage(viewModel);
    await page.ReloadAsync();
    var picker = Find<Picker>(page, "review-disputes-status");
    var empty = Find<Label>(page, "review-disputes-empty");
    var englishOptions = picker.ItemsSource.Cast<string>().ToArray();
    var englishEmpty = empty.Text;

    controller.ApplySavedLocale("es");

    Assert.NotEqual(englishOptions, picker.ItemsSource.Cast<string>().ToArray());
    Assert.NotEqual(englishEmpty, empty.Text);
    Assert.Equal(
        new UiLocalization(controller).Localize(
            UiMessageKey.NativeSwiftReviewDisputesNoPending),
        empty.Text);
  }

  [Fact]
  public void ReplacingThePageDisposesItsViewModelAndSubscriptions()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    using var localization = UiCopy.PushLocalization(new UiLocalization(controller));
    var page = new ModerationDisputesPage(new ModerationDisputesViewModel(
        new Service(),
        new NavigationViewer(true, ["moderator"]),
        controller));
    var picker = Find<Picker>(page, "review-disputes-status");
    var englishOptions = picker.ItemsSource.Cast<string>().ToArray();
    var content = new ShellContent { Content = page };

    ModerationDisputesPageLifetime.Replace(content, page);
    controller.ApplySavedLocale("es");
    var spanishOptions = picker.ItemsSource.Cast<string>().ToArray();
    ModerationDisputesPageLifetime.Replace(content, new ContentPage());
    page.Dispose();
    controller.ApplySavedLocale("fr");

    Assert.NotEqual(englishOptions, spanishOptions);
    Assert.Equal(spanishOptions, picker.ItemsSource.Cast<string>().ToArray());
  }

  private static T Find<T>(Element root, string id) where T : Element =>
      Assert.Single(
          root.GetVisualTreeDescendants().OfType<T>(),
          item => item.AutomationId == id);

  private sealed class Service : IModerationDisputesService
  {
    public bool BlockUpdates { get; init; }
    public bool BlockFirstLoad { get; init; }
    public bool Empty { get; init; }
    public bool LoseRerunResponse { get; set; }
    public int FetchCount { get; private set; }
    public TaskCompletionSource LoadStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource UpdateStarted { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource CancellationObserved { get; } =
        new(TaskCreationOptions.RunContinuationsAsynchronously);
    public ModerationDispute Dispute => Current;

    internal ModerationDispute Current { get; set; } = JsonSerializer.Deserialize<ModerationDispute>(
        """
        {
          "id":"dispute-1",
          "post_id":"post-1",
          "post_label":"Post",
          "status":"pending",
          "reason":"incorrect",
          "claim_text":"The review is inaccurate",
          "topic_id":"topic-1",
          "disputant_user_id":"user-1",
          "recommended_action":"annotate",
          "created_at":"2026-07-01T00:00:00Z",
          "updated_at":"2026-07-02T00:00:00Z",
          "ai_draft_requested_run_id":"dispute_resolution_00000000-0000-7000-8000-000000000211",
          "ai_draft_run_id":null,
          "ai_public_response":"Draft response",
          "ai_internal_response":"Internal analysis",
          "internal_notes":"Staff note",
          "staff_context":{
            "disputant":{"id":"user-1","username":"member","verified_display_name":null,"profile_image_id":null},
            "review":{
              "post":{"id":"post-1","title":"Card review","slug":"card-review","markdown_preview":"Preview","created_by_id":"user-1","created_at":"2026-06-01T00:00:00Z"},
              "topic":{"id":"topic-1","name":"Travel","slug":"travel","topic_type":"category"},
              "rating":4
            }
          }
        }
        """,
        VouchaApiJson.Options)!;

    public Task<StaffModerationDisputeListResponse> FetchDisputesAsync(
        ModerationDisputeStatus status, string? after = null, int limit = 25,
        CancellationToken cancellationToken = default) => FetchPageAsync(status, after, limit, cancellationToken);

    private async Task<StaffModerationDisputeListResponse> FetchPageAsync(
        ModerationDisputeStatus status,
        string? after = null,
        int limit = 25,
        CancellationToken cancellationToken = default)
    {
      FetchCount++;
      if (BlockFirstLoad && FetchCount == 1)
      {
        LoadStarted.SetResult();
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
      }
      return new StaffModerationDisputeListResponse(
          Empty ? [] : [JsonSerializer.SerializeToElement(Current with { Status = status }, VouchaApiJson.Options)
              .Deserialize<ModerationDisputeSummary>(VouchaApiJson.Options)!],
          new PageInfo(null, false, null));
    }

    public Task<ModerationDisputeResponse> FetchDisputeAsync(
        string id,
        bool primary = false,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ModerationDisputeResponse(Current));

    public async Task<ModerationDisputeResponse> UpdatePublicResponseAsync(
        string id,
        string publicResponse,
        CancellationToken cancellationToken = default) =>
        BlockUpdates
            ? await BlockUpdateAsync(cancellationToken)
            : new ModerationDisputeResponse(
                Current = Current with { PublicResponse = publicResponse });

    public Task<ModerationDisputeResponse> ApproveAsync(
        string id,
        string publicResponse,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ModerationDisputeResponse(
            Current = Current with { ApprovedAt = DateTimeOffset.UtcNow }));

    public Task<ModerationDisputeResponse> DeliverAsync(
        string id,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ModerationDisputeResponse(
            Current = Current with { SentAt = DateTimeOffset.UtcNow }));

    public Task<ModerationDisputeResponse> ResolveAsync(
        string id,
        ModerationDisputeResolutionAction action,
        CancellationToken cancellationToken = default) =>
        Task.FromResult(new ModerationDisputeResponse(
            Current = Current with { Status = ModerationDisputeStatus.Resolved }));

    public Task<ModerationDisputeQueueResponse> RerunResolutionDraftAsync(
        string id,
        CancellationToken cancellationToken = default) =>
      LoseRerunResponse
          ? Task.FromException<ModerationDisputeQueueResponse>(new HttpRequestException("lost response"))
          : Task.FromResult(new ModerationDisputeQueueResponse(true, "staff-1", "dispute-rerun-job-1"));

    private async Task<ModerationDisputeResponse> BlockUpdateAsync(
        CancellationToken cancellationToken)
    {
      UpdateStarted.SetResult();
      try
      {
        await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
      }
      catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
      {
        CancellationObserved.SetResult();
        throw;
      }
      return new ModerationDisputeResponse(Current);
    }
  }

}
