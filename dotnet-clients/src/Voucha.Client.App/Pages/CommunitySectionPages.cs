using System.ComponentModel;
using Voucha.Client.App.Controls;
using Voucha.Client.Core;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

[QueryProperty(nameof(Slug), "slug")]
public abstract partial class CommunitySectionPage : ContentPage
{
  private readonly CommunityDetailViewModel viewModel;
  private readonly ISessionStore sessionStore;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly CommunityDetailSurfaceSection section;
  private readonly IServiceProvider? serviceProvider;
  private readonly Label titleLabel = new() { FontAttributes = FontAttributes.Bold, FontSize = 20 };
  private readonly Label metaLabel = new();
  private readonly Label provenanceLabel = new();
  private readonly Label errorLabel = new() { TextColor = Colors.Red };
  private readonly Button bansButton = CommunityBanLink.Create();
  private readonly Button joinButton = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetCsharpCommunitiesJoin);
  private readonly Button leaveButton = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetCsharpCommunitiesLeave);
  private readonly Button archiveButton = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetCsharpCommunitiesArchive);
  private readonly Button unarchiveButton = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeDotnetCsharpCommunitiesUnarchive);
  private readonly View actionPanel;
  private readonly CollectionView rowsView = new() { ItemSizingStrategy = ItemSizingStrategy.MeasureAllItems };
  private readonly Button loadMoreButton = UiCopy.Bind(
      new Button(),
      Button.TextProperty,
      UiMessageKey.NativeDotnetDirectMessagesLoadMore);
  private readonly HybridPaginationControl paginationControl;
  private Switch? settingsAllowReviewPostsSwitch;
  private Switch? settingsAllowExperiencePostsSwitch;
  private string? slug;
  private string? initialModmailThreadId;

  protected CommunitySectionPage(
      CommunityDetailViewModel viewModel,
      ISessionStore sessionStore,
      CommunityDetailSurfaceSection section,
      UiMessageKey title,
      IServiceProvider? serviceProvider = null,
      AppConfig? config = null)
  {
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    this.sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
    sessionChangedHandler = (_, _) => Dispatcher.Dispatch(() => _ = RefreshAfterSessionChangedAsync());
    this.section = section;
    this.serviceProvider = serviceProvider;
    this.config = config ?? AppConfig.FromAssembly(typeof(CommunitySectionPage).Assembly);
    paginationControl = new HybridPaginationControl
    {
      PaginationId = $"community-{section.ToString().ToLowerInvariant()}",
    };
    BindingContext = viewModel;
    SetDynamicResource(TitleProperty, title.Value);
    viewModel.PropertyChanged += OnPropertyChanged;
    joinButton.Clicked += async (_, _) => await MutateAsync(viewModel.JoinAsync).ConfigureAwait(true);
    leaveButton.Clicked += async (_, _) => await MutateAsync(viewModel.LeaveAsync).ConfigureAwait(true);
    archiveButton.Clicked += async (_, _) => await MutateAsync(viewModel.ArchiveAsync).ConfigureAwait(true);
    unarchiveButton.Clicked += async (_, _) => await MutateAsync(viewModel.UnarchiveAsync).ConfigureAwait(true);
    loadMoreButton.Clicked += async (_, _) =>
    {
      await viewModel.LoadMoreCommunityListAsync().ConfigureAwait(true);
      Render();
    };
    paginationControl.LoadNextPageRequested += OnLoadNextPageRequested;
    InitializePendingReportsPagination();
    rowsView.RemainingItemsThreshold = 2;
    rowsView.RemainingItemsThresholdReached += (_, _) =>
    {
      if (viewModel.CanAutomaticallyLoadCommunityList)
        paginationControl.TryLoadAutomatically();
    };
    actionPanel = BuildActionPanel();
    actionPanel.IsVisible = false;
    InitializeTransparencyRangeSelector();
    InitializeRestrictionStatusPanel();
    rowsView.ItemTemplate = new DataTemplate(TrackedRow);
    Content = new ScrollView
    {
      Content = new VerticalStackLayout
      {
        Padding = 16,
        Spacing = 12,
        Children =
        {
          titleLabel,
          CommunityImagesView(),
          metaLabel,
          provenanceLabel,
          staffChannelLabel,
          staffClientLabel,
          staffVerificationLabel,
          new HorizontalStackLayout { Spacing = 8, Children = { joinButton, bansButton, leaveButton, archiveButton, unarchiveButton } },
          actionPanel,
          transparencyRangeSelector,
          errorLabel,
          pendingReportsPanel,
          modmailHeaderPanel,
          restrictionStatusPanel,
          rowsView,
          paginationControl,
          loadMoreButton,
        },
      },
    };
    AttachSectionViewport();
  }

  public string? Slug { get => slug; set => slug = value; }

  public string? InitialModmailThreadId { get => initialModmailThreadId; set => initialModmailThreadId = value; }

  public bool IsMemberModmailRoute { set => viewModel.IsMemberModmailRoute = value; }

  private async Task LoadAsync(string idOrSlug)
  {
    if (initialRouteState.TryTakeModerationTransparencyRange(out var initialRange))
    {
      viewModel.SetModerationTransparencyRange(initialRange);
    }
    if (section is CommunityDetailSurfaceSection.Moderation or CommunityDetailSurfaceSection.Modmail &&
        !string.IsNullOrWhiteSpace(InitialModmailThreadId))
    {
      await viewModel.LoadModmailThreadSurfaceAsync(idOrSlug, InitialModmailThreadId).ConfigureAwait(true);
    }
    else
    {
      await viewModel.LoadSurfaceAsync(idOrSlug, section).ConfigureAwait(true);
    }
    Render();
  }

  private async Task MutateAsync(Func<CancellationToken, Task<bool>> action)
  {
    await action(CancellationToken.None).ConfigureAwait(true);
    Render();
  }

  private async void OnLoadNextPageRequested(object? sender, EventArgs args)
  {
    await LoadNextPageAsync().ConfigureAwait(true);
    Render();
  }

  private void OnPropertyChanged(object? sender, PropertyChangedEventArgs e)
  {
    if (AffectsPendingReports(e.PropertyName)) RenderPendingReports();
    if (AffectsRenderedSurface(e.PropertyName))
    {
      Render();
    }
  }

  private void Render()
  {
    RefreshLocalizedPickers();
    RefreshBanPicker();
    RenderCommunityImages();
    titleLabel.Text = viewModel.Community?.Name ?? Title;
    metaLabel.Text = viewModel.Community is null
        ? UiCopy.Localize(UiMessageKey.NativeDotnetResidualCommunity)
        : viewModel.IsArchived
            ? UiCopy.Localize(UiMessageKey.NativeDotnetCsharpCommunitiesArchived)
            : viewModel.Community.Visibility;
    provenanceLabel.Text = PublicProvenanceLabels.Resolve(viewModel.Community?.Provenance, UiCopy.CurrentLocalization);
    provenanceLabel.IsVisible = provenanceLabel.Text is not null;
    RenderStaffProvenance();
    errorLabel.Text = PaginationErrorMessage();
    errorLabel.IsVisible = CommunityModerationTransparencyControls.ShouldShowErrorLabel(
        viewModel.HasError, viewModel.HasCommunityListPaginationError, viewModel.TransparencyPaginationError);
    joinButton.IsVisible = viewModel.CanJoin;
    bansButton.IsVisible = viewModel.HasActiveBan;
    leaveButton.IsVisible = viewModel.CanLeave;
    archiveButton.IsVisible = viewModel.CanArchive;
    unarchiveButton.IsVisible = viewModel.CanUnarchive;
    actionPanel.IsVisible = CanShowActionPanel();
    RenderInviteActions();
    RenderTransparencyRangeSelector();
    RenderRestrictionStatus();
    UpdateSettingsSwitches();
    rowsView.ItemsSource = section == CommunityDetailSurfaceSection.Applications ? viewModel.ApplicationRows : Rows();
    RenderModmailHeader();
    RenderPendingReports();
    ConfigurePaginationControl();
    loadMoreButton.IsVisible = viewModel.HasMoreCommunityList &&
        !viewModel.CanAutomaticallyLoadCommunityList;
    loadMoreButton.IsEnabled = viewModel.CanLoadMoreCommunityList;
  }

}
