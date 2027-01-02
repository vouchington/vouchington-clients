using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public enum CommunityBrowseSort
{
  Discovery,
  Members,
  Name,
}

public sealed partial class CommunityBrowseViewModel : ObservableObject, IUiLocaleChangeListener
{
  private readonly ICommunitiesService service;
  private readonly IUiLocalization localization;
  private int searchVersion;
  private string query = "";
  private IReadOnlyList<CommunityBrowseRow> results = [];
  private LoadState state = LoadState.Idle;
  private string? errorMessage;

  public CommunityBrowseViewModel(
      ICommunitiesService service,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null)
  {
    this.service = service ?? throw new ArgumentNullException(nameof(service));
    this.localization = localization ?? UiLocalization.English;
    // The locale controller stores weak listeners; avoid making this root-resolved transient disposable.
    _ = localeController?.SubscribeLocaleChanges(this);
  }

  public void OnUiLocaleChanged()
  {
    Results = Results.Select(row => row with { Localization = localization }).ToArray();
    OnPropertyChanged(nameof(SortLabels));
  }

  public IReadOnlyList<string> SortLabels =>
  [
    localization.Localize(UiMessageKey.ExtractedCommunitiesCommunityFiltersDiscovery),
    localization.Localize(UiMessageKey.ExtractedCommunitiesCommunityFiltersMostMembersE7693c16),
    localization.Localize(UiMessageKey.ExtractedCommunitiesCommunityFiltersNameAzCc664106),
  ];

  public CommunityBrowseSort Sort { get; private set; } = CommunityBrowseSort.Discovery;

  public Task ChangeSortAsync(CommunityBrowseSort sort, CancellationToken cancellationToken = default)
  {
    if (Sort == sort) return Task.CompletedTask;
    Sort = sort;
    Results = [];
    return SearchAsync(cancellationToken);
  }

  public string Query
  {
    get => query;
    set => SetProperty(ref query, value ?? string.Empty);
  }

  public IReadOnlyList<CommunityBrowseRow> Results
  {
    get => results;
    private set => SetProperty(ref results, value);
  }

  public LoadState State
  {
    get => state;
    private set
    {
      if (SetProperty(ref state, value))
      {
        OnPropertyChanged(nameof(HasError));
      }
    }
  }

  public string? ErrorMessage
  {
    get => errorMessage;
    private set => SetPropertyAndNotify(ref errorMessage, value, nameof(HasError));
  }

  public bool HasError => State == LoadState.Error || !string.IsNullOrWhiteSpace(ErrorMessage);

  public void ResetForViewerChange()
  {
    ++searchVersion;
    Results = Results.Select(row => row with { HasActiveBan = false, StaffProvenance = null }).ToArray();
    ErrorMessage = null;
    State = LoadState.Idle;
  }

  public Analytics.ReaderContext? DisplayedList { get; private set; }

  public async Task SearchAsync(CancellationToken cancellationToken = default)
  {
    var version = ++searchVersion;
    State = LoadState.Loading;
    ErrorMessage = null;
    try
    {
      var order = Sort switch
      {
        CommunityBrowseSort.Discovery => "discovery",
        CommunityBrowseSort.Members => "members",
        CommunityBrowseSort.Name => "name",
        _ => throw new InvalidOperationException(),
      };
      var submitted = query.Trim();
      var response = await service.SearchAsync(submitted, 25, order, cancellationToken).ConfigureAwait(true);
      if (version != searchVersion) return;
      DisplayedList = new(new("communities"), (submitted, order));
      var activeBans = response.ActiveBanCommunityIds?.ToHashSet(StringComparer.Ordinal);
      Results = response.Results
          .Select(reference =>
          {
            var community = reference.Id is not null && response.Communities.TryGetValue(reference.Id, out var item) ? item : null;
            if (community is null)
            {
              return null;
            }

            response.CommunityMetrics.TryGetValue(community.Id, out var metrics);
            response.Users.TryGetValue(community.CreatedById, out var owner);
            return CommunityBrowseRow.FromCommunity(community, metrics, owner, localization) with
            {
              HasActiveBan = activeBans?.Contains(community.Id) == true,
            };
          })
          .Where(row => row is not null)
          .Select(row => row!)
          .ToArray();
      State = LoadState.Loaded;
    }
    catch (OperationCanceledException)
    {
      if (version == searchVersion) State = LoadState.Idle;
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (version != searchVersion) return;
      ErrorMessage = ex.Message;
      State = LoadState.Error;
    }
  }
}

public sealed record CommunityBrowseRow(
    string Id,
    string Name,
    string Slug,
    int MemberCount,
    int PostCount,
    bool Archived,
    PublicContentProvenance? Provenance = null,
    IUiLocalization? Localization = null,
    StaffContentProvenance? StaffProvenance = null,
    bool IsStaffViewer = false,
    TopicImagePlacement? ProfileImagePlacement = null)
{
  public bool HasActiveBan { get; init; }

  public bool HasProfileImage =>
      !string.IsNullOrWhiteSpace(ProfileImagePlacement?.PlacementId) &&
      !string.IsNullOrWhiteSpace(ProfileImagePlacement.ImageId);

  public string? LocalizedProvenanceLabel => PublicProvenanceLabels.Resolve(Provenance, Localization ?? UiLocalization.English);

  public bool HasProvenance => LocalizedProvenanceLabel is not null;

  public string? StaffChannelLabel => StaffProvenanceLabels.Channel(StaffProvenance, IsStaffViewer, Localization ?? UiLocalization.English);

  public bool HasStaffChannel => StaffChannelLabel is not null;

  public static CommunityBrowseRow FromCommunity(
      Community community, CommunityMetrics? metrics, CommunityOwner? owner, IUiLocalization? localization = null)
  {
    ArgumentNullException.ThrowIfNull(community);

    return new(
        community.Id,
        community.Name,
        community.Slug,
        metrics?.MemberCount ?? 0,
        metrics?.PostCount ?? 0,
        community.ArchivedAt is not null,
        community.Provenance,
        localization,
        community.StaffProvenance,
        ProfileImagePlacement: community.ProfileImagePlacement);
  }
}
