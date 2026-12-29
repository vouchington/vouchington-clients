using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Notifications;

public sealed partial class NotificationsViewModel
{
  private NotificationRow[] RowsFrom(NotificationsResponse response)
  {
    var rows = new List<NotificationRow>();
    foreach (var reference in response.Results)
    {
      if (reference.Id is not null &&
          response.Notifications.TryGetValue(reference.Id, out var notification) &&
          notification is not null)
      {
        rows.Add(RowFrom(notification, reference, response));
      }
    }

    return [.. rows];
  }

  private NotificationRow RowFrom(Notification notification, EntityReference reference, NotificationsResponse response)
  {
    var isRead = notification.ReadAt is not null ||
        reference.ReadAt is not null ||
        locallyReadIds.Contains(notification.Id);
    return new(
        notification.Id,
        NotificationRenderer.Render(notification, response, webBaseUrl),
        notification.CreatedAt,
        StructuredTargetPath(notification, response) ?? notification.TargetPath,
        notification.EntityType,
        isRead,
        localization,
        notification.Kind,
        notification.EventKey);
  }

  private static string? StructuredTargetPath(Notification notification, NotificationsResponse response)
  {
    if (notification.TargetEntity is { EntityType: "community" } target)
    {
      if (response.Communities is null || !response.Communities.TryGetValue(target.Id, out var community))
      {
        return "/my/notifications";
      }
      return notification.Kind == "community_application_received"
          ? $"/communities/{community.Slug}/applications"
          : $"/communities/{community.Slug}";
    }

    return notification.TargetIntent == "notifications_inbox" ? "/my/notifications" : null;
  }

  private static NotificationRow[] MarkRowsRead(
      IReadOnlyList<NotificationRow> source,
      IReadOnlyCollection<string> ids) =>
      source.Select(item => ids.Contains(item.Id) ? item with { IsRead = true } : item).ToArray();
}
