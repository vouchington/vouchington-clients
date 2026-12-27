using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

public sealed partial class ExperienceFields
{
  private string? originalCurrency;

  internal void Prefill(ExperienceFinancialProfile profile)
  {
    if (!IsFinancial) return;
    originalCurrency = profile.Currency;
    if (!HasAmounts) values.TryAdd("currency", profile.Currency);
    void Amount(string key, Money? money)
    {
      if (money?.Currency == Get("currency") && money.ToKnownCurrencyMajorUnits() is { } amount)
        values.TryAdd(key, amount.ToString(culture));
    }
    if (profile.CreditScoreRange is { } score) values.TryAdd("credit_score_range", score);
    Amount("minimum", profile.StatedIncomeRange?.Minimum);
    Amount("maximum", profile.StatedIncomeRange?.Maximum);
    if (Template == "credit_card")
    {
      Amount("total_credit_limit_all_cards", profile.TotalCreditLimit);
      if (profile.YearsOfCreditHistory is { } years) values.TryAdd("years_of_credit_history", years.ToString(culture));
      if (profile.HardInquiries12m is { } inquiries) values.TryAdd("hard_inquiries_12m", inquiries.ToString(culture));
      if (profile.CardsOpened24m is { } cards) values.TryAdd("cards_opened_24m", cards.ToString(culture));
    }
    Changed?.Invoke(this, EventArgs.Empty);
  }

  internal IReadOnlyDictionary<string, JsonElement?> ProfileUpdate(JsonElement data)
  {
    var result = new Dictionary<string, JsonElement?>();
    if (originalCurrency is not null && Get("currency") != originalCurrency)
    {
      result["stated_income_range"] = null;
      result["total_credit_limit"] = null;
    }
    // An explicitly emptied value clears the profile. Untouched and hidden fields stay absent.
    foreach (var (key, value) in values)
    {
      if (!string.IsNullOrWhiteSpace(value)) continue;
      if (key is "credit_score_range" or "years_of_credit_history" or "hard_inquiries_12m" or "cards_opened_24m")
        result[key] = null;
      if (key == "total_credit_limit_all_cards") result["total_credit_limit"] = null;
      if (key is "minimum" or "maximum") result["stated_income_range"] = null;
    }
    foreach (var field in data.EnumerateObject())
    {
      if (field.Name is "currency" or "credit_score_range" or "stated_income_range" or "years_of_credit_history"
          or "hard_inquiries_12m" or "cards_opened_24m")
        result[field.Name] = field.Value;
      if (field.Name == "total_credit_limit_all_cards") result["total_credit_limit"] = field.Value;
    }
    return result;
  }
}
