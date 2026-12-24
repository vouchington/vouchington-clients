using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Posts;

namespace Voucha.Client.App.Pages;

public sealed class PostsPageBinding : LoadablePageBinding<PostRow>
{
  private readonly PostsListViewModel viewModel;
  private readonly ISessionStore sessionStore;
  private readonly EventHandler<SessionChangedEventArgs> sessionChangedHandler;
  private readonly Func<Task> refresh;
  private readonly SessionChangedSubscription sessionChangedSubscription = new();

  public PostsPageBinding(
      PostsListViewModel viewModel,
      ISessionStore sessionStore,
      Func<Task> refresh) : base(refresh)
  {
    this.viewModel = viewModel;
    this.sessionStore = sessionStore;
    this.refresh = refresh;
    sessionChangedHandler = (_, _) => MainThread.BeginInvokeOnMainThread(() => _ = RefreshAfterSessionChangedAsync());
    viewModel.PropertyChanged += (_, _) =>
    {
      NotifyLoadStateChanged();
      OnPropertyChanged(nameof(HasMore));
      OnPropertyChanged(nameof(PaginationIsLoading));
      OnPropertyChanged(nameof(ShowsNoPosts));
      OnPropertyChanged(nameof(ShowsNoCommunityPosts));
      OnPropertyChanged(nameof(HackerNewsFilterLabel));
      OnPropertyChanged(nameof(IsHackerNewsFilterSelected));
      OnPropertyChanged(nameof(IsHackerNewsFilterVisible));
    };
  }

  public PostTimeRangeSelection TimeRange => viewModel.TimeRange;

  public bool CanVote => sessionStore.Current.CanCastPublicVotes();

  public bool CanClearVote => sessionStore.Current.IsAuthenticated && !sessionStore.Current.CanCastPublicVotes();

  public bool CanRelate => sessionStore.Current.IsAuthenticated;

  public string? CurrentUserId => sessionStore.Current.Identity?.Id;

  public override IReadOnlyList<PostRow> Items => viewModel.Items.Select(row => row with
  {
    ViewerId = CurrentUserId,
    IsStaffViewer = sessionStore.Current.Identity?.Roles?.Any(role =>
        role is "administrator" or "moderator") == true,
  }).ToArray();

  public override bool HasError => viewModel.HasError;

  public override string? ErrorMessage => viewModel.ErrorMessage;

  public bool CanCompose => sessionStore.Current.IsAuthenticated;

  public string HackerNewsFilterLabel => viewModel.HackerNewsFilterLabel;

  public bool IsHackerNewsFilterVisible => viewModel.IsHackerNewsFilterVisible;

  public bool IsHackerNewsFilterSelected => viewModel.HackerNewsFilter == true;

  public bool HasMore => viewModel.HasMore;

  public bool PaginationIsLoading => viewModel.IsLoading;

  public bool ShowsNoPosts => viewModel.ShowsEmptyState && !viewModel.IsCommunitiesFeed;

  public bool ShowsNoCommunityPosts => viewModel.ShowsEmptyState && viewModel.IsCommunitiesFeed;

  protected override bool IsLoading => viewModel.IsLoading;

  public void AttachSessionChanged() =>
      sessionChangedSubscription.TryAttach(sessionStore, sessionChangedHandler);

  public void DetachSessionChanged() =>
      sessionChangedSubscription.TryDetach(sessionStore, sessionChangedHandler);

  internal async Task RefreshAfterSessionChangedAsync()
  {
    OnPropertyChanged(nameof(CanVote));
    OnPropertyChanged(nameof(CanClearVote));
    OnPropertyChanged(nameof(CanRelate));
    OnPropertyChanged(nameof(CurrentUserId));
    OnPropertyChanged(nameof(Items));
    OnPropertyChanged(nameof(CanCompose));
    try
    {
      await refresh().ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is HttpRequestException or InvalidOperationException)
    {
      System.Diagnostics.Debug.WriteLine(ex);
    }
  }
}
