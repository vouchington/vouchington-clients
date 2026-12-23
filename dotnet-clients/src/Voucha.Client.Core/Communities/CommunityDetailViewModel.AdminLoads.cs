using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private async Task LoadSavedRepliesCoreAsync(CancellationToken cancellationToken)
  {
    var response = await service.FetchSavedRepliesAsync(communityIdOrSlug, cancellationToken).ConfigureAwait(true);
    modmailThreadSurfaceId = null;
    communityListEndCursor = response.PageInfo.EndCursor;
    Moderation = response.Results
        .Select(reply => Summary(
            reply.Id,
            UiText.Verbatim(reply.Title),
            UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesSavedReply),
            UiText.Verbatim(reply.Body)))
        .ToArray();
    OnPropertyChanged(nameof(Moderation));
    OnPropertyChanged(nameof(CanLoadMoreCommunityList));
  }

  private async Task LoadAutomodRecentActionsCoreAsync(
      string? after,
      int? limit,
      string? window,
      string? source,
      CancellationToken cancellationToken)
  {
    var response = await service.FetchAutomodRecentActionsAsync(
        communityIdOrSlug,
        after,
        limit,
        window,
        source,
        cancellationToken).ConfigureAwait(true);
    Moderation = response.AutomodActions
        .Select(action =>
        {
          var authoredTitle = string.IsNullOrWhiteSpace(action.AuthoredTitle)
              ? null
              : action.AuthoredTitle;
          return Summary(
              action.SourceKey,
              UiText.Verbatim(authoredTitle ?? action.Title),
              action.CurrentState == HeldState
                  ? UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodReviewActionWaitingForApproval9e3b7c25)
                  : UiText.ProtocolValue(action.CurrentState),
              Verbatim(action.PostType),
              titleDeclaredLanguage: authoredTitle is null ? null : action.DeclaredLanguage,
              titleDetectedLanguage: authoredTitle is null ? null : action.LinguaRsDetectedLanguage) with
          {
            RuleActionText = CommunityRuleActions.Label(action.AutomodAction),
            HeldAutomodSourceKey = action.CurrentState == HeldState && action.FeedbackLabel is null
                ? action.SourceKey
                : null,
          };
        })
        .ToArray();
    OnPropertyChanged(nameof(Moderation));
  }
}
