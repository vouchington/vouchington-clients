using Voucha.Client.Core.Api;
using Voucha.Client.Core.Content;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Communities;

public sealed record CommunityApplicationRow(
    string Id, string UserId, string Status, string? Message, DateTimeOffset CreatedAt,
    int AnswerCount, UiText ApplicantText, IUiLocalization Localization)
{
  public string Applicant => Localization.Resolve(ApplicantText);
  public UiText StatusText => Status switch
  {
    "approved" => UiText.Localized(UiMessageKey.NativeDotnetModerationApproved),
    "rejected" => UiText.Localized(UiMessageKey.NativeDotnetModerationRejected),
    "pending" => UiText.Localized(UiMessageKey.NativeDotnetModerationPending),
    _ => UiText.ProtocolValue(Status),
  };
  public string StatusLabel => Localization.Resolve(StatusText);

  public static CommunityApplicationRow FromApplication(
      CommunityApplicationSummary application, IReadOnlyDictionary<string, PublicUser> users,
      IUiLocalization localization)
  {
    ArgumentNullException.ThrowIfNull(application);
    ArgumentNullException.ThrowIfNull(users);
    users.TryGetValue(application.UserId, out var user);
    var name = !string.IsNullOrWhiteSpace(user?.Name) ? user.Name : user?.Username;
    var text = !string.IsNullOrWhiteSpace(name) ? UiText.UserContent(name) :
        UiText.Localized(UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsDeletedUser);
    return new(application.Id, application.UserId, application.Status, application.MessagePreview,
        application.CreatedAt, application.AnswerCount, text, localization);
  }
}

public sealed record CommunityInviteRow(
    string Id,
    UiText RecipientText,
    string? ProfilePath,
    string Status,
    IUiLocalization Localization)
{
  public string Recipient => Localization.Resolve(RecipientText);

  public UiText StatusText => Status switch
  {
    "pending" => UiText.Localized(UiMessageKey.ExtractedCommunitiesInviteItemPending331551b0),
    "accepted" => UiText.Localized(UiMessageKey.ExtractedCommunitiesInviteItemAcceptedA00fb0c5),
    "declined" => UiText.Localized(UiMessageKey.ExtractedCommunitiesInviteItemDeclinedDce083a2),
    "revoked" => UiText.Localized(UiMessageKey.ExtractedCommunitiesInviteItemRevokedF6f738d0),
    _ => UiText.ProtocolValue(Status),
  };

  // `users` is the sideload of the page that delivered this invite.
  public static CommunityInviteRow FromInvite(
      CommunityInvite invite,
      IReadOnlyDictionary<string, PublicUser> users,
      IUiLocalization? localization = null)
  {
    ArgumentNullException.ThrowIfNull(invite);
    ArgumentNullException.ThrowIfNull(users);

    var recipient = CommunityInviteNames.Recipient(invite, users);
    var status = invite.RevokedAt is not null ? "revoked" :
        invite.AcceptedAt is not null ? "accepted" :
        invite.DeclinedAt is not null ? "declined" : "pending";
    return new(invite.Id, recipient.Text, recipient.ProfilePath, status, localization ?? UiLocalization.English);
  }
}

