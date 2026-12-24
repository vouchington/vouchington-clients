using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

#pragma warning disable CA1054, CA1056

/// <summary>
/// The post a history entry is about. <c>title_state</c> says whether there is a title to show, not whether the post
/// is published.
/// </summary>
public sealed record ModlogPost(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("post_type")] string PostType,
    [property: JsonPropertyName("title_state")] string TitleState,
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("declared_language")] string? DeclaredLanguage = null,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null,
    [property: JsonPropertyName("can_open")] bool CanOpen = false,
    [property: JsonPropertyName("slug")] string? Slug = null,
    [property: JsonPropertyName("root_post_id")] string? RootPostId = null,
    [property: JsonPropertyName("root_post_type")] string? RootPostType = null,
    [property: JsonPropertyName("root_slug")] string? RootSlug = null,
    [property: JsonPropertyName("reinstate_source_key")] string? ReinstateSourceKey = null);

/// <summary>The rule behind an automod entry. A null wording means it is not recorded.</summary>
public sealed record ModlogAutomodRule(
    [property: JsonPropertyName("rule_text")] string? RuleText = null);

#pragma warning restore CA1054, CA1056
