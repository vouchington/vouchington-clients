using System.Text.Json;
using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ExperienceTests
{
  [Theory]
  [InlineData("credit_card", "credit card")]
  [InlineData("bank_account", "bank account")]
  [InlineData("airline_loyalty", "airline loyalty")]
  [InlineData("university", "university")]
  [InlineData("employer", "employer")]
  [InlineData("citizenship_visa", "citizenship visa")]
  [InlineData("property_management", "property management")]
  public void DisplaysOutcomeWithoutCreditScore(string key, string label)
  {
    var post = JsonSerializer.Deserialize<Post>($$$"""
        {"id":"p1","post_type":"experience","experience_template_key":"{{{key}}}",
         "structured_data":{"result":"pending"}}
        """, VouchaApiJson.Options);
    Assert.Equal(label + " · pending", Assert.IsType<Post>(post).ExperienceSummary());
  }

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

  [Fact]
  public void FreeFormShowsOutcomeAndMonth()
  {
    var post = JsonSerializer.Deserialize<Post>("""
        {"id":"p1","post_type":"experience","experience_template_key":null,
         "structured_data":{"outcome_text":"Worked well","application_date":"2026-02-01","occurred_precision":"month"}}
        """, VouchaApiJson.Options);
    Assert.Equal("Worked well · 2026-02", Assert.IsType<Post>(post).ExperienceSummary());
  }
}
