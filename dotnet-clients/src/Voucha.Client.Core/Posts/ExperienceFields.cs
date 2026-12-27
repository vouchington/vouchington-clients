using System.Globalization;
using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Posts;

/// <summary>The values in one subject's form. Monetary input is in major units.</summary>
public sealed partial class ExperienceFields(string template)
{
  private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);
  private readonly List<Topic> topics = [];
  private readonly CultureInfo culture = CultureInfo.CurrentCulture;
  private DateOnly date = DateOnly.FromDateTime(DateTime.Today);

  public event EventHandler? Changed;
  public string Template { get; } = template;
  public IReadOnlyList<Topic> Topics => topics;
  public bool IsFinancial => Template is "credit_card" or "bank_account";
  public bool IsApprovedCard => Template == "credit_card" && Get("attempt") == "apply" &&
      Get("result") == "approved" && topics.Count > 0;
  private const string RewardsTopicType = "rewards_program_status";
  public bool IsRewardsApproval => topics.Count > 0 && topics[0].TopicType == RewardsTopicType;
  public bool HasAmounts => AmountKeys.Any(key => Get(key).Length != 0);
  public DateOnly Date
  {
    get => date;
    set { date = value; Changed?.Invoke(this, EventArgs.Empty); }
  }

  private static readonly string[] AmountKeys =
      ["minimum", "maximum", "credit_limit", "total_credit_limit_all_cards", "bonus_amount", "minimum_balance_requirement"];

  public string Get(string key) => values.GetValueOrDefault(key, key switch
  {
    "currency" => "usd",
    "occurred_precision" => "day",
    _ => "",
  });

  public void Set(string key, string value)
  {
    if (key == "currency" && HasAmounts || value == Get(key)) return;
    values[key] = value;
    if (key == "attempt") values.Remove("result");
    Changed?.Invoke(this, EventArgs.Empty);
  }

  public void AddTopic(Topic topic)
  {
    ArgumentNullException.ThrowIfNull(topic);
    if (topics.Count >= 5 || topics.Any(item => item.Id == topic.Id)) return;
    topics.Add(topic);
    Changed?.Invoke(this, EventArgs.Empty);
  }

  public void RemoveTopic(Topic topic)
  {
    if (topics.Remove(topic)) Changed?.Invoke(this, EventArgs.Empty);
  }

  public string Serialize()
  {
    if (Template.Length > 0 && topics.Count > 0 && topics[0].ExperienceTemplateKey != Template) return "";
    var precision = Get("occurred_precision");
    var day = precision == "month" ? new DateOnly(Date.Year, Date.Month, 1) : Date;
    var data = new Dictionary<string, object>
    {
      ["application_date"] = day.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
      ["occurred_precision"] = precision,
      ["topic_ids"] = topics.Select(topic => topic.Id).ToArray(),
    };
    if (Template.Length == 0)
    {
      data["outcome_text"] = Get("outcome_text").Trim();
    }
    else
    {
      data["attempt"] = Get("attempt");
      data["result"] = Get("result");
      if (IsFinancial && !TryAddFinancialFields(data)) return "";
    }
    return JsonSerializer.Serialize(data, VouchaApiJson.Options);
  }

  private bool TryAddFinancialFields(Dictionary<string, object> data)
  {
    data["currency"] = Get("currency");
    foreach (var field in FinancialFields())
    {
      var value = Get(field.Key).Trim();
      if (value.Length == 0 || field.Key is "minimum" or "maximum") continue;
      if (field.Kind == ExperienceInputKind.Amount)
      {
        if (ParseMoney(value) is not { } amount) return false;
        data[field.Key] = amount;
      }
      else if (field.Kind == ExperienceInputKind.Count)
      {
        if (!int.TryParse(value, NumberStyles.None, culture, out var count) || count is < 0 or > 100) return false;
        data[field.Key] = count;
      }
      else if (field.Key is "existing_relationship" or "is_business_application" or "direct_deposit_setup")
      {
        data[field.Key] = value == "true";
      }
      else
      {
        if (field.Key == "bonus_requirements" && value.EnumerateRunes().Count() > 500) return false;
        data[field.Key] = value;
      }
    }
    if (Get("minimum").Length == 0 && Get("maximum").Length == 0) return true;
    if (ParseMoney(Get("minimum")) is not { } minimum) return false;
    var maximum = ParseMoney(Get("maximum"));
    if (Get("maximum").Length > 0 && (maximum is null || maximum.Amount <= minimum.Amount)) return false;
    data["stated_income_range"] = new MoneyRange(minimum, maximum);
    return true;
  }

  private Money? ParseMoney(string value)
  {
    var code = Get("currency");
    if (Currency.MinorUnitExponentFor(code) is not { } exponent ||
        !decimal.TryParse(value, NumberStyles.AllowDecimalPoint, culture, out var parsed) ||
        parsed < 0 || parsed > MoneyContract.MaximumAmount) return null;
    var minor = parsed * Money.Pow10(exponent);
    return minor <= MoneyContract.MaximumAmount && decimal.Truncate(minor) == minor
        ? new Money((long)minor, code) : null;
  }
}
