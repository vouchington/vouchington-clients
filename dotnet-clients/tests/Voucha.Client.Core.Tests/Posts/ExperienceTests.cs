using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ExperienceTests
{
  [Fact]
  public void SeriesMetadataPreservesExperienceAndLinkedReviewContent()
  {
    var member = new
    {
      id = "11111111-1111-4111-8111-111111111111",
      title = "First attempt",
      slug = (string?)null,
      declared_language = (string?)null,
      lingua_rs_detected_language = (string?)null,
    };
    var experience = JsonSerializer.Deserialize<Post>(JsonSerializer.Serialize(new
    {
      id = "p1",
      post_type = "experience",
      markdown = "Second attempt",
      experience_series_preview = new[] { member },
      experience_series_neighbors = new { previous = new[] { member }, next = Array.Empty<object>() },
    }), VouchaApiJson.Options);
    Assert.NotNull(experience);
    Assert.Equal("experience", experience.PostType);
    Assert.Equal("Second attempt", experience.Markdown);
    var review = JsonSerializer.Deserialize<Post>(JsonSerializer.Serialize(new
    {
      id = "r1",
      post_type = "review",
      title = "Review",
      review_linked_experiences = new[]
      {
        new { id = "p1", title = "Application", lingua_rs_detected_language = "en", series_preview = new[] { member } },
      },
    }), VouchaApiJson.Options);
    Assert.NotNull(review);
    Assert.Equal("review", review.PostType);
    Assert.Equal("Review", review.Title);
  }
}
