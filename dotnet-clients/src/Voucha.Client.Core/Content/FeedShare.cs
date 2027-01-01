using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Content;

internal sealed record FeedShare(UiText Byline, UiText? Note)
{
  internal static FeedShare? From(EntityReference delivery, string? userId, string? username)
  {
    if (delivery.DeliveryType is not (null or "share") || string.IsNullOrWhiteSpace(userId) ||
        userId != delivery.SharedById || string.IsNullOrWhiteSpace(username)) return null;

    return new(
        UiText.Localized(UiMessageKey.NativeDotnetFeedSharedByUser, ("user", UiText.UserContent(username))),
        delivery.DeliveryType == "share" && !string.IsNullOrWhiteSpace(delivery.Note)
            ? UiText.UserContent(delivery.Note) : null);
  }
}
