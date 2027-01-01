using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Content;

internal sealed record FeedShare(UiText Byline, UiText? Note, ReportableNote? ReportTarget)
{
  internal static FeedShare? From(EntityReference delivery, string? userId, string? username)
  {
    if (delivery.DeliveryType is not (null or "share") || string.IsNullOrWhiteSpace(userId) ||
        userId != delivery.SharedById || string.IsNullOrWhiteSpace(username)) return null;

    var note = delivery.DeliveryType == "share" ? delivery.Note : null;
    return new(
        UiText.Localized(UiMessageKey.NativeDotnetFeedSharedByUser, ("user", UiText.UserContent(username))),
        string.IsNullOrWhiteSpace(note) ? null : UiText.UserContent(note),
        ReportableNote.Create(delivery.Id, userId, note));
  }
}
