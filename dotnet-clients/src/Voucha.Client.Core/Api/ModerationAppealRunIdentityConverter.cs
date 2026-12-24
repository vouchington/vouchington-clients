namespace Voucha.Client.Core.Api;

internal sealed class ModerationAppealRunIdentityConverter : ModerationRunIdentityConverter<ModerationAppeal>
{
  private static readonly IReadOnlySet<string> StaffFields = new HashSet<string>(StringComparer.Ordinal)
  {
    "case_id", "appellant_user_id", "appeal_reason", "recommended_action",
    "ai_public_response", "ai_internal_response", "model", "ai_drafted_at", "ai_draft_run_id",
    "ai_draft_requested_run_id", "ai_draft_requested_run_status", "internal_notes", "drafted_at", "edited_at", "edited_by_id",
    "approved_by_id", "resolved_by_id", "latest_lifecycle_change_id", "staff_context",
  };

  protected override IReadOnlySet<string> ProtectedFields => StaffFields;

  protected override bool AllowsNullRequestedRun => true;

  protected override IReadOnlyList<string> RequiredStaffFields => ["appellant_user_id"];

  protected override ModerationAppeal MarkStaff(ModerationAppeal value) => value with { IsStaffDetail = true };

  protected override bool IsStaff(ModerationAppeal value) => value.IsStaffDetail;
}
