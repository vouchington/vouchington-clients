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
    var post = JsonSerializer.Deserialize<Post>($$"""
        {"id":"p1","post_type":"experience","experience_template_key":"{{key}}",
         "structured_data":{"result":"pending"}}
        """);
    Assert.Equal(label + " · pending", Assert.IsType<Post>(post).ExperienceSummary());
  }

  [Fact]
  public void FreeFormShowsOutcomeAndMonth()
  {
    var post = JsonSerializer.Deserialize<Post>("""
        {"id":"p1","post_type":"experience","experience_template_key":null,
         "structured_data":{"outcome_text":"Worked well","application_date":"2026-02-01","occurred_precision":"month"}}
        """);
    Assert.Equal("Worked well · 2026-02", Assert.IsType<Post>(post).ExperienceSummary());
  }
}
