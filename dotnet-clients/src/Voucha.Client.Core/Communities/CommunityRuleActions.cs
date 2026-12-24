using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Communities;

/// <summary>
/// What a rule's flag does. The server may add actions, so an unknown value is shown as it arrived and never sent back.
/// </summary>
public static class CommunityRuleActions
{
  public const string RecordOnly = "record_only";

  /// <summary>Approves a post that waits for approval. It has no effect on a published post.</summary>
  public const string Approve = "approve";

  public static IReadOnlyList<string> Selectable { get; } = [RecordOnly, Approve, "hold", "unpublish"];

  public static bool IsSelectable(string? action) => action is not null && Selectable.Contains(action);

  public static UiText? Label(string? action) => action switch
  {
    null => null,
    RecordOnly => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormRecordOnlyC9184072),
    Approve => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormApprove6a1d9f04),
    "hold" => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormHold8b0f2c41),
    "unpublish" => UiText.Localized(UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormUnpublish2db04a54),
    _ => UiText.ProtocolValue(action),
  };

  public static UiMessageKey? DescriptionKey(string? action) => action switch
  {
    RecordOnly => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormKeepThePostPublishedTheFlagAppears01b0cba0,
    Approve => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormApproveApostThatIsWaitingForB83c5e17,
    "hold" => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormHideThePostUntilAmoderatorApproves4d7a9e12,
    "unpublish" => UiMessageKey.ExtractedCommunitiesCommunityAutomodActionFormRemoveThePostFromTheCommunityRight215c4ec5,
    _ => null,
  };
}