public sealed record CommunityModerationRow(
    string Id, string Target, string Status, string? Reason, AuthoredContentText? TargetContent = null,
    string? PostId = null, string? UserId = null, string? ReportId = null, bool HasBanEvasion = false,
    CommunityAutomodHold? AutomodHold = null, string? ReviewVersion = null, string? LinkDestination = null,
    bool AuthorSeesRejectionReason = false, string? TargetPath = null)
{
  public string? Excerpt => TargetContent?.Preview?.Text;
  public bool HasExcerpt => !string.IsNullOrWhiteSpace(Excerpt);
  public bool CanOpenExcerpt => HasExcerpt && TargetContent?.Preview?.Truncated == true && !string.IsNullOrWhiteSpace(TargetPath);
  public string Title => Target;
  public string Subtitle => Status;
  internal IUiLocalization? ReportLocalization { get; init; }
  public string? ReportedNote { get; init; }
  public bool HasReportedNote => !string.IsNullOrWhiteSpace(ReportedNote);
  internal UiText? StaffIdentities { get; init; }
  internal UiText? DetailText => StaffIdentities is not { } identities
      ? Reason is null ? null : UiText.UserContent(Reason)
      : string.IsNullOrWhiteSpace(Reason) ? identities :
          UiText.Joined(Environment.NewLine, [UiText.UserContent(Reason), identities]);
  public string? Detail => DetailText is { } detail && ReportLocalization is { } locale ? locale.Resolve(detail) : Reason;
  public string? AuthoredContent => TargetContent?.Text;
  public string? AuthoredContentFlowDirection => TargetContent is null
      ? null
      : AuthoredContentLanguage.Resolve(
          TargetContent.DeclaredLanguage,
          TargetContent.LinguaRsDetectedLanguage).Direction?.ToString();
  public bool HasAuthoredContent => !string.IsNullOrWhiteSpace(AuthoredContent);

  /// <summary>Who this row's warn action is for, or null when the row offers none.</summary>
  public WarningTarget? WarningTarget => ReportId is { } reportId
      ? Status == "pending" && !HasBanEvasion ? WarningTarget.Report(reportId) : null
      : UserId is { } userId ? WarningTarget.User(userId) : null;

  public static CommunityModerationRow FromQueueEntry(CommunityModerationQueueEntry entry)
  {
    ArgumentNullException.ThrowIfNull(entry);

    return new(entry.Id, entry.TargetLabel ?? string.Empty, entry.Status, entry.Reason, entry.TargetContent,
        entry.EntityType == "post" ? entry.EntityId : null,
        entry.TargetUserId, entry.QueueSource == "report" ? entry.Id : null,
        entry.CommunityBanEvasion is not null, entry.AutomodHold,
        string.IsNullOrEmpty(entry.ReviewVersion) ? null : entry.ReviewVersion,
        // The same entry carries both, so the address belongs to the version that is approved.
        string.IsNullOrWhiteSpace(entry.LinkUrl) ? null : entry.LinkUrl, entry.AuthorSeesRejectionReason);
  }
}

public sealed record CommunityRestrictionRow(string Id, string RestrictionType, string Status, string? Reason)
{
  private const string ExpiredStatus = "expired";

  public UiText StatusText => Status == ExpiredStatus
      ? UiText.Localized(UiMessageKey.NativeApiKeysExpired)
      : UiText.Verbatim(Status);

  /// <summary>A past restriction that nobody lifted ran out on its own.</summary>
  public static CommunityRestrictionRow FromRestriction(
      CommunityRestriction restriction,
      CommunityRestrictionStatus listStatus = CommunityRestrictionStatus.Active)
  {
    ArgumentNullException.ThrowIfNull(restriction);

    return new(
          restriction.Id,
          restriction.RestrictionType,
          restriction.LiftedAt is not null ? "lifted" :
              listStatus == CommunityRestrictionStatus.Past ? ExpiredStatus : "active",
          restriction.Reason);
  }
}

public sealed record CommunityBanRow(
    string Id, string UserId, DateTimeOffset? LiftedAt, DateTimeOffset? ExpiresAt, string? Reason,
    UiText UserText, IUiLocalization Localization, TimeProvider Clock)
{
  private const string ActiveStatus = "active";
  private const string LiftedStatus = "lifted";
  private const string ExpiredStatus = "expired";

  // Read from the clock each time: a ban can run out while its row is on screen.
  public string Status =>
      LiftedAt is not null ? LiftedStatus :
      ExpiresAt <= Clock.GetUtcNow() ? ExpiredStatus : ActiveStatus;

  // As on the web, only an active ban offers lift and lift-all.
  public bool CanLift => Status == ActiveStatus;

  public string UserLabel => Localization.Resolve(UserText);

  public UiText StatusText => UiText.Localized(Status switch
  {
    LiftedStatus => UiMessageKey.ModerationCommunityBansLifted,
    ExpiredStatus => UiMessageKey.ModerationCommunityBansExpired,
    _ => UiMessageKey.ModerationCommunityBansActive,
  });

  // The ban ID tells apart two bans whose accounts read the same.
  public string PickerLabel => $"{UserLabel} · {Id}";

  // Lift-all acts on the account, so its confirmation names the account ID.
  public string LiftAllAccountLabel => $"{UserLabel} · {UserId}";

  // `users` is the sideload of the page that delivered this ban.
  public static CommunityBanRow FromBan(
      CommunityBan ban,
      IReadOnlyDictionary<string, PublicUser> users,
      IUiLocalization localization,
      TimeProvider clock)
  {
    ArgumentNullException.ThrowIfNull(ban);
    ArgumentNullException.ThrowIfNull(users);
    var user = users.GetValueOrDefault(ban.UserId);
    return new(ban.Id, ban.UserId, ban.LiftedAt, ban.ExpiresAt, ban.Reason,
        AccountNames.Label(user?.DisplayAccount?.Name, user?.Username), localization, clock);
  }
}
