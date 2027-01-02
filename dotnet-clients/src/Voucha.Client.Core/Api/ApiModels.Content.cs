using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

#pragma warning disable CA1054, CA1056, CA1720

public sealed record ExperienceReferralTopic(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("slug")] string? Slug,
    [property: JsonPropertyName("topic_type")] string TopicType,
    [property: JsonPropertyName("referral_program_id")] string? ReferralProgramId = null,
    [property: JsonPropertyName("referral_program_slug")] string? ReferralProgramSlug = null);

public sealed record Post(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("post_type")] string? PostType,
    [property: JsonPropertyName("title")] string? Title,
    [property: JsonPropertyName("markdown")] string? Markdown,
    [property: JsonPropertyName("created_by_id")] string? CreatedById,
    [property: JsonPropertyName("broadcast")] string? Broadcast = null,
    [property: JsonPropertyName("clearance_status")] string? ClearanceStatus = null,
    [property: JsonPropertyName("community_id")] string? CommunityId = null,
    [property: JsonPropertyName("created_at")] DateTimeOffset? CreatedAt = null,
    [property: JsonPropertyName("html")] string? Html = null,
    [property: JsonPropertyName("is_anonymous")] bool? IsAnonymous = null,
    [property: JsonPropertyName("parent_post_id")] string? ParentId = null,
    [property: JsonPropertyName("privacy")] string? Privacy = null,
    [property: JsonPropertyName("root_post_id")] string? RootId = null,
    [property: JsonPropertyName("slug")] string? Slug = null,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt = null,
    [property: JsonPropertyName("created_by")] User? CreatedBy = null,
    [property: JsonPropertyName("deleted_at")] DateTimeOffset? DeletedAt = null,
    [property: JsonPropertyName("deleted_by_id")] string? DeletedById = null,
    [property: JsonPropertyName("locked_at")] DateTimeOffset? LockedAt = null,
    [property: JsonPropertyName("locked_by_id")] string? LockedById = null,
    [property: JsonPropertyName("can_edit_content")] bool? CanEditContent = null,
    [property: JsonPropertyName("can_delete")] bool? CanDelete = null,
    [property: JsonPropertyName("can_lock")] bool? CanLock = null,
    [property: JsonPropertyName("__entity_type")] string? EntityType = null,
    [property: JsonPropertyName("ai_summary_markdown")] string? AiSummaryMarkdown = null,
    [property: JsonPropertyName("archived_at")] DateTimeOffset? ArchivedAt = null,
    [property: JsonPropertyName("archived_by_id")] string? ArchivedById = null,
    [property: JsonPropertyName("clearance_reason")] string? ClearanceReason = null,
    [property: JsonPropertyName("clearance_updated_at")] DateTimeOffset? ClearanceUpdatedAt = null,
    [property: JsonPropertyName("spam_detection_created_at")] DateTimeOffset? SpamDetectionCreatedAt = null,
    [property: JsonPropertyName("spam_detection_flagged")] bool? SpamDetectionFlagged = null,
    [property: JsonPropertyName("spam_detection_results")] object? SpamDetectionResults = null,
    [property: JsonPropertyName("spam_detection_score")] double? SpamDetectionScore = null,
    [property: JsonPropertyName("updated_by_id")] string? UpdatedById = null,
    [property: JsonPropertyName("url")] Uri? Url = null,
    [property: JsonPropertyName("url_id")] string? UrlId = null,
    [property: JsonPropertyName("user_id")] string? UserId = null,
    [property: JsonPropertyName("approved_at")] DateTimeOffset? ApprovedAt = null,
    [property: JsonPropertyName("in_review_at")] DateTimeOffset? InReviewAt = null,
    [property: JsonPropertyName("rejected_at")] DateTimeOffset? RejectedAt = null,
    [property: JsonPropertyName("post_explicit_categories")] IReadOnlyList<PostExplicitCategory>? PostExplicitCategories = null,
    [property: JsonPropertyName("post_hashtags")] IReadOnlyList<PostHashtag>? PostHashtags = null,
    [property: JsonPropertyName("declared_language")] string? DeclaredLanguage = null,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null,
    [property: JsonPropertyName("provenance")] PublicContentProvenance? Provenance = null,
    [property: JsonPropertyName("staff_provenance")] StaffContentProvenance? StaffProvenance = null,
    [property: JsonPropertyName("placeholder_state")] string? PlaceholderState = null)
{
  [JsonPropertyName("proof_verified")]
  public bool? ProofVerified { get; init; }

  [JsonPropertyName("removed_from_community")]
  public bool? RemovedFromCommunity { get; init; }

  [JsonPropertyName("review_topic_ratings")]
  public IReadOnlyList<ReviewRating>? ReviewTopicRatings { get; init; }

  [JsonPropertyName("comment_fold_reason")]
  public string? CommentFoldReason { get; init; }

  [JsonPropertyName("experience_referral_topics")]
  public IReadOnlyList<ExperienceReferralTopic>? ExperienceReferralTopics { get; init; }

  [JsonIgnore]
  public string? ExperienceReferralProgramId => PostType == "experience" && DeletedAt is null && PlaceholderState is null
      ? ExperienceReferralTopics?.Select(topic =>
          topic.TopicType == "referral_program" ? topic.Id : topic.ReferralProgramId)
          .FirstOrDefault(id => !string.IsNullOrWhiteSpace(id))
      : null;

  [JsonPropertyName("experience_template_key")]
  public string? ExperienceTemplateKey { get; init; }

  [JsonPropertyName("structured_data")]
  public ExperienceDetails? StructuredData { get; init; }

  [JsonPropertyName("images")]
  public IReadOnlyList<PostImagePlacement>? Images { get; init; }

  [JsonPropertyName("experience_series_preview")]
  public IReadOnlyList<ExperienceSeriesMember>? ExperienceSeriesPreview { get; init; }

  [JsonPropertyName("experience_series_neighbors")]
  public ExperienceSeriesNeighbors? ExperienceSeriesNeighbors { get; init; }

  [JsonPropertyName("can_add_experience_follow_up")]
  public bool? CanAddExperienceFollowUp { get; init; }

  [JsonPropertyName("can_follow_experience_series")]
  public bool? CanFollowExperienceSeries { get; init; }
}

