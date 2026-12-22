using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

/// <summary>
/// What a rule's flag does. The server may add actions, so an unknown value is shown as it arrived and never sent back.
/// </summary>
public static class CommunityRuleActions
{
  public const string RecordOnly = "record_only";

  public static IReadOnlyList<string> Selectable { get; } = [RecordOnly, "review_queue", "unpublish"];

  public static bool IsSelectable(string? action) => action is not null && Selectable.Contains(action);

  public static UiText? Label(string? action) => action switch
  {
    null => null,
    RecordOnly => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormRecordOnlyC9184072),
    "review_queue" => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormSendToReviewQueue1c3a1b74),
    "unpublish" => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormUnpublish2db04a54),
    _ => UiText.ProtocolValue(action),
  };

  public static UiMessageKey? DescriptionKey(string? action) => action switch
  {
    RecordOnly => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormKeepThePostPublishedTheFlagAppears01b0cba0,
    "review_queue" => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormKeepThePostPublishedAndAddIt56f75b30,
    "unpublish" => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormRemoveThePostFromTheCommunityRight215c4ec5,
    _ => null,
  };
}
