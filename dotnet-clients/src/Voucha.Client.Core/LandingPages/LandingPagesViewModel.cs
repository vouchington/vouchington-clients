using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.LandingPages;

public sealed partial class LandingPagesViewModel :
    ObservableObject,
    IDisposable,
    IUiLocaleChangeListener
{
  private readonly ILandingPagesService service;
  private readonly IUiLocalization localization;
  private readonly Func<DateTimeOffset> now;
  private bool canViewAnalytics;
  private readonly Func<CancellationToken, Task<MembershipResponse>>? fetchMembership;
  private readonly IDisposable? localeSubscription;
  private IReadOnlyList<LandingPageRow> pages = [];
  private IReadOnlyList<LandingPageItem> draftItems = [];
  private LandingPageCandidates candidates = new(false, [], [], []);
  private LandingPage? selectedPage;
  private LoadState state = LoadState.Idle;
  private string? errorMessage;
  private string? initialSlug;

  public LandingPagesViewModel(
      ILandingPagesService service,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null,
      bool canViewAnalytics = true,
      Func<CancellationToken, Task<MembershipResponse>>? fetchMembership = null,
      Func<DateTimeOffset>? now = null,
      Func<TimeSpan, CancellationToken, Task>? delay = null)
  {
    analyticsPolling = new(delay);
    this.service = service ?? throw new ArgumentNullException(nameof(service));
    this.localization = localization ?? UiLocalization.English;
    this.canViewAnalytics = canViewAnalytics;
    this.fetchMembership = fetchMembership;
    this.now = now ?? (() => DateTimeOffset.UtcNow);
    InitializePicker();
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public IReadOnlyList<LandingPageRow> Pages
  {
    get => pages;
    private set => SetProperty(ref pages, value);
  }

  public LandingPageCandidates Candidates
  {
    get => candidates;
    private set
    {
      if (SetProperty(ref candidates, value))
      {
        OnPropertyChanged(nameof(CanCreatePage));
        NotifyCandidateState();
      }
    }
  }

  public LandingPage? SelectedPage
  {
    get => selectedPage;
    private set
    {
      if (SetProperty(ref selectedPage, value))
      {
        OnPropertyChanged(nameof(IsContentEditable));
        OnPropertyChanged(nameof(CanAddItem));
        OnPropertyChanged(nameof(IsAnalyticsPaidAccessRequired));
        OnPropertyChanged(nameof(HasSelectedPageAnalyticsSection));
      }
    }
  }

  public IReadOnlyList<LandingPageItem> DraftItems
  {
    get => draftItems;
    private set
    {
      if (SetProperty(ref draftItems, value)) NotifyDraftItemState();
    }
  }

  public void SetInitialSlug(string? slug) =>
      initialSlug = string.IsNullOrWhiteSpace(slug) ? null : slug;

  public LoadState State
  {
    get => state;
    private set => SetPropertyAndNotify(
        ref state,
        value,
        [
          nameof(IsLoading),
          nameof(IsNotLoading),
          nameof(IsContentEditable),
          nameof(CanCreatePage),
          nameof(CanAddItem),
          nameof(HasError),
        ]);
  }

  public bool HasError => State == LoadState.Error;

  public string? ErrorMessage
  {
    get => errorMessage;
    private set => SetProperty(ref errorMessage, value);
  }

}
