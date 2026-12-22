using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Topics;

/// <summary>People the viewer follows who follow one topic. Private to that viewer.</summary>
public sealed partial class TopicFollowersViewModel : ObservableObject
{
  /// <summary>The most people shown once continuation pages are merged, matching web.</summary>
  public const int PreviewSize = 5;

  private readonly ITopicsService service;
  private readonly IUiLocalization localization;
  private (string TopicId, string ViewerId)? key;
  private int generation;
  private string? nextCursor;
  private int total;
  private bool totalIsExact = true;

  public TopicFollowersViewModel(ITopicsService service, IUiLocalization localization)
  {
    this.service = service;
    this.localization = localization;
  }

  public IReadOnlyList<TopicFollowerRow> Users { get; private set; } = [];

  /// <summary>The first page's vote groups; continuations send empty ones and never replace them.</summary>
  public FollowContextUsers? PositiveByFollowing { get; private set; }

  public FollowContextUsers? NegativeByFollowing { get; private set; }

  public bool HasPage { get; private set; }

  public bool IsLoading { get; private set; }

  public bool HasFailed { get; private set; }

  public Task LoadAsync(string? topicId, string? viewerId, CancellationToken cancellationToken = default)
  {
    Reset();
    if (topicId is null || viewerId is null) return Task.CompletedTask;
    key = (topicId, viewerId);
    return RequestAsync(cancellationToken);
  }

  /// <summary>Continues from the stored cursor, or retries whichever page failed.</summary>
  public Task ContinueAsync(CancellationToken cancellationToken = default) => RequestAsync(cancellationToken);

  /// <summary>Forgets the topic and viewer, so an answer still in flight is dropped.</summary>
  public void Reset()
  {
    generation++;
    key = null;
    nextCursor = null;
    total = 0;
    totalIsExact = true;
    Users = [];
    PositiveByFollowing = null;
    NegativeByFollowing = null;
    HasPage = false;
    IsLoading = false;
    HasFailed = false;
    NotifyChanged();
  }

  [SuppressMessage(
      "Design",
      "CA1031:Do not catch general exception types",
      Justification = "A failed preview is shown in the section and must not fail the topic page.")]
  private async Task RequestAsync(CancellationToken cancellationToken)
  {
    if (key is not { } current || IsLoading || (HasPage && !CanKeepLooking)) return;
    var request = ++generation;
    IsLoading = true;
    NotifyChanged();
    try
    {
      var response = await service
          .FetchTopicFollowContextAsync(current.TopicId, HasPage ? nextCursor : null, cancellationToken)
          .ConfigureAwait(true);
      if (request != generation) return;
      Apply(response);
      HasFailed = false;
    }
    catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
    {
      // The page went away; the same request can be made again.
    }
    catch (Exception)
    {
      if (request == generation) HasFailed = true;
    }
    finally
    {
      if (request == generation)
      {
        IsLoading = false;
        NotifyChanged();
      }
    }
  }

  private void Apply(TopicFollowContextResponse response)
  {
    var page = response.FollowingTopicFollowers;
    nextCursor = page.NextCursor;
    var rows = Users.ToList();
    foreach (var row in page.Users.Select(TopicFollowerRow.From))
    {
      var index = rows.FindIndex(existing => existing.Id == row.Id);
      if (index < 0) rows.Add(row);
      else rows[index] = row;
    }
    if (!HasPage)
    {
      HasPage = true;
      PositiveByFollowing = response.PositiveByFollowing;
      NegativeByFollowing = response.NegativeByFollowing;
      total = page.Total;
      totalIsExact = page.TotalIsExact;
      Users = rows;
      return;
    }
    // Suffix totals are never summed; the largest observation is still a lower bound.
    total = Math.Max(Math.Max(total, page.Total), rows.Count);
    Users = rows.Take(PreviewSize).ToList();
  }
}
