using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.LandingPages;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class LandingPagesPageTests
{
  [Fact]
  public async Task SlugConflictExplainsRecoveryOnCreateAndRetainsEditsOnUpdate()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new Service
    {
      SaveError = new VouchaApiException(System.Net.HttpStatusCode.Conflict,
          """{"error":{"code":"LANDING_PAGE_SLUG_TAKEN"}}"""),
    };
    using var model = new LandingPagesViewModel(service);
    await model.LoadAsync(token);
    var page = CreatePage(model);
    const string expected = "You already have a landing page with this slug. Choose another one.";
    Assert.False(await model.CreateAsync("New", null, "taken", token));
    Assert.Contains(Descendants<Label>(page), label => label.Text == expected);
    model.Slug = "taken";
    Assert.False(await model.SaveDetailsAsync(token));
    Assert.Equal("taken", model.Slug);
    Assert.Contains(Descendants<Label>(page), label => label.Text == expected);
  }

  [Fact]
  public async Task ItemConflictRequiresExplicitConfirmationBeforeReloadingOnlyContent()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new Service
    {
      SaveError = new VouchaApiException(System.Net.HttpStatusCode.Conflict,
          """{"error":{"code":"LANDING_PAGE_ITEMS_CHANGED"}}"""),
    };
    using var model = new LandingPagesViewModel(service);
    await model.LoadAsync(token);
    var page = CreatePage(model);
    var button = Find<Button>(page, "landing-pages-discard-item-edits");
    Assert.False(button.IsVisible);
    model.Title = "Updated";
    Assert.True(model.AddLink("Draft", "https://example.com/draft"));
    Assert.False(await model.SaveContentAsync(token));
    Assert.True(button.IsVisible);
    const string guidance = "This page changed elsewhere. Copy your edits and reload before saving again.";
    Assert.Contains(Descendants<Label>(page), label => label.Text == guidance);
    var accepted = false;
    var prompts = new List<string[]>();
    page.ConfirmDiscardAsync = (title, message, accept, cancel) =>
    {
      prompts.Add([title, message, accept, cancel]);
      return Task.FromResult(accepted);
    };

    button.SendClicked();
    Assert.Equal(["Discard your changes?", guidance, "Discard item edits and reload", "Cancel"], Assert.Single(prompts));
    Assert.Single(model.DraftItems);
    Assert.Equal(1, service.DetailFetchCount);
    accepted = true;
    button.SendClicked();
    Assert.Equal(2, prompts.Count);
    Assert.Equal(2, service.DetailFetchCount);
    Assert.Empty(model.DraftItems);
    Assert.Equal("Updated", model.Title);
    Assert.False(button.IsVisible);
  }

  [Fact]
  public async Task RendersLoadMoreOnlyWhileCandidatesContinueAndShowsLimit()
  {
    var service = new Service { CandidatePageInfo = new("next", true, null) };
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(controller);
    using var model = new LandingPagesViewModel(service, localization, controller);
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(model, controller, localization);
    var button = Find<Button>(page, "landing-pages-load-more-candidates");
    Assert.True(button.IsVisible);
    Assert.Contains("100", Find<Label>(page, "landing-pages-item-limit").Text);
    service.CandidatePageInfo = new(null, false, null);
    await model.LoadMoreCandidatesAsync(TestContext.Current.CancellationToken);
    Assert.False(button.IsVisible);
  }

  [Fact]
  public async Task RendersFiveTypePickerContextualControlsAndHumanLabels()
  {
    var service = new Service();
    using var localeController = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var localization = new UiLocalization(localeController);
    using var viewModel = new LandingPagesViewModel(service, localization, localeController);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel, localeController, localization);

    var typePicker = Find<Picker>(page, "landing-pages-item-type-picker");
    Assert.Equal(
        ["Link", "Profile link", "Review", "Referral link", "Topic group"],
        typePicker.ItemsSource.Cast<LandingPageItemTypeOption>().Select(option => option.LocalizedLabel));
    Assert.NotNull(Find<Entry>(page, "landing-pages-link-label"));
    Assert.NotNull(Find<Entry>(page, "landing-pages-link-url"));
    Assert.NotNull(Find<Picker>(page, "landing-pages-candidate-picker"));
    Assert.NotNull(Find<Picker>(page, "landing-pages-topic-picker"));
    Assert.NotNull(Find<CollectionView>(page, "landing-pages-group-reviews"));
    Assert.NotNull(Find<CollectionView>(page, "landing-pages-group-referral-links"));
    Assert.NotNull(Find<Button>(page, "landing-pages-add-item"));
    Assert.NotNull(Find<Button>(page, "landing-pages-save-content"));
    Assert.Empty(Descendants<WebView>(page));

    viewModel.SelectedItemTypeOption = viewModel.ItemTypeOptions.Single(option => option.Type == LandingPageAddType.Review);
    var candidatePicker = Find<Picker>(page, "landing-pages-candidate-picker");
    Assert.True(candidatePicker.IsVisible);
    Assert.Equal(["Best Travel Card", "Travel Card Benefits"],
        candidatePicker.ItemsSource.Cast<LandingPagePickerOption>().Select(option => option.LocalizedLabel));
    Assert.DoesNotContain(candidatePicker.Items, label => label.Contains("review-", StringComparison.Ordinal));

    viewModel.SelectedItemTypeOption = viewModel.ItemTypeOptions.Single(option => option.Type == LandingPageAddType.TopicGroup);
    viewModel.SelectedTopicOption = Assert.Single(viewModel.TopicOptions);
    var groupReviews = Find<CollectionView>(page, "landing-pages-group-reviews");
    var reviewTemplate = Assert.IsAssignableFrom<Element>(groupReviews.ItemTemplate.CreateContent());
    reviewTemplate.BindingContext = viewModel.GroupReviewOptions[0];
    var reviewCheck = Find<CheckBox>(reviewTemplate, "landing-pages-group-review-member");
    reviewCheck.IsChecked = true;
    Assert.True(viewModel.GroupReviewOptions[0].IsSelected);

    Assert.Equal(LandingPageAddType.TopicGroup, Assert.IsType<LandingPageItemTypeOption>(typePicker.SelectedItem).Type);
    typePicker.SelectedItem = null;
    Assert.Equal(LandingPageAddType.TopicGroup, viewModel.SelectedItemTypeOption.Type);
    Assert.True(viewModel.GroupReviewOptions[0].IsSelected);
    var originalItemTypeOptions = typePicker.ItemsSource;
    var propertyChanges = new List<string?>();
    viewModel.PropertyChanged += (_, args) => propertyChanges.Add(args.PropertyName);
    localeController.ApplySavedLocale("es");
    Assert.NotSame(originalItemTypeOptions, typePicker.ItemsSource);
    Assert.Equal(LandingPageAddType.TopicGroup, Assert.IsType<LandingPageItemTypeOption>(typePicker.SelectedItem).Type);
    Assert.True(viewModel.GroupReviewOptions[0].IsSelected);
    Assert.Equal(LandingPageAddType.TopicGroup, viewModel.SelectedItemTypeOption.Type);
    Assert.Contains(nameof(LandingPagesViewModel.DraftItems), propertyChanges);
    Assert.Equal(
        ["Enlace", "Enlace de perfil", "Reseña", "Enlace de referido", "Grupo de temas"],
        typePicker.Items);
  }

  [Fact]
  public async Task AppearanceRefreshIsUserReachableAndPreservesSamePageDrafts()
  {
    var service = new Service();
    var viewModel = new LandingPagesViewModel(service);
    var page = CreatePage(viewModel);
    await page.LoadForAppearanceAsync(TestContext.Current.CancellationToken);
    viewModel.Title = "Draft title";
    viewModel.LinkLabel = "Docs";
    viewModel.LinkAddressText = "https://example.com/docs";

    service.Page = service.Page with { Title = "Server title" };
    await page.LoadForAppearanceAsync(TestContext.Current.CancellationToken);

    Assert.Equal(2, service.PageFetchCount);
    Assert.Equal(2, service.CandidateFetchCount);
    Assert.Equal(2, service.DetailFetchCount);
    Assert.Equal("Draft title", viewModel.Title);
    Assert.Equal("Docs", viewModel.LinkLabel);
    Assert.Equal("https://example.com/docs", viewModel.LinkAddressText);
  }

  [Fact]
  public async Task RowAndEditorOpenTheirOwnAnalyticsWithoutDiscardingDrafts()
  {
    var service = new Service();
    using var model = new LandingPagesViewModel(service);
    using var handler = new RecordingHandler(ApiFixtureLoader.LoadResponse("native.memberships.plans.default"));
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var page = CreatePage(model, client: new VouchaApiClient(http));
    var navigation = new NavigationPage(page);
    await page.LoadForAppearanceAsync(TestContext.Current.CancellationToken);
    model.Title = "Unsaved";
    var list = Find<CollectionView>(page, "landing-pages-list");
    var row = Assert.IsAssignableFrom<Element>(list.ItemTemplate.CreateContent());
    row.BindingContext = model.Pages[1];

    Find<Button>(row, "landing-pages-row-analytics").SendClicked();

    Assert.Equal("landing-page-2", service.LastAnalyticsId);
    Assert.Equal("Other page", Find<Label>(page, "landing-pages-analytics-title").Text);
    Assert.True(Find<Label>(page, "landing-pages-analytics-upgrade-required").IsVisible);
    Assert.False(Find<VerticalStackLayout>(page, "landing-pages-analytics-values").IsVisible);
    var plans = Find<Button>(page, "landing-pages-analytics-plans");
    Assert.True(plans.IsVisible);
    plans.SendClicked();
    var request = Assert.Single(handler.Requests);
    Assert.Equal(HttpMethod.Get, request.Method);
    Assert.Equal("/api/v1/memberships/plans", request.PathAndQuery);
    var comparison = Assert.IsType<MembershipPlansPage>(navigation.CurrentPage);
    Assert.Contains(Descendants<Label>(comparison), label => label.Text == "Contribution capacity: More");
    await navigation.PopAsync();
    Assert.Same(page, navigation.CurrentPage);

    await page.LoadForAppearanceAsync(TestContext.Current.CancellationToken);
    Assert.Equal("landing-page-2", service.LastAnalyticsId);
    Assert.Equal("Unsaved", model.Title);

    Find<Button>(page, "landing-pages-editor-analytics").SendClicked();

    Assert.Equal("landing-page-1", service.LastAnalyticsId);
    Assert.False(plans.IsVisible);
    Assert.True(Find<VerticalStackLayout>(page, "landing-pages-analytics-values").IsVisible);
    Assert.Equal("Unsaved", model.Title);
    Assert.Equal(2, service.DetailFetchCount);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ReturningAfterDisappearanceRestoresTheRowWhileEditingAnotherPage(bool polling)
  {
    var service = new Service();
    using var model = new LandingPagesViewModel(service, delay: (_, token) => Task.Delay(Timeout.Infinite, token));
    var page = CreatePage(model);
    var cancellation = TestContext.Current.CancellationToken;
    await page.LoadForAppearanceAsync(cancellation);
    model.Title = "Draft";
    var held = new TaskCompletionSource<LandingPageAnalyticsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    service.RowAnalytics = token => polling
        ? Task.FromResult(new LandingPageAnalyticsResponse(new LandingPageAnalytics(
            0, 0, 0, 0, [], [], [], new LandingPageConversionFunnel(0, 0, 0, 0), Status: "pending")))
        : held.Task.WaitAsync(token);
    var load = model.LoadAnalyticsAsync(model.Pages[1], cancellation);
    Assert.Equal(polling, model.IsAnalyticsComputing);
    Assert.Equal(!polling, model.IsLoadingAnalytics);

    model.StopAnalyticsPolling();
    await load.WaitAsync(cancellation);
    Assert.False(model.IsAnalyticsComputing);
    Assert.False(model.IsLoadingAnalytics);
    service.RowAnalytics = null;
    model.ResumeAnalyticsPolling();
    await page.LoadForAppearanceAsync(cancellation);

    Assert.Equal("landing-page-2", service.LastAnalyticsId);
    Assert.Equal("Other page", Find<Label>(page, "landing-pages-analytics-title").Text);
    Assert.Equal("landing-page-1", model.SelectedPage?.Id);
    Assert.Equal("Draft", model.Title);
  }

  [Theory]
  [InlineData("landing-page-1")]
  [InlineData("landing-page-2")]
  public async Task ReturningKeepsTheAnalyticsTargetWhenOneOfThePagesWasDeleted(string removedId)
  {
    var service = new Service();
    using var model = new LandingPagesViewModel(service);
    var page = CreatePage(model);
    var cancellation = TestContext.Current.CancellationToken;
    await page.LoadForAppearanceAsync(cancellation);
    await model.LoadAnalyticsAsync(model.Pages[1], cancellation);
    model.Title = "Draft";
    service.RemovedPageId = removedId;

    await page.LoadForAppearanceAsync(cancellation);

    Assert.Equal("Other page", Find<Label>(page, "landing-pages-analytics-title").Text);
    Assert.Equal("landing-page-2", service.LastAnalyticsId);
    if (removedId == "landing-page-1")
    {
      Assert.Null(model.SelectedPage);
      Assert.True(Find<Button>(page, "landing-pages-analytics-plans").IsVisible);
      Assert.Equal(3, service.AnalyticsFetchCount);
    }
    else
    {
      Assert.Equal("Draft", model.Title);
      Assert.False(Find<Button>(page, "landing-pages-analytics-plans").IsVisible);
      Assert.False(Find<VerticalStackLayout>(page, "landing-pages-analytics-values").IsVisible);
      Assert.Equal(3, service.AnalyticsFetchCount);
      var unavailable = UiLocalization.English.Localize(UiMessageKey.NativeDotnetGrowthUnavailable);
      Assert.Contains(Descendants<Label>(page), label => label.IsVisible && label.Text == unavailable);
    }
  }

  [Fact]
  public async Task SavingEditorContentKeepsAnotherPagesAnalyticsVisible()
  {
    var service = new Service();
    using var model = new LandingPagesViewModel(service);
    var page = CreatePage(model);
    var cancellation = TestContext.Current.CancellationToken;
    await page.LoadForAppearanceAsync(cancellation);
    await model.LoadAnalyticsAsync(model.Pages[1], cancellation);
    model.AddLink("Docs", "https://example.com/docs");

    Assert.True(await model.SaveContentAsync(cancellation));

    Assert.Equal("landing-page-1", model.SelectedPage?.Id);
    Assert.Equal("Other page", Find<Label>(page, "landing-pages-analytics-title").Text);
    Assert.True(Find<Button>(page, "landing-pages-analytics-plans").IsVisible);
    Assert.Equal(2, service.AnalyticsFetchCount);
  }

  [Fact]
  public async Task PendingAnalyticsRenderStillComputingInsteadOfValuesAfterTheLastRefetch()
  {
    var service = new Service { AnalyticsStatus = "pending" };
    using var viewModel = new LandingPagesViewModel(service, delay: (_, _) => Task.CompletedTask);
    var page = CreatePage(viewModel);

    await page.LoadForAppearanceAsync(TestContext.Current.CancellationToken);

    Assert.True(Find<Label>(page, "landing-pages-analytics-still-computing").IsVisible);
    Assert.False(Find<Label>(page, "landing-pages-analytics-computing").IsVisible);
    Assert.True(Find<Button>(page, "landing-pages-analytics-reload").IsVisible);
    Assert.False(Find<VerticalStackLayout>(page, "landing-pages-analytics-values").IsVisible);
    Assert.Equal(7, service.AnalyticsFetchCount);
  }

  private static LandingPagesPage CreatePage(
      LandingPagesViewModel viewModel,
      UiLocaleController? controller = null,
      UiLocalization? localization = null,
      VouchaApiClient? client = null)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    controller ??= new UiLocaleController(new StubDeviceLanguageProvider("en"));
    localization ??= new UiLocalization(controller);
    _ = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
        ["UiLocaleVersion"] = new UiLocaleVersion(controller),
        ["UiLocalizedValue"] = new UiLocalizedValueConverter(localization),
      },
    };
    return new LandingPagesPage(viewModel,
        client ?? new VouchaApiClient(new HttpClient(new RecordingHandler([])) { BaseAddress = new Uri("https://api.test") }));
  }

  private static T Find<T>(Element root, string automationId) where T : Element =>
      Assert.Single(Descendants<T>(root), element => element.AutomationId == automationId);

  private static IEnumerable<T> Descendants<T>(Element root) where T : Element =>
      root.GetVisualTreeDescendants().OfType<T>();

  private sealed class Service : ILandingPagesService
  {
    public LandingPage Page { get; set; } = CreatePageValue();
    public PageInfo CandidatePageInfo { get; set; } = new(null, false, null);
    public int PageFetchCount { get; private set; }
    public int CandidateFetchCount { get; private set; }
    public int DetailFetchCount { get; private set; }
    public int AnalyticsFetchCount { get; private set; }
    public string? RemovedPageId { get; set; }
    public string? LastAnalyticsId { get; private set; }
    public string? AnalyticsStatus { get; init; }
    public Func<CancellationToken, Task<LandingPageAnalyticsResponse>>? RowAnalytics { get; set; }

    public Task<LandingPagesResponse> FetchPagesAsync(CancellationToken cancellationToken = default)
    {
      PageFetchCount++;
      var pages = new[] { Page, Page with { Id = "landing-page-2", Title = "Other page", IsDefault = false } };
      return Task.FromResult(new LandingPagesResponse(
          pages.Where(row => row.Id != RemovedPageId).ToArray(), new PageInfo(null, false, null)));
    }
    public Task<LandingPageCandidatesResponse> FetchCandidatesAsync(int? limit = null, string? after = null, CancellationToken cancellationToken = default)
    { CandidateFetchCount++; return Task.FromResult(new LandingPageCandidatesResponse(CreateCandidates()) { ItemLimit = 100, PageInfo = CandidatePageInfo }); }
    public Task<LandingPageDetailResponse> FetchDetailAsync(string pageId, CancellationToken cancellationToken = default)
    { DetailFetchCount++; return Task.FromResult(new LandingPageDetailResponse(Page) { ItemLimit = 100 }); }
    public Task<LandingPageAnalyticsResponse> FetchMyLandingPageAnalyticsAsync(string pageId, CancellationToken cancellationToken = default)
    {
      LastAnalyticsId = pageId;
      AnalyticsFetchCount++;
      if (pageId == RemovedPageId) throw new VouchaApiException(System.Net.HttpStatusCode.NotFound, null);
      if (pageId == "landing-page-2")
      {
        return RowAnalytics?.Invoke(cancellationToken) ?? throw new VouchaApiException(System.Net.HttpStatusCode.Forbidden, null);
      }
      return Task.FromResult(new LandingPageAnalyticsResponse(new LandingPageAnalytics(0, 0, 0, 0, [], [], [], new LandingPageConversionFunnel(0, 0, 0, 0), Status: AnalyticsStatus)));
    }
    public Exception? SaveError { get; init; }
    public Task<LandingPageDetailResponse> CreateAsync(CreateLandingPageBody body, CancellationToken cancellationToken = default) =>
        throw SaveError ?? new NotSupportedException();
    public Task<LandingPageDetailResponse> UpdateAsync(string pageId, UpdateLandingPageBody body, CancellationToken cancellationToken = default) =>
        throw SaveError ?? new NotSupportedException();
    public Task<LandingPageDetailResponse> SetDefaultAsync(string pageId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task DeleteAsync(string pageId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<LandingPageDetailResponse> ReplaceItemsAsync(string pageId, ReplaceLandingPageItemsBody body, CancellationToken cancellationToken = default) =>
        SaveError is null ? Task.FromResult(new LandingPageDetailResponse(Page) { ItemLimit = 100 })
            : Task.FromException<LandingPageDetailResponse>(SaveError);
    public Task<LandingPagesResponse> FetchAdminUserLandingPagesAsync(string userId, CancellationToken cancellationToken = default) => throw new NotSupportedException();
    public Task<AdminLandingPageAnalyticsResponse> FetchAdminLandingPageAnalyticsAsync(string username, string slug, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    private static LandingPage CreatePageValue() => new(
        "landing-page-1", "user-1", "My Links", null, "links", true,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, []);

    private static LandingPageCandidates CreateCandidates()
    {
      var ratings = new[] { new LandingPageReviewTopicRating("topic-1", "Travel Cards", "travel-cards", 5, 0) };
      return new LandingPageCandidates(
          true,
          [new LandingPageProfileLink("profile-1", "user-1", "url", 0, null, new Uri("https://example.com"), null, "Website", null, DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch)],
          [
            new LandingPageReview("review-1", "Best Travel Card", null, "Review", DateTimeOffset.UnixEpoch, ratings),
            new LandingPageReview("review-2", "Travel Card Benefits", null, "Review", DateTimeOffset.UnixEpoch, ratings),
          ],
          [new LandingPageReferralLink("referral-1", "topic-1", "Travel Cards", "travel-cards", "Apply", new Uri("https://example.com/apply"))]);
    }
  }

}