public sealed record PublicContentProvenance(
    [property: JsonPropertyName("via")] string Via,
    [property: JsonPropertyName("app")] PublicProvenanceApp? App);

public sealed record PublicProvenanceApp(
    [property: JsonPropertyName("kind")] string Kind,
    [property: JsonPropertyName("key")] string? Key = null,
    [property: JsonPropertyName("hostname")] string? Hostname = null,
    [property: JsonPropertyName("client_id")] string? ClientId = null,
    [property: JsonPropertyName("client_name")] string? ClientName = null);

public sealed record PostExplicitCategory(
    [property: JsonPropertyName("type")] string Type,
    [property: JsonPropertyName("topic_id")] string? TopicId = null,
    [property: JsonPropertyName("topic_name")] string? TopicName = null,
    [property: JsonPropertyName("hashtag")] string? Hashtag = null);

public sealed record PostHashtag(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("key")] string Key,
    [property: JsonPropertyName("display_token")] string DisplayToken,
    [property: JsonPropertyName("topic_id")] string? TopicId);

public sealed record PostMetricCounts(
    [property: JsonPropertyName("descendants")] int Descendants,
    [property: JsonPropertyName("children")] int Children = 0);

public readonly record struct PostCountCaps(
    [property: JsonRequired, JsonPropertyName("descendants")] bool Descendants,
    [property: JsonRequired, JsonPropertyName("children")] bool Children);

public readonly record struct PostBookmarkCaps(
    [property: JsonRequired, JsonPropertyName("follow")] bool Follow,
    [property: JsonRequired, JsonPropertyName("save")] bool Save);

public sealed record PostMetrics(
    [property: JsonPropertyName("__entity_type")] string? EntityType = null,
    [property: JsonPropertyName("id")] string? Id = null,
    [property: JsonPropertyName("count")] PostMetricCounts Count = null!,
    [property: JsonPropertyName("updated_at")] DateTimeOffset? UpdatedAt = null,
    [property: JsonPropertyName("bookmarks")] IReadOnlyDictionary<string, int>? Bookmarks = null,
    [property: JsonRequired, JsonPropertyName("count_capped")] PostCountCaps CountCapped = default,
    [property: JsonRequired, JsonPropertyName("bookmarks_capped")] PostBookmarkCaps BookmarksCapped = default);

