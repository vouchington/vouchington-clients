using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed partial class CommunityDetailViewModel
{
  private IEnumerable<CommunitySummaryRow> ModlogRows(ModlogResponse response) =>
      response.Results
          .Select(reference => reference.Id)
          .Where(id => id is not null && response.ModeratorActions.ContainsKey(id))
          .Select(id => ModlogSummary(response.ModeratorActions[id!], response));

  // The sideloads are those of the page that delivered this action.
  private CommunitySummaryRow ModlogSummary(ModeratorActionView action, ModlogResponse response)
  {
    var users = response.Users;
    UiText Name(string userId)
    {
      var user = users?.GetValueOrDefault(userId);
      return AccountNames.Label(user?.Username, user?.Name, user?.DisplayAccount?.Name);
    }

    return Summary(
        action.Id,
        UiText.Verbatim(action.ActionType),
        action.ActorUserId is { } actorId
            ? Name(actorId)
            : UiText.Localized(UiMessageKey.NativeDotnetCsharpCommunitiesModeratorAction),
        action.TargetUserId is { } targetId
            ? Name(targetId)
            : UiText.Verbatim(action.PostId ?? action.ReportId ?? action.CommunityApplicationId ?? action.Id))
        with
    { Modlog = CommunityModlogDetails.From(action, response) };
  }
}
