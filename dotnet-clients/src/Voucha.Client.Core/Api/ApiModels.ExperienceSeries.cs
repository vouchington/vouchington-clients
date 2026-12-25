using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>One readable post in an experience series. The server sends no author.</summary>
public sealed record ExperienceSeriesMember(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("slug")] string? Slug = null,
    [property: JsonPropertyName("declared_language")] string? DeclaredLanguage = null,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null)
{
  // By ID, not slug: the post screen matches the root post against the string it was opened with.
  [JsonIgnore]
  public string Path => $"/experience/{Id}";
}

public sealed record ExperienceSeriesNeighbors(
    [property: JsonPropertyName("previous")] IReadOnlyList<ExperienceSeriesMember> Previous,
    [property: JsonPropertyName("next")] IReadOnlyList<ExperienceSeriesMember> Next)
{
  // By content: a reload of the same post, such as after a vote, must not rebuild the series controls.
  public bool Equals(ExperienceSeriesNeighbors? other) =>
      other is not null && Previous.SequenceEqual(other.Previous) && Next.SequenceEqual(other.Next);

  public override int GetHashCode() => HashCode.Combine(Previous.Count, Next.Count);
}

/// <summary>Sent only to the author or an administrator. A follow-up must keep it.</summary>
public sealed record ExperienceSubject(
    [property: JsonPropertyName("individual_id")] string IndividualId);

/// <summary>A series the viewer follows or subscribes to. <c>Title</c> is null when no entry is readable.</summary>
public sealed record ExperienceSeriesRelationship(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string? Title = null,
    [property: JsonPropertyName("declared_language")] string? DeclaredLanguage = null,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null,
    [property: JsonPropertyName("followed_at")] DateTimeOffset? FollowedAt = null,
    [property: JsonPropertyName("subscribed_at")] DateTimeOffset? SubscribedAt = null);

public sealed record ExperienceSeriesRelationshipsResponse(
    [property: JsonPropertyName("results")] IReadOnlyList<ExperienceSeriesRelationship> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

/// <summary>What a new experience must send to join an earlier one's series.</summary>
public sealed record ExperienceFollowUp(string PostId, string TemplateKey, string SubjectIndividualId, bool IsAnonymous)
{
  // The templates the composer can create. A follow-up to any other would post the wrong one.
  private static readonly string[] CreatableTemplates = ["credit_card", "bank_account"];

  public static bool IsOffered(Post post) =>
      post is { CanAddExperienceFollowUp: true, ExperienceTemplateKey: { } key } &&
      CreatableTemplates.Contains(key, StringComparer.Ordinal);

  public static ExperienceFollowUp? From(PostResponse response)
  {
    ArgumentNullException.ThrowIfNull(response);
    var post = response.Post;
    return IsOffered(post) && response.ExperienceSubject is { } subject
        ? new(post.Id, post.ExperienceTemplateKey!, subject.IndividualId, post.IsAnonymous == true)
        : null;
  }
}
