using Voucha.Client.Core;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Analytics;
using System.Diagnostics.CodeAnalysis;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.ReferralLinks;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.FollowerDistributions;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage : ContentPage
{
  private readonly ReviewRatingHost ratings;
  private readonly PostDetailPageBinding binding;
  private string? viewedPost;
  private readonly ISessionStore sessionStore;
  private readonly IServiceProvider serviceProvider;
  private readonly EmailVerificationRecoveryCoordinator emailRecovery;
  private readonly string focusedCommentId;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly SessionChangedSubscription sessionChangedSubscription = new();

  public PostDetailPage(
      ICommentThreadService commentThreadService,
      IPostsService postsService,
      ISessionStore sessionStore,
      IServiceProvider serviceProvider,
      string postId,
      string? focusedCommentId = null)
  {
    InitializeComponent();
    this.sessionStore = sessionStore;
    this.serviceProvider = serviceProvider;
    emailRecovery = serviceProvider.GetRequiredService<EmailVerificationRecoveryCoordinator>();
    this.focusedCommentId = focusedCommentId ?? string.Empty;
    binding = new PostDetailPageBinding(
        new CommentThreadViewModel(commentThreadService, postsService, postId, sessionStore.Current.Identity?.Id),
        sessionStore,
        serviceProvider.GetRequiredService<IUiLocalization>(),
        serviceProvider.GetRequiredService<IUiLocaleController>(),
        new AnonymousCommentCollapseStore());
    ratings = new ReviewRatingHost(RatingHost, sessionStore, serviceProvider.GetRequiredService<VouchaApiClient>());
    var readPanel = new PostReadPanel(binding.ViewModel, sessionStore, serviceProvider.GetRequiredService<VouchaApiClient>(),
        () => { if (sessionChangedSubscription.IsAttached) PostHeading.SetSemanticFocus(); });
    PostReadHost.Content = readPanel;
    binding.DetailOpened = viewer =>
    {
      if (!sessionChangedSubscription.IsAttached) return;
      if (viewer == sessionStore.Current && !binding.ViewModel.IsRootUnpublished && binding.RootRow is { } row
          && viewedPost != row.Id && serviceProvider.GetService<IProductSurfaceAnalytics>()?.PrepareEntityVisit(EntityPage.Post) is { } visit)
      {
        viewedPost = row.Id;
        visit(row.Id);
      }
      _ = readPanel.OpenAsync(viewer);
    };
    RootReferences.ReferenceOpened = link =>
    {
      if (binding.RootRow is { } row)
        serviceProvider.RecordReaderClick(ReaderClick.PostReference(row.Id, link.ItemId), link.Url);
    };
    sessionChangedHandler = (_, _) => MainThread.BeginInvokeOnMainThread(() =>
    {
      _ = binding.RefreshAfterSessionChangedAsync(focusedCommentId: this.focusedCommentId);
      ShowAuthorProof();
    });
    binding.PropertyChanged += (_, args) =>
    {
      if (args.PropertyName is not (nameof(PostDetailPageBinding.RootRow)
          or nameof(PostDetailPageBinding.ReviewLinkedExperiences))) return;
      readPanel.Render();
      ratings.Show(binding.RootRow);
      ShowAuthorProof();
      ShowExperienceReferrals();
      ShowSeries();
      ShowLinkedExperiences();
    };
    BindingContext = binding;
  }

  private (string? PostId, string? ViewerId, ExperienceSeriesNeighbors? Neighbors, bool? Follow, bool? FollowUp) seriesFor;

  private (IReadOnlyList<ReviewLinkedExperience>? Linked, string? Untitled) linkedExperiencesShown;

  private (string Post, string Program, SessionSnapshot Viewer)? referralContext;

  private void ShowExperienceReferrals()
  {
    var post = binding.ViewModel.IsRootReadOnly ? null : binding.RootRow?.Post;
    if (!sessionChangedSubscription.IsAttached) return;
    if (post?.ExperienceReferralProgramId is not { } program)
    {
      ClearExperienceReferrals();
      return;
    }

    var context = (post.Id, program, sessionStore.Current);
    if (referralContext == context) return;
    ClearExperienceReferrals();
    referralContext = context;
    var panel = new ExperienceReferralLinksView(serviceProvider.GetRequiredService<ReferralLinksViewModel>(),
        serviceProvider.GetRequiredService<INativeExternalBrowser>(), program);
    ExperienceReferralsHost.Content = panel;
    _ = PageLoadGuard.RunAsync(() => panel.LoadAsync());
  }

  private void ClearExperienceReferrals()
  {
    referralContext = null;
    (ExperienceReferralsHost.Content as ExperienceReferralLinksView)?.Close();
    ExperienceReferralsHost.Content = null;
  }

  private void ShowLinkedExperiences()
  {
    var localization = serviceProvider.GetRequiredService<IUiLocalization>();
    // The untitled text is resolved into the rows, so a locale change rebuilds them.
    var shown = (
        binding.HasRoot ? binding.ReviewLinkedExperiences : null,
        localization.Localize(UiMessageKey.ExtractedPostsReviewLinkedExperiencesUntitled));
    if (shown == linkedExperiencesShown) return;
    linkedExperiencesShown = shown;
    LinkedExperiencesHost.Content = shown.Item1 is { Count: > 0 } linked
        ? new ReviewLinkedExperiencesView(ReviewLinkedExperienceRow.From(linked, localization))
        : null;
  }

  // One view per post and account, so a late follow answer cannot reach another one.
  private void ShowSeries()
  {
    var post = binding.ViewModel.IsRootReadOnly ? null : binding.RootRow?.Post;
    var viewerId = binding.CurrentUserId;
    // A vote or a count change keeps the view; a new post, account or series rebuilds it.
    var shown = (post?.Id, viewerId, post?.ExperienceSeriesNeighbors,
        post?.CanFollowExperienceSeries, post?.CanAddExperienceFollowUp);
    if (shown == seriesFor) return;
    seriesFor = shown;
    (SeriesHost.Content as ExperienceSeriesPanelView)?.Close();
    SeriesHost.Content = post is null
        ? null
        : new ExperienceSeriesPanelView(new ExperienceSeriesViewModel(
            serviceProvider.GetRequiredService<VouchaApiClient>(),
            post,
            viewerId,
            serviceProvider.GetRequiredService<IUiLocalization>(),
            serviceProvider.GetRequiredService<IUiLocaleController>()));
  }

  private async void OnFollowerSendClicked(object? sender, EventArgs args)
  {
    if (sender is Button { CommandParameter: PostDetailPageRow { IsEligibleForFollowerDistribution: true } row })
      if (FollowerDistributionActions.CanSendPost(sessionStore, row.Post.CreatedById, row.Post.PostType, row.Post.ParentId, row.Post.Privacy, row.Post.Broadcast))
        await FollowerDistributionActions.ShowAsync(this, serviceProvider, sessionStore, FollowerDistributionTargetKind.Post, row.Id);
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types", Justification = "MAUI lifecycle handlers must not throw.")]
  protected override async void OnAppearing()
  {
    base.OnAppearing();
    AttachSessionChanged();
    AttachBluesky(serviceProvider.GetRequiredService<INavigationViewerProvider>(),
        serviceProvider.GetRequiredService<INativeExternalBrowser>(),
        serviceProvider.GetRequiredService<AppConfig>().WebBaseUrl ?? new Uri(AppConfig.DefaultWebBaseUrl));
    // Dismissing the modal can reactivate this page before the editor returns its selection.
    if (activeReviewEdit?.IsAvailable == true)
    {
      ShowAuthorProof();
      return;
    }
    try
    {
      await binding.LoadAsync(string.IsNullOrWhiteSpace(focusedCommentId) ? null : focusedCommentId).ConfigureAwait(true);
      ShowAuthorProof();
    }
    catch (Exception ex)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }

  protected override void OnDisappearing()
  {
    viewedPost = null;
    ClearExperienceReferrals();
    DetachBluesky();
    ClearAuthorProof();
    DetachSessionChanged();
    base.OnDisappearing();
  }
}
