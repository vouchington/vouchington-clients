using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Notifications;

/// <summary>Copy for report, review, warning, appeal and ban notifications.</summary>
internal static class NotificationModerationText
{
  public static NotificationText ReportReviewed(NotificationRenderInput input) =>
      Fixed(UiMessageKey.NotificationsKindReportReviewedTitle, UiMessageKey.NotificationsKindReportReviewedBody);

  public static NotificationText CriticalModerationAlert(NotificationRenderInput input) =>
      NotificationText.TitleOnly(UiText.Localized(UiMessageKey.NotificationsKindCriticalModerationAlertTitle));

  public static NotificationText ReviewDisputeResolved(NotificationRenderInput input) =>
      PublicBody(
          UiMessageKey.NotificationsKindReviewDisputeResolvedTitle,
          input.PublicText(input.Notification.ReviewDisputeId));

  public static NotificationText ReviewActionedRemoved(NotificationRenderInput input) =>
      Fixed(
          UiMessageKey.NotificationsKindReviewActionedRemovedTitle,
          UiMessageKey.NotificationsKindReviewActionedRemovedBody);

  public static NotificationText ReviewActionedNote(NotificationRenderInput input) =>
      Fixed(
          UiMessageKey.NotificationsKindReviewActionedNoteTitle,
          UiMessageKey.NotificationsKindReviewActionedNoteBody);

  public static NotificationText UserWarning(NotificationRenderInput input)
  {
    var name = input.Community(input.Notification.CommunityId)?.Name;
    var title = string.IsNullOrWhiteSpace(name)
        ? UiText.Localized(UiMessageKey.NotificationsKindUserWarningTitle)
        : UiText.Localized(UiMessageKey.NotificationsKindUserWarningTitleWithCommunity, ("community", UiText.UserContent(name)));
    var body = input.PublicText(input.Notification.UserWarningId) is { Length: > 0 } text
        ? UiText.UserContent(text)
        : UiText.Localized(UiMessageKey.NotificationsKindUserWarningBody);
    return NotificationText.Of(title, body);
  }

  public static NotificationText ModerationAppealResolved(NotificationRenderInput input) =>
      PublicBody(
          UiMessageKey.NotificationsKindModerationAppealResolvedTitle,
          input.PublicText(input.Notification.ModerationAppealId));

  public static NotificationText CommunityBan(NotificationRenderInput input) =>
      NotificationText.Of(
          UiText.Localized(UiMessageKey.NotificationsKindCommunityBanTitle, ("community", input.CommunityName())),
          UiText.Localized(UiMessageKey.NotificationsKindCommunityBanBody));

  private static NotificationText Fixed(UiMessageKey title, UiMessageKey body) =>
      NotificationText.Of(UiText.Localized(title), UiText.Localized(body));

  private static NotificationText PublicBody(UiMessageKey title, string publicText) =>
      new(UiText.Localized(title), publicText.Length == 0 ? [] : [UiText.UserContent(publicText)]);
}
