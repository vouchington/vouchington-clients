using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.ModerationIntegrity;

public sealed record IntegrityPenaltyRow(
    string Id,
    string UserId,
    string Reason,
    string? SourceFlagId,
    string? CreatedById,
    DateTimeOffset CreatedAt,
    DateTimeOffset? RevokedAt,
    string? RevokedById,
    UiText UserLabel = default,
    UiText CreatorLabel = default,
    UiText RevokerLabel = default,
    string? SourceFlagType = null,
    DateTimeOffset? ReviewDueAt = null,
    DateTimeOffset? ReviewedAt = null);

internal static class IntegrityPenaltyPresentation
{
  public static IntegrityPenaltyRow Report(ReportAbusePenalty penalty) => new(
      penalty.Id,
      penalty.UserId,
      penalty.Reason ?? string.Empty,
      penalty.SourceFlagId,
      penalty.CreatedById,
      penalty.CreatedAt ?? default,
      penalty.RevokedAt,
      penalty.RevokedById,
      Person(penalty.UserDisplayName, penalty.UserUsername, penalty.UserIsDeleted),
      Person(penalty.CreatorDisplayName, penalty.CreatorUsername, penalty.CreatorIsDeleted),
      Person(penalty.RevokerDisplayName, penalty.RevokerUsername, penalty.RevokerIsDeleted),
      penalty.SourceFlagType,
      penalty.ReviewDueAt,
      penalty.ReviewedAt);

  private static UiText Person(string? displayName, string? username, bool? isDeleted) =>
      isDeleted == true ? UiText.Localized(UiMessageKey.SharedUserDeletedUser) :
      !string.IsNullOrWhiteSpace(displayName) ? UiText.UserContent(displayName.Trim()) :
      !string.IsNullOrWhiteSpace(username) ? UiText.UserContent(username.Trim()) :
      UiText.Localized(isDeleted == false
          ? UiMessageKey.SharedUserUnnamedUser
          : UiMessageKey.NativeDotnetModerationRebasedTargetUnavailable);
}
