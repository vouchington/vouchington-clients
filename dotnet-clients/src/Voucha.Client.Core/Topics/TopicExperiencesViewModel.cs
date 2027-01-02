using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Pagination;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Topics;

/// <summary>A topic's Experience summary and paged list. The two load and fail on their own, as on the web.</summary>
public sealed partial class TopicExperiencesViewModel : ObservableObject, IDisposable, IUiLocaleChangeListener
{
  private const int PageSize = 25;

  private readonly VouchaApiClient client;
  private readonly IUiLocalization localization;
  private readonly IDisposable? localeSubscription;
  private readonly EmptyPageContinuation emptyPages = new();
  private readonly HashSet<string> requestedCursors = new(StringComparer.Ordinal);
  private string? topic;
  private string? topicId;
  public Action<string>? TopicResolved { get; set; }

  private void ReportTopic(string id)
  {
    var report = TopicResolved;
    TopicResolved = null;
    report?.Invoke(id);
  }
  private string? accountId;
  private bool accountBound;
  private string? endCursor;
  private int listRequest;
  private int summaryRequest;
  private TopicExperienceSummary? summary;
  private TopicExperienceReport[] reports = [];

  public TopicExperiencesViewModel(
      VouchaApiClient client,
      IUiLocalization? localization = null,
      IUiLocaleController? localeController = null)
  {
    this.client = client ?? throw new ArgumentNullException(nameof(client));
    this.localization = localization ?? UiLocalization.English;
    // The web applies no age filter until one is chosen.
    TimeRange = new(this.localization, defaultRange: PostTimeRanges.AllTime);
    localeSubscription = localeController?.SubscribeLocaleChanges(this);
  }

  public PostTimeRangeSelection TimeRange { get; }

  public void Dispose() => localeSubscription?.Dispose();

  public void OnUiLocaleChanged()
  {
    TimeRange.RefreshLabels();
    NotifySummaryChanged();
    NotifyListChanged();
  }

  /// <summary>Drops everything held for an earlier account, including its in-flight requests.</summary>
  public void UseAccount(string? id)
  {
    if (accountBound && !string.Equals(accountId, id, StringComparison.Ordinal))
    {
      topic = null;
      Reset();
    }
    accountBound = true;
    accountId = id;
  }

  /// <summary>Loads what is not loaded yet. Another topic drops everything held for the last one.</summary>
  public Task ShowAsync(string topicIdOrSlug, CancellationToken cancellationToken = default)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(topicIdOrSlug);
    if (!string.Equals(topic, topicIdOrSlug, StringComparison.Ordinal))
    {
      Reset();
      topic = topicIdOrSlug;
    }
    if (topicId is not null) ReportTopic(topicId);
    return Task.WhenAll(
        summary is null && !IsSummaryLoading ? ReloadSummaryAsync(cancellationToken) : Task.CompletedTask,
        HasLoadedList ? Task.CompletedTask : LoadMoreAsync(cancellationToken));
  }

  public Task SelectTimeRangeAsync(string value, CancellationToken cancellationToken = default)
  {
    if (!TimeRange.Select(value)) return Task.CompletedTask;
    ResetList();
    return LoadMoreAsync(cancellationToken);
  }

  public async Task ReloadSummaryAsync(CancellationToken cancellationToken = default)
  {
    if (topic is not { } requested) return;
    var request = ++summaryRequest;
    IsSummaryLoading = true;
    SummaryErrorText = null;
    NotifySummaryChanged();
    await ClientLoadAttempt.RunAsync(
        async () =>
        {
          var response = await client.FetchTopicExperienceSummaryAsync(requested, cancellationToken)
              .ConfigureAwait(true);
          if (request == summaryRequest) summary = response.ExperienceSummary;
        },
        () => { },
        message =>
        {
          if (request == summaryRequest) SummaryErrorText = UiText.UserContent(message);
        }).ConfigureAwait(true);
    if (request != summaryRequest) return;
    IsSummaryLoading = false;
    NotifySummaryChanged();
  }

  /// <summary>The next page, the first page again after it failed, or a failed page once more.</summary>
  public async Task LoadMoreAsync(CancellationToken cancellationToken = default)
  {
    if (topic is not { } requested || IsLoading || (HasLoadedList && !HasMore)) return;
    var request = ++listRequest;
    IsLoading = true;
    ErrorText = null;
    emptyPages.Restart();
    NotifyListChanged();
    await ClientLoadAttempt.RunAsync(
        () => LoadPagesAsync(request, requested, cancellationToken),
        () => { },
        message =>
        {
          if (request == listRequest) ErrorText = UiText.UserContent(message);
        }).ConfigureAwait(true);
    if (request != listRequest) return;
    IsLoading = false;
    NotifyListChanged();
  }

  private async Task LoadPagesAsync(int request, string requested, CancellationToken cancellationToken)
  {
    var id = topicId ?? (await client.FetchTopicAsync(requested, cancellationToken).ConfigureAwait(true)).Topic.Id;
    if (request != listRequest) return;
    topicId = id;
    ReportTopic(id);
    do
    {
      var after = endCursor;
      var response = await client.FetchPostsAsync(
          new FetchPostsRequest(
              Query: query, PostTypes: "experience", ExperienceTopic: id, Sort: Hot ? "hot" : "new",
              After: after, Limit: PageSize,
              TimeRange: TimeRange.RequestValue),
          cancellationToken).ConfigureAwait(true);
      if (request != listRequest) return;
      var previous = reports.Length;
      Apply(response, after);
      emptyPages.Record(reports.Length > previous);
    }
    while (emptyPages.ShouldContinue(HasMore));
  }

  private void Apply(PostsFeedResponse response, string? after)
  {
    var page = response.Results
        .Select(result => response.Posts.GetValueOrDefault(result.EntityId ?? result.Id ?? string.Empty))
        .OfType<Post>()
        .Where(post => post.PostType == "experience" && response.Bookmarks?.GetValueOrDefault(post.Id)?.Hide != true)
        .Select(post => new TopicExperienceReport(post, response.PostExperienceFacts?.GetValueOrDefault(post.Id)));
    reports = reports.Concat(page).DistinctBy(report => report.Post.Id, StringComparer.Ordinal).ToArray();
    if (after is not null) requestedCursors.Add(after);
    endCursor = response.PageInfo.EndCursor;
    // A missing or already requested cursor cannot advance, so the list ends there.
    HasMore = response.PageInfo.HasNextPage && !string.IsNullOrEmpty(endCursor) &&
        !requestedCursors.Contains(endCursor);
    HasLoadedList = true;
    NotifyListChanged();
  }

  private void Reset()
  {
    ResetFilters();
    topicId = null;
    summary = null;
    summaryRequest++;
    IsSummaryLoading = false;
    SummaryErrorText = null;
    NotifySummaryChanged();
    ResetList();
  }

  private void ResetList()
  {
    listRequest++;
    reports = [];
    requestedCursors.Clear();
    endCursor = null;
    HasMore = false;
    HasLoadedList = false;
    IsLoading = false;
    ErrorText = null;
    NotifyListChanged();
  }
}
