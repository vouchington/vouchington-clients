using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ReviewRating(
    [property: JsonPropertyName("topic_id")] string TopicId,
    [property: JsonPropertyName("rating")] int Rating,
    [property: JsonPropertyName("order_index")] int OrderIndex,
    [property: JsonPropertyName("topic")] Topic Topic,
    [property: JsonPropertyName("category_slug")] string? CategorySlug,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt);

public sealed record ReplaceReviewRatingsBody(
    [property: JsonPropertyName("expected_ratings")] IReadOnlyList<AddPostRatingBody> ExpectedRatings,
    [property: JsonPropertyName("ratings")] IReadOnlyList<AddPostRatingBody> Ratings);

public static partial class VouchaApiEndpoints
{
  public static ApiRequest ReplaceReviewRatings(string postId, ReplaceReviewRatingsBody body) =>
      new(HttpMethod.Put, $"/api/v1/posts/{Path(postId)}/ratings") { Body = body };
}

public sealed partial class VouchaApiClient
{
  public Task ReplaceReviewRatingsAsync(string postId, ReplaceReviewRatingsBody body, CancellationToken token = default) =>
      SendAsync(VouchaApiEndpoints.ReplaceReviewRatings(postId, body), token);
}
