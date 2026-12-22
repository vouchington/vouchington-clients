using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Api;

public static class RelationMutationErrors
{
  public static string Message(Exception error, BookmarkPredicate predicate, IUiLocalization localization)
  {
    ArgumentNullException.ThrowIfNull(error);
    ArgumentNullException.ThrowIfNull(localization);
    if (error is not VouchaApiException { IsRelationLimitReached: true }) return error.Message;
    return localization.Localize(predicate switch
    {
      BookmarkPredicate.Follow => UiMessageKey.SharedRelationLimitFollow,
      BookmarkPredicate.Subscribe => UiMessageKey.SharedRelationLimitSubscribe,
      _ => UiMessageKey.NativeDotnetCsharpActionFailed,
    });
  }
}
