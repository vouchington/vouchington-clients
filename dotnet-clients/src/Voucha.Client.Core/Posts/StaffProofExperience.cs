using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Posts;

/// <summary>Every bound experience claim needs a presentation before verification is offered.</summary>
internal static class StaffProofExperience
{
  private static readonly Dictionary<string, ExperienceField> Fields =
      new[] { "credit_card", "bank_account", "" }
          .SelectMany(template => new ExperienceFields(template).Inputs())
          .Append(new("application_date", UiMessageKey.SharedExperienceTemplateFormDate))
          .Append(new("currency", UiMessageKey.SharedExperienceTemplateFormCurrency))
          .DistinctBy(field => field.Key).ToDictionary(field => field.Key, StringComparer.Ordinal);

  internal static IReadOnlyList<UiText>? Rows(Post post, JsonNode? data, IReadOnlyDictionary<string, string> names)
  {
    if (post.ExperienceTemplateKey is { } keyName && !ExperienceTemplateTexts.Templates.ContainsKey(keyName)) return null;
    if (data is null) return [];
    if (data is not JsonObject fields) return null;
    var rows = new List<UiText>();
    foreach (var (key, value) in fields.OrderBy(pair => pair.Key, StringComparer.Ordinal))
    {
      if (value is null) continue;
      if (key == "topic_ids" && value is JsonArray topics)
      {
        foreach (var topic in topics)
        {
          if (topic is not JsonValue item || !item.TryGetValue<string>(out var id)) return null;
          if (!names.TryGetValue(id, out var name)) return null;
          var label = ReferenceEquals(topic, topics[0]) ? UiMessageKey.SharedExperienceTemplateFormPrimaryTopic
              : UiMessageKey.SharedExperienceTemplateFormAdditionalTopics;
          rows.Add(Line(label, UiText.UserContent(name)));
        }
      }
      else if (key == "stated_income_range" && value is JsonObject range)
      {
        if (range["minimum"] is null || range.Any(pair => pair.Key is not ("minimum" or "maximum"))) return null;
        foreach (var bound in new[] { "minimum", "maximum" })
        {
          if (range[bound] is not { } amount) continue;
          if (Amount(amount) is not { } money) return null;
          rows.Add(Line(UiMessageKey.SharedExperienceTemplateStatedIncomeRange, Line(Fields[bound].Label, money)));
        }
      }
      else
      {
        if (!Fields.TryGetValue(key, out var field) || Display(field, value) is not { } text) return null;
        rows.Add(Line(field.Label, text));
      }
    }
    return rows;
  }

  private static UiText Line(UiMessageKey label, UiText value) => UiText.Joined(" · ", [UiText.Localized(label), value]);

  private static UiText? Display(ExperienceField field, JsonNode node)
  {
    if (field.Kind == ExperienceInputKind.Amount) return Amount(node);
    if (node is not JsonValue value) return null;
    if (value.TryGetValue<bool>(out var flag))
      return UiText.Localized(flag ? UiMessageKey.SharedExperienceTemplateFormYes : UiMessageKey.SharedExperienceTemplateFormNo);
    if (value.TryGetValue<int>(out var count)) return UiText.Number(count);
    if (!value.TryGetValue<string>(out var text)) return null;
    if (field.Key is "bonus_requirements" or "outcome_text") return UiText.UserContent(text);
    if (field.Key is "attempt" or "result") return ExperienceTemplateTexts.Name(text) ?? UiText.ProtocolValue(text);
    return field.Choices?.FirstOrDefault(choice => choice.Value == text) is { } option
        ? UiText.Localized(option.Label) : UiText.ProtocolValue(text);
  }

  private static UiText? Amount(JsonNode node)
  {
    if (node is not JsonObject { Count: 2 } money ||
        money["currency"] is not JsonValue code || !code.TryGetValue<string>(out var currency) ||
        Currency.MinorUnitExponentFor(currency) is not { } exponent ||
        money["amount"] is not JsonValue amount || !amount.TryGetValue<long>(out var minor) ||
        minor is < 0 or > MoneyContract.MaximumAmount) return null;
    return UiText.Joined(" ", [UiText.Number(minor / Money.Pow10(exponent)), UiText.ProtocolValue(currency.ToUpperInvariant())]);
  }
}
