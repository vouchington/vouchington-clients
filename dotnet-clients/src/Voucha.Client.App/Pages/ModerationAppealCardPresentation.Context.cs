using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal static partial class ModerationAppealCardPresentation
{
  private static void AddTargetContext(
      List<string> lines,
      ModerationAppealTargetContext? context)
  {
    switch (context)
    {
      case ModerationAppealWarningContext warning:
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsDecisionContext,
            "value", warning.PublicMessage);
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsCommunityContext,
            "value", warning.Community?.Name);
        break;
      case ModerationAppealCommunityBanContext ban:
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsDecisionContext,
            "value", ban.Reason);
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsCommunityContext,
            "value", ban.Community.Name);
        break;
      case ModerationAppealPostRemovalContext removal:
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsDecisionContext,
            "value", removal.PublicReason);
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsCommunityContext,
            "value", removal.Community?.Name);
        break;
      case ModerationAppealSuspensionContext suspension:
        AddValue(lines, UiMessageKey.NativeSwiftModerationAppealsDecisionContext,
            "value", suspension.Reason);
        break;
    }
  }

  private static void AddValue(
      List<string> lines,
      UiMessageKey key,
      string parameter,
      string? value)
  {
    if (string.IsNullOrWhiteSpace(value)) return;
    lines.Add(UiCopy.Format(key, (parameter, UiText.UserContent(value))));
  }

  /// <summary>The server sends no appellant for an appeal about an anonymous post.</summary>
  public static string AppellantLabel(ModerationActorSummary? appellant) =>
      appellant is null
          ? UiCopy.Localize(UiMessageKey.NativeSwiftModerationReportsReviewQueueAnonymous)
          : ActorLabel(appellant);

  private static string ActorLabel(ModerationActorSummary actor) =>
      UiCopy.Resolve(AccountNames.Label(actor.VerifiedDisplayName, actor.Username));
}
