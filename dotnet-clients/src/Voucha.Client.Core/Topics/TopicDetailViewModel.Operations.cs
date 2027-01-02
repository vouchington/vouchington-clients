using Voucha.Client.Core.Analytics;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Support;
using Voucha.Client.Core.Voting;

namespace Voucha.Client.Core.Topics;

public sealed partial class TopicDetailViewModel
{
  public Task LoadAsync(string topicIdOrSlug, CancellationToken cancellationToken = default) =>
      LoadAsync(topicIdOrSlug, followSource: true, isSourceDetail: false, cancellationToken);

  public Task LoadAsync(
      string topicIdOrSlug,
      bool followSource,
      CancellationToken cancellationToken = default) =>
      LoadAsync(topicIdOrSlug, followSource, isSourceDetail: false, cancellationToken);

  public async Task LoadAsync(
      string topicIdOrSlug,
      bool followSource,
      bool isSourceDetail,
      CancellationToken cancellationToken = default)
  {
    Parents.Reset();
    Children.Reset();
    if (activeTopicIdOrSlug != topicIdOrSlug)
    {
      activeTopicIdOrSlug = topicIdOrSlug;
      recordedRssFeedId = null;
      Followers.Reset();
    }
    var visit = followSource ? productSignals?.PrepareEntityVisit(EntityPage.Topic) : null;
    var activation = activationVersion;
    var load = ++loadVersion;
    SetSourceDetailMode(isSourceDetail);
    SourceProvenance = null;
    SourceStaffProvenance = null;
    ResetRelationPreviews();
    State = LoadState.Loading;
    ErrorMessage = null;
    try
    {
      var response = await topicsService.FetchTopicAsync(topicIdOrSlug, cancellationToken).ConfigureAwait(true);
      if (!IsCurrentLoad(activation, load, cancellationToken)) return;
      ApplyTopicResponse(response);
      if (visit is not null && recordedTopicId != response.Topic.Id)
      {
        recordedTopicId = response.Topic.Id;
        visit(response.Topic.Id);
      }
      SetSourceDetailMode(isSourceDetail && response.Topic.TopicType == "rss_feed");
      if (followSource && response.Topic.TopicType == "rss_feed")
      {
        await LoadSourceAsync(response.Topic.Id, activation, load, cancellationToken).ConfigureAwait(true);
        if (!IsCurrentLoad(activation, load, cancellationToken)) return;
        RecordRssFeedViewOnce();
      }
      if (!isSourceDetail)
      {
        Parents.Begin(topicIdOrSlug, response);
        Children.Begin(topicIdOrSlug, response);
      }
      State = LoadState.Loaded;
    }
    catch (Exception ex) when (ex is OperationCanceledException or VouchaApiException or HttpRequestException)
    {
      if (activation != activationVersion || load != loadVersion) return;
      State = ex is OperationCanceledException ? LoadState.Idle : LoadState.Error;
      ErrorMessage = ex is OperationCanceledException ? null : ex.Message;
      SetSourceDetailMode(false);
      SourceProvenance = null;
      SourceStaffProvenance = null;
      Topic = null;
    }
  }

  /// <summary>Loads the viewer's follower preview for the loaded topic; a null viewer is signed out.</summary>
  public Task LoadFollowersAsync(string? viewerId, CancellationToken cancellationToken = default) =>
      Followers.LoadAsync(Topic?.Id, viewerId, cancellationToken);

  public async Task ToggleTopicFollowAsync(CancellationToken cancellationToken = default)
  {
    if (Topic is null) return;
    try
    {
      ErrorMessage = null;
      if (IsFollowingTopic)
      {
        await topicsService.UnfollowTopicAsync(Topic.Id, cancellationToken).ConfigureAwait(true);
        IsFollowingTopic = false;
        return;
      }
      await topicsService.FollowTopicAsync(Topic.Id, cancellationToken).ConfigureAwait(true);
      IsFollowingTopic = true;
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      ErrorMessage = RelationMutationErrors.Message(ex, BookmarkPredicate.Follow, localization);
    }
  }

