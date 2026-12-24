namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  // Audit columns the producer sends with each moderator action; history does not show them.
  private static string[] UnreadModlogActionPaths() =>
  [
    .. Enumerable.Range(9870, 6).SelectMany(suffix => new[]
    {
      "admin_import_batch_id", "agent_moderation_id", "backfill_key", "hostname_crawler_configuration_id",
      "moderation_appeal_id", "moderation_transparency_community_id", "oauth_client_id", "operation_request_action_id",
      "queue_name", "report_abuse_penalty_id", "report_integrity_flag_id", "rss_category_text", "scheduled_job_key",
      "topic_claim_id", "topic_id", "user_moderator_note_id",
    }.Select(field => $"moderator_actions.70000000-0000-7000-8000-00000000{suffix}.{field}")),
  ];
}