public sealed record PostsFeedResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<EntityReference> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo,
    [property: JsonPropertyName("posts")] IReadOnlyDictionary<string, Post> Posts,
    [property: JsonPropertyName("users")] IReadOnlyDictionary<string, User> Users,
    [property: JsonPropertyName("communities")] IReadOnlyDictionary<string, Community> Communities,
    [property: JsonPropertyName("post_elections")] IReadOnlyDictionary<string, PostElection>? PostElections = null,
    [property: JsonPropertyName("markdown_to_html")] IReadOnlyDictionary<string, string>? MarkdownToHtml = null,
    [property: JsonPropertyName("bookmarks")] IReadOnlyDictionary<string, BookmarkPredicates>? Bookmarks = null,
    [property: JsonPropertyName("election_votes")] IReadOnlyDictionary<string, ElectionVote>? ElectionVotes = null,
    [property: JsonPropertyName("posts_metrics")] IReadOnlyDictionary<string, PostMetrics>? PostsMetrics = null,
    [property: JsonPropertyName("post_link_embeds")] IReadOnlyDictionary<string, UrlEmbed>? PostLinkEmbeds = null,
    [property: JsonPropertyName("post_hacker_news_references")] IReadOnlyDictionary<string, HackerNewsReferences>? PostHackerNewsReferences = null,
    [property: JsonPropertyName("post_experience_facts")] IReadOnlyDictionary<string, PostExperienceFacts>? PostExperienceFacts = null);

public sealed record PostThreadResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<EntityReference> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo,
    [property: JsonPropertyName("posts")] IReadOnlyDictionary<string, Post> Posts,
    [property: JsonPropertyName("users")] IReadOnlyDictionary<string, User>? Users = null,
    [property: JsonPropertyName("communities")] IReadOnlyDictionary<string, Community>? Communities = null,
    [property: JsonPropertyName("posts_metrics")] IReadOnlyDictionary<string, PostMetrics>? PostsMetrics = null,
    [property: JsonPropertyName("post_elections")] IReadOnlyDictionary<string, PostElection>? PostElections = null,
    [property: JsonPropertyName("election_votes")] IReadOnlyDictionary<string, ElectionVote>? ElectionVotes = null,
    [property: JsonPropertyName("markdown_to_html")] IReadOnlyDictionary<string, string>? MarkdownToHtml = null,
    [property: JsonPropertyName("bookmarks")] IReadOnlyDictionary<string, IReadOnlyDictionary<string, bool>>? Bookmarks = null,
    [property: JsonPropertyName("post_link_embeds")] IReadOnlyDictionary<string, UrlEmbed>? PostLinkEmbeds = null);

public sealed record PostDetailAuthorAside(
    [property: JsonPropertyName("about_html")] string AboutHtml,
    [property: JsonPropertyName("is_following")] bool IsFollowing,
    [property: JsonPropertyName("profile_links")] IReadOnlyList<ProfileLink> ProfileLinks,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null);

public sealed record PostDetailResponse(
    [property: JsonPropertyName("author_aside")] PostDetailAuthorAside? AuthorAside,
    [property: JsonPropertyName("bookmarks")] IReadOnlyDictionary<string, IReadOnlyDictionary<string, bool>>? Bookmarks,
    [property: JsonPropertyName("election_vote")] ElectionVote? ElectionVote,
    [property: JsonPropertyName("html")] string? Html,
    [property: JsonPropertyName("post")] Post Post,
    [property: JsonPropertyName("post_election")] PostElection? PostElection,
    [property: JsonPropertyName("post_metrics")] PostMetrics? PostMetrics,
    [property: JsonPropertyName("link_embed")] UrlEmbed? LinkEmbed = null);

public sealed record UserFollowingResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<User> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo,
    [property: JsonPropertyName("muted")] IReadOnlyDictionary<string, bool>? Muted = null) : IPageOfUsers;

public sealed record MyIdentityResponse([property: JsonPropertyName("identity")] User Identity);

public sealed record MyProfile(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("markdown")] string? Markdown);

public sealed record MyProfileResponse([property: JsonPropertyName("profile")] MyProfile Profile);

#pragma warning restore CA1054, CA1056, CA1720