  public async Task ToggleSourceFollowAsync(CancellationToken cancellationToken = default)
  {
    if (!CanFollowSource || SourceRssFeedId is null) return;
    try
    {
      ErrorMessage = null;
      if (IsFollowingSource)
      {
        await topicsService.UnfollowSourceAsync(SourceRssFeedId, cancellationToken).ConfigureAwait(true);
        IsFollowingSource = false;
        return;
      }
      await topicsService.FollowSourceAsync(SourceRssFeedId, cancellationToken).ConfigureAwait(true);
      IsFollowingSource = true;
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      ErrorMessage = RelationMutationErrors.Message(ex, BookmarkPredicate.Follow, localization);
    }
  }

  public async Task VoteTopicAsync(ElectionVoteChoice? choice, CancellationToken cancellationToken = default)
  {
    if (Topic is null) return;
    var previousVote = (VoteScoreNet, VoteCountUp, VoteCountDown, CurrentVoteChoice);
    try
    {
      ErrorMessage = null;
      ApplyVote(VoteCalculator.Apply(CurrentVoteChoice, VoteScoreNet, VoteCountUp, VoteCountDown, choice));
      await EmailVerificationGate.RunAsync(
          () => choice is { } selected ? topicsService.VoteTopicAsync(Topic.Id, selected, cancellationToken) : topicsService.ClearTopicVoteAsync(Topic.Id, cancellationToken),
          ex =>
          {
            ApplyVote(previousVote);
            ErrorMessage = ex.Message;
          }).ConfigureAwait(true);
    }
    catch (OperationCanceledException)
    {
      ApplyVote(previousVote);
      throw;
    }
    catch (Exception ex) when (ex is not OperationCanceledException)
    {
      ApplyVote(previousVote);
      ErrorMessage = ex.Message;
    }
  }

  private void ApplyTopicResponse(TopicResponse response)
  {
    Topic = response.Topic;
    topicMetrics = response.TopicMetrics;
    countsAreMinimum = response.CountsAreMinimum == true;
    NotifyCategoryCountsChanged();
    TopicElection = response.TopicElection;
    ElectionVote = response.ElectionVote;
    IsFollowingTopic = BookmarkSidecar.IsActive(response.Bookmarks, response.Topic.Id, BookmarkPredicate.Follow);
    IsMutedTopic = BookmarkSidecar.IsActive(response.Bookmarks, response.Topic.Id, BookmarkPredicate.Mute);
    ApplyVote((response.TopicElection?.VotesScoreNet, response.TopicElection?.VotesCountUp, response.TopicElection?.VotesCountDown, response.ElectionVote?.Choice));
  }

  private void ApplyVote((double? Net, int? Up, int? Down, ElectionVoteChoice? Current) vote)
  {
    VoteScoreNet = vote.Net;
    VoteCountUp = vote.Up;
    VoteCountDown = vote.Down;
    CurrentVoteChoice = vote.Current;
  }

  private async Task LoadSourceAsync(string topicId, int activation, int load, CancellationToken cancellationToken)
  {
    var feeds = await topicsService.FetchRssFeedsForTopicAsync(topicId, cancellationToken: cancellationToken).ConfigureAwait(true);
    if (!IsCurrentLoad(activation, load, cancellationToken)) return;
    var feed = feeds.Results.Count > 0 ? feeds.Results[0] : null;
    SourceRssFeedId = feed?.Id;
    SourceProvenance = feed?.Provenance;
    SourceStaffProvenance = feed?.StaffProvenance;
    IsFollowingSource = feed is not null &&
        BookmarkSidecar.IsActive(feeds.Bookmarks, feed.Id, BookmarkPredicate.Follow);
    IsMutedSource = feed is not null &&
        BookmarkSidecar.IsActive(feeds.Bookmarks, feed.Id, BookmarkPredicate.Mute);
  }
}
