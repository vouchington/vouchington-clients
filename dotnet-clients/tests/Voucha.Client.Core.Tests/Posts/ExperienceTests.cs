using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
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
    var review = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.review-linked-experiences"), VouchaApiJson.Options);
    Assert.NotNull(review);
    Assert.Equal("review", review.Post.PostType);
    Assert.Equal("My card review", review.Post.Title);
    Assert.Equal(["Applied", ""], review.ReviewLinkedExperiences!.Select(link => link.Title));
    Assert.All(review.ReviewLinkedExperiences!, link => Assert.Equal(3, link.SeriesPreview!.Count));
  }
}
