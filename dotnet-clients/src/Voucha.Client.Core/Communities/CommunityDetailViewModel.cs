using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel :
    ObservableObject,
    IDisposable,
    IUiLocaleChangeListener
{
  private readonly ICommunitiesService service;
  private readonly ISessionStore? sessionStore;
  private readonly IUiLocalization localization;
  private string communityIdOrSlug = "";
  private Community? community;
  private CommunityOwner? owner;
  private CommunityMember? membership;
  private CommunityMetrics? communityMetrics;
  private CommunityListItemCountsResponse? listItemCounts;
  private IReadOnlyList<CommunityMemberRow> members = [];
  private IReadOnlyList<CommunityPostRow> posts = [];
  private bool hasPendingApplication;
  private LoadState state = LoadState.Idle;
  private string? errorMessage;
  private UiMessageKey? capErrorKey;
  private int? feedLimit;
  private long communityContextRevision;
  private readonly IDisposable? localeSubscription;

  public Community? Community
  {
    get => community;
    private set
    {
      if (SetProperty(ref community, value))
      {
        RaiseDerivedStateChanged();
      }
    }
  }

  public CommunityOwner? Owner
  {
    get => owner;
    private set => SetProperty(ref owner, value);
  }

  public CommunityMember? Membership
  {
    get => membership;
    private set
    {
      if (SetProperty(ref membership, value))
      {
        RaiseDerivedStateChanged();
      }
    }
  }

  public CommunityMetrics? CommunityMetrics
  {
    get => communityMetrics;
    private set => SetProperty(ref communityMetrics, value);
  }

  public CommunityListItemCountsResponse? ListItemCounts
  {
    get => listItemCounts;
    private set => SetProperty(ref listItemCounts, value);
  }

  public IReadOnlyList<CommunityMemberRow> Members
  {
    get => members;
    private set => SetProperty(ref members, value);
  }

  public IReadOnlyList<CommunityPostRow> Posts
  {
    get => posts;
    private set => SetProperty(ref posts, value);
  }

  public bool HasPendingApplication
  {
    get => hasPendingApplication;
    private set
    {
      if (SetProperty(ref hasPendingApplication, value))
      {
        RaiseDerivedStateChanged();
      }
    }
  }

  public LoadState State
  {
    get => state;
    private set => SetPropertyAndNotify(ref state, value, [nameof(IsLoading), nameof(HasError)]);
  }

  public bool IsLoading => State == LoadState.Loading;

  public string? ErrorMessage
  {
    get => feedLimit is int limit
        ? localization.Format(UiMessageKey.ExtractedCommunitiesAddCommunityListItemFormFeedLimitReachedF93c20b1, ("limit", limit))
        : capErrorKey is { } key ? localization.Localize(key) : errorMessage;
    private set
    {
      feedLimit = null;
      capErrorKey = null;
      errorIsFromRuleUpdate = false;
      SetPropertyAndNotify(ref errorMessage, value, nameof(HasError));
    }
  }

  public bool HasError => State == LoadState.Error || !string.IsNullOrWhiteSpace(ErrorMessage);

  public bool IsAuthenticated => sessionStore?.Current.IsAuthenticated == true;

  public bool IsArchived => Community?.ArchivedAt is not null;

  private string? detailViewerId;
  private bool hasActiveBan;
  private bool HasViewerDetail => IsAuthenticated && Community is not null && detailViewerId == sessionStore?.Current.Identity?.Id;
  public bool HasActiveBan => HasViewerDetail && hasActiveBan;
  public bool CanJoin => HasViewerDetail && !hasActiveBan && !IsArchived && Membership is null && !HasPendingApplication;

  public bool CanLeave =>
      IsAuthenticated && Community is not null && !IsArchived && Membership is { Role: not "owner" };

  public bool CanArchive => CanManageCommunity && !IsArchived;

  public bool CanUnarchive => CanManageCommunity && IsArchived;

  public bool HasMembers => Members.Count > 0;

  public bool HasPosts => Posts.Count > 0;
}
