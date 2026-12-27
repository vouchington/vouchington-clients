using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ExperienceFieldsTests
{
  private static readonly Topic Topic = new("11111111-1111-4111-8111-111111111111", "Topic", "topic", "card");

  [Theory]
  [InlineData("credit_card", "apply", "approved")]
  [InlineData("bank_account", "sign_up_bonus", "offer")]
  [InlineData("airline_loyalty", "status_match", "approved")]
  [InlineData("university", "apply", "waitlisted")]
  [InlineData("employer", "promotion", "pending")]
  [InlineData("citizenship_visa", "renew", "denied")]
  [InlineData("property_management", "maintenance", "completed")]
  public void TemplateOnlyOffersItsOwnResults(string template, string attempt, string result)
  {
    var fields = new ExperienceFields(template);
    fields.AddTopic(Topic with { ExperienceTemplateKey = template });
    fields.Set("attempt", attempt);
    fields.Set("result", result);
    fields.Date = new DateOnly(2026, 3, 17);
    fields.Set("occurred_precision", "month");

    var data = JsonSerializer.Deserialize<JsonElement>(fields.Serialize());
    Assert.Equal(attempt, data.GetProperty("attempt").GetString());
    Assert.Equal(result, data.GetProperty("result").GetString());
    Assert.Equal("2026-03-01", data.GetProperty("application_date").GetString());
    Assert.Equal(Topic.Id, data.GetProperty("topic_ids")[0].GetString());
    fields.Set("attempt", "");
    Assert.Empty(fields.Get("result"));
  }

  [Fact]
  public void FreeFormOmitsTemplateAndFinancialFields()
  {
    var fields = new ExperienceFields("");
    fields.AddTopic(Topic);
    fields.AddTopic(Topic);
    fields.Set("outcome_text", "Solved in branch");

    var data = JsonSerializer.Deserialize<JsonElement>(fields.Serialize());
    Assert.Equal("Solved in branch", data.GetProperty("outcome_text").GetString());
    Assert.Single(data.GetProperty("topic_ids").EnumerateArray());
    Assert.False(data.TryGetProperty("currency", out _));
    Assert.False(data.TryGetProperty("attempt", out _));
  }

  [Fact]
  public void NonDollarPrefillLocksAmountsAndOnlyClearsExplicitlyEmptiedProfileFields()
  {
    var fields = new ExperienceFields("credit_card");
    fields.Prefill(new ExperienceFinancialProfile("member", "jpy", "740-799",
        new MoneyRange(new Money(3500000, "jpy"), null), new Money(200000, "jpy"), 4, 1, null, default));
    Assert.Equal("jpy", fields.Get("currency"));
    Assert.Equal("3500000", fields.Get("minimum"));
    fields.Set("currency", "usd");
    Assert.Equal("jpy", fields.Get("currency"));
    fields.Set("minimum", "");
    fields.Set("total_credit_limit_all_cards", "");
    fields.Set("credit_score_range", "");
    fields.Set("years_of_credit_history", "");
    var post = JsonSerializer.Deserialize<JsonElement>(fields.Serialize());
    var update = fields.ProfileUpdate(post);
    Assert.Null(update["stated_income_range"]);
    Assert.Null(update["total_credit_limit"]);
    Assert.Null(update["credit_score_range"]);
    Assert.Null(update["years_of_credit_history"]);
    Assert.False(update.ContainsKey("cards_opened_24m"));
    Assert.Equal(1, update["hard_inquiries_12m"]?.GetInt32());
    Assert.False(post.TryGetProperty("credit_score_range", out _));
    fields.Set("currency", "eur");
    Assert.Equal("eur", fields.Get("currency"));
  }
}
