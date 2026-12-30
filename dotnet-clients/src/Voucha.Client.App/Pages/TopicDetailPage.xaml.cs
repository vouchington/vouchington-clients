using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core;
using Voucha.Client.Core.Topics;
using Voucha.Client.App.Controls;

namespace Voucha.Client.App.Pages;

public partial class TopicDetailPage : ContentPage
{
  private readonly TopicDetailViewModel viewModel;
  private readonly ISessionStore sessionStore;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly string topicIdOrSlug;
  private readonly EmailVerificationRecoveryCoordinator emailRecovery;
  private readonly bool showSourceCrawls;
  private readonly bool isSourceDetail;
  private readonly AppConfig config;
  private readonly string? sourceCrawlId;
  private bool lastStaffViewer;
  private string? lastViewerId;
  private bool isVisible;

  public TopicDetailPage(
      TopicDetailViewModel viewModel,
      ISessionStore sessionStore,
      string topicIdOrSlug,
      EmailVerificationRecoveryCoordinator emailRecovery,
      AppConfig config,
      bool showSourceCrawls = false,
      string? sourceCrawlId = null,
      bool isSourceDetail = false)
  {
    InitializeComponent();
    this.viewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
    this.sessionStore = sessionStore ?? throw new ArgumentNullException(nameof(sessionStore));
    sessionChangedHandler = (_, _) => MainThread.BeginInvokeOnMainThread(() => _ = RefreshAfterSessionChangedAsync());
    this.topicIdOrSlug = topicIdOrSlug;
    this.emailRecovery = emailRecovery ?? throw new ArgumentNullException(nameof(emailRecovery));
    this.config = config ?? throw new ArgumentNullException(nameof(config));
    this.showSourceCrawls = showSourceCrawls;
    this.sourceCrawlId = sourceCrawlId;
    this.isSourceDetail = isSourceDetail;
    lastStaffViewer = IsStaffViewer;
    lastViewerId = sessionStore.Current.Identity?.Id;
    BindingContext = viewModel;
    AttachTopicChanges();
    RefreshTopicLogo();
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI lifecycle handlers must not throw.")]
  protected override async void OnAppearing()
  {
    base.OnAppearing();
    isVisible = true;
    viewModel.Activate();
    sessionStore.SessionChanged += sessionChangedHandler;
    AttachTopicChanges();
    RefreshViewerState();
    lastStaffViewer = IsStaffViewer;
    RefreshTopicLogo();
    try
    {
      await viewModel.LoadAsync(topicIdOrSlug, followSource: true, isSourceDetail: isSourceDetail).ConfigureAwait(true);
      if (sourceCrawlId is not null) await viewModel.LoadSourceCrawlAsync(sourceCrawlId).ConfigureAwait(true);
      else if (showSourceCrawls) await viewModel.LoadSourceCrawlsAsync().ConfigureAwait(true);
      await LoadTopicAsidesAsync().ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  protected override void OnDisappearing()
  {
    isVisible = false;
    viewModel.Deactivate();
    sessionStore.SessionChanged -= sessionChangedHandler;
    if (isTopicChangeAttached)
    {
      viewModel.PropertyChanged -= OnViewModelPropertyChanged;
      isTopicChangeAttached = false;
    }
    base.OnDisappearing();
  }

  private bool IsStaffViewer => sessionStore.Current.Identity?.Roles?.Any(role =>
      role is "administrator" or "moderator") == true;

  private void RefreshViewerState() => viewModel.IsStaffViewer = IsStaffViewer;

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI session handlers must not throw.")]
  internal async Task RefreshAfterSessionChangedAsync()
  {
    var viewerId = sessionStore.Current.Identity?.Id;
    var viewerChanged = viewerId != lastViewerId;
    if (viewerChanged)
    {
      viewModel.Deactivate();
      if (isVisible) viewModel.Activate();
      lastViewerId = viewerId;
    }
    var isStaffViewer = IsStaffViewer;
    var gainedStaffAccess = isStaffViewer && !lastStaffViewer;
    lastStaffViewer = isStaffViewer;
    RefreshViewerState();
    if (!isVisible || (!viewerChanged && !gainedStaffAccess)) return;
    try
    {
      await viewModel.LoadAsync(topicIdOrSlug, followSource: true, isSourceDetail: isSourceDetail).ConfigureAwait(true);
      if (sourceCrawlId is not null) await viewModel.LoadSourceCrawlAsync(sourceCrawlId).ConfigureAwait(true);
      else if (showSourceCrawls) await viewModel.LoadSourceCrawlsAsync().ConfigureAwait(true);
      await LoadTopicAsidesAsync().ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  private async void OnChooseVoteClicked(object? sender, EventArgs e)
  {
    if (!sessionStore.Current.CanCastPublicVotes()) return;
    var choice = await SemanticVoteActionSheet.ChooseSentimentAsync(this, viewModel.CurrentVoteChoice);
    if (choice is null) return;
    await viewModel.VoteTopicAsync(choice);
    await emailRecovery.PresentIfRequestedAsync(this, viewModel.EmailVerificationGate);
  }

  private async void OnClearVoteClicked(object? sender, EventArgs e)
  {
    if (!sessionStore.Current.CanClearPublicVote(viewModel.CurrentVoteChoice)) return;
    await viewModel.VoteTopicAsync(null);
    await emailRecovery.PresentIfRequestedAsync(this, viewModel.EmailVerificationGate);
  }

  private async void OnToggleTopicFollowClicked(object? sender, EventArgs e)
  {
    if (sessionStore.Current.IsAuthenticated) await viewModel.ToggleTopicFollowAsync();
  }

  private async void OnToggleTopicMuteClicked(object? sender, EventArgs e)
  {
    if (sessionStore.Current.IsAuthenticated) await viewModel.ToggleTopicMuteAsync();
  }

  private async void OnToggleSourceFollowClicked(object? sender, EventArgs e)
  {
    if (sessionStore.Current.IsAuthenticated) await viewModel.ToggleSourceFollowAsync();
  }

  private async void OnToggleSourceMuteClicked(object? sender, EventArgs e)
  {
    if (sessionStore.Current.IsAuthenticated) await viewModel.ToggleSourceMuteAsync();
  }

  private async void OnShowSourceCrawlsClicked(object? sender, EventArgs e)
  {
    try
    {
      await viewModel.LoadSourceCrawlsAsync().ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  private async void OnLoadMoreSourceCrawlsClicked(object? sender, EventArgs e)
  {
    try
    {
      await viewModel.LoadMoreSourceCrawlsAsync().ConfigureAwait(true);
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  private async void OnSourceCrawlTapped(object? sender, TappedEventArgs e)
  {
    if (e.Parameter is not string crawlId) return;
    await Navigation.PushAsync(new TopicDetailPage(
        viewModel.CreateSourceCrawlDetailViewModel(),
        sessionStore,
        topicIdOrSlug,
        emailRecovery,
        showSourceCrawls: true,
        sourceCrawlId: crawlId,
        isSourceDetail: isSourceDetail,
        config: config));
  }

  private async void OnRetrySourceCrawlHistoryClicked(object? sender, EventArgs e)
  {
    await viewModel.RetrySourceCrawlHistoryAsync().ConfigureAwait(true);
  }
}
