using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Bookmarks;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Voting;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Topics;

public sealed partial class TopicDetailViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private readonly ITopicsService topicsService;
  private readonly IBookmarkService bookmarkService;
  private Topic? topic;
  private TopicElection? topicElection;
  private ElectionVote? electionVote;
  private LoadState state = LoadState.Idle;
  private string? errorMessage;
  private string? sourceRssFeedId;
  private PublicContentProvenance? sourceProvenance;
  private StaffContentProvenance? sourceStaffProvenance;
  private bool isStaffViewer;
  private bool isSourceDetail;
  private bool isFollowingTopic;
  private bool isFollowingSource;
  private bool isMutedTopic;
  private bool isMutedSource;
  private ElectionVoteChoice? currentVoteChoice;
  private double? voteScoreNet;
  private int? voteCountUp;
  private int? voteCountDown;
  private readonly IUiLocalization localization;
  private readonly IUiLocaleController? localeController;
  private readonly IProductSurfaceAnalytics? productSignals;
  private readonly Func<DateTimeOffset> now;

  public EmailVerificationGatedMutation EmailVerificationGate { get; } = new();

  public TopicHierarchyViewModel Parents { get; }
  public TopicHierarchyViewModel Children { get; }
  public TopicFollowersViewModel Followers { get; }

  public TopicDetailViewModel(
      ITopicsService topicsService,
      IBookmarkService? bookmarkService = null,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null,
      VouchaApiClient? apiClient = null,
      bool canViewSourceCrawlHistory = false,
      bool canManageSourceCrawls = false,
      bool requiresAuthoritativeSourceCrawlMembership = false,
      IProductSurfaceAnalytics? productSignals = null,
      Func<DateTimeOffset>? now = null)
  {
    this.topicsService = topicsService ?? throw new ArgumentNullException(nameof(topicsService));
    this.bookmarkService = bookmarkService ?? NullBookmarkService.Instance;
    this.localization = localization ?? UiLocalization.English;
    this.localeController = localeController;
    this.productSignals = productSignals;
    Parents = new(this.topicsService, TopicHierarchySide.Parents, this.localization);
    Children = new(this.topicsService, TopicHierarchySide.Children, this.localization);
    Followers = new TopicFollowersViewModel(this.topicsService, this.localization);
    this.now = now ?? (() => DateTimeOffset.UtcNow);
    ApiClient = apiClient;
    CanViewPaidSourceCrawlHistory = canViewSourceCrawlHistory;
    CanManageSourceCrawls = canManageSourceCrawls;
    RequiresAuthoritativeSourceCrawlMembership = requiresAuthoritativeSourceCrawlMembership;
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

}
