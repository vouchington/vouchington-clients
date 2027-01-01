using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Notifications;

/// <summary>
/// Each body entry is a paragraph. A sender note is shown in full above the body.
/// </summary>
public sealed record NotificationText(UiText Title, IReadOnlyList<UiText> Body, NotificationSenderNote? SenderNote = null)
{
  public static NotificationText Generic { get; } =
      TitleOnly(UiText.Localized(UiMessageKey.NotificationsKindGenericTitle));

  public static NotificationText TitleOnly(UiText title) => new(title, []);

  public static NotificationText Of(UiText title, UiText body) => new(title, [body]);
}

public sealed record NotificationSenderNote(string SenderId, UiText Content);
