using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>Server-configured content caps from <c>GET /api/v1/content-limits</c>.</summary>
public sealed record ContentLimitsResponse(
    [property: JsonPropertyName("post_images_max")] int PostImagesMax,
    [property: JsonPropertyName("copyright_claimant_targets_max")] int CopyrightClaimantTargetsMax,
    [property: JsonPropertyName("follower_distribution_recipients_max")] int FollowerDistributionRecipientsMax,
    [property: JsonPropertyName("review_experience_links_max_items")] int? ReviewExperienceLinksMaxItems = null,
    [property: JsonPropertyName("post_markdown_max_length")] int? PostMarkdownMaxLength = null,
    [property: JsonPropertyName("follower_distribution_note_max")] int? FollowerDistributionNoteMax = null,
    ReaderLimits? Reader = null);

public sealed record ReaderLimits(
    [property: JsonPropertyName("empty_page_limit")] int? EmptyPageLimit,
    [property: JsonPropertyName("compact_page_size")] int? CompactPageSize,
    [property: JsonPropertyName("inline_page_size")] int? InlinePageSize,
    [property: JsonPropertyName("read_batch_size")] int? ReadBatchSize,
    [property: JsonPropertyName("read_delay_ms")] int? ReadDelayMs,
    [property: JsonPropertyName("scroll_window_ms")] int? ScrollWindowMs,
    [property: JsonPropertyName("max_jump_percent")] int? MaxJumpPercent);
