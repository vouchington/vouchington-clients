using System.Reflection;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class ExperienceSummaryTests
{
  private const string Report = """
      "attempt":"retention_call","result":"retention_offer","application_date":"2026-02",
      "occurred_precision":"month","credit_score_range":"740-799","outcome_text":"Kept my_card"
      """;

  private static readonly IUiLocalization English = UiLocalization.English;

  [Fact]
  public void RowSummaryFollowsTheChosenLanguageInWebOrder()
  {
    var controller = new UiLocaleController(new StubDeviceLanguageProvider("en-US"));
    var localization = new UiLocalization(controller);
    var row = PostRows.From(Experience("credit_card", Report), null, null, null, localization);
    Assert.Equal(
        "Credit card · Ask for a retention offer · Retention offer · February 2026 · 740-799", row.ExperienceSummary);

    controller.ApplySavedLocale("fr");

    Assert.Equal(
        string.Join(" · ",
            localization.Localize(UiMessageKey.SharedExperienceTemplateCreditCard),
            localization.Localize(UiMessageKey.SharedExperienceTemplateRetentionCall),
            localization.Localize(UiMessageKey.SharedExperienceTemplateRetentionOffer),
            "février 2026",
            "740-799"),
        row.ExperienceSummary);
    Assert.DoesNotContain("Retention offer", row.ExperienceSummary, StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("credit_card", "\"attempt\":\"apply\",\"result\":\"newer\",\"outcome_text\":\"Kept\"", "Credit card · Apply · Kept")]
  [InlineData("credit_card", "\"attempt\":\"newer\",\"result\":\"approved\"", "Credit card")]
  [InlineData("bank_account", "\"attempt\":\"apply\",\"result\":\"waitlisted\"", "Bank account · Apply")]
  [InlineData("university", "\"attempt\":\"apply\",\"result\":\"waitlisted\",\"credit_score_range\":\"740-799\"", "University · Apply · Waitlisted")]
  [InlineData("newer", "\"attempt\":\"apply\",\"result\":\"approved\",\"application_date\":\"2026-02-01\"", "February 1, 2026")]
  [InlineData("newer", "\"attempt\":\"apply\",\"application_date\":\"2026-13\"", null)]
  public void LeavesOutWhatItDoesNotKnow(string template, string details, string? expected)
  {
    Assert.Equal(expected, Resolve(ExperienceSummaryPresentation.Card(Experience(template, details))));
  }

  [Fact]
  public void OnlyDetailSummarizesAReportWithoutTemplate()
  {
    var post = Experience(null, "\"outcome_text\":\"Worked well\",\"application_date\":\"2026-02-01\"");

    Assert.Null(ExperienceSummaryPresentation.Card(post));
    Assert.Equal("Worked well · February 1, 2026", Resolve(ExperienceSummaryPresentation.Detail(post)));
  }

  [Fact]
  public void HiddenPostsHaveNoSummary()
  {
    var post = Experience("credit_card", Report);

    Assert.Null(ExperienceSummaryPresentation.Detail(post with { DeletedAt = DateTimeOffset.UnixEpoch }));
    Assert.Null(ExperienceSummaryPresentation.Detail(post with { PlaceholderState = "unmoderated" }));
    Assert.Null(ExperienceSummaryPresentation.Detail(post with { PostType = "review" }));
    Assert.Null(ExperienceSummaryPresentation.Detail(post with { StructuredData = null }));
    var rejected = post with { ClearanceStatus = "rejected", CreatedById = "author" };
    foreach (var viewer in new[] { "author", "other" })
    {
      var row = PostRows.From(rejected, null, null, null) with { ViewerId = viewer };
      Assert.False(row.HasExperienceSummary);
    }
    Assert.True((PostRows.From(rejected, null, null, null) with { ViewerId = "other", IsStaffViewer = true })
        .HasExperienceSummary);
  }

  [Fact]
  public void EveryCatalogValueHasAText()
  {
    var published = typeof(UiMessageKey).GetFields(BindingFlags.Public | BindingFlags.Static)
        .Select(field => ((UiMessageKey)field.GetValue(null)!).Value)
        .Where(key => key.StartsWith("shared.experienceTemplate.", StringComparison.Ordinal) && key.Split('.').Length == 3);
    var templates = ExperienceTemplateTexts.Templates.Values;
    var mapped = templates.Select(template => template.Title).Concat(ExperienceTemplateTexts.Names.Values);
    UiMessageKey[] financeLabels =
    [
      UiMessageKey.SharedExperienceTemplateBonusAmount,
      UiMessageKey.SharedExperienceTemplateBonusRequirements,
      UiMessageKey.SharedExperienceTemplateCardsOpened24m,
      UiMessageKey.SharedExperienceTemplateCreditLimit,
      UiMessageKey.SharedExperienceTemplateDirectDepositSetup,
      UiMessageKey.SharedExperienceTemplateExistingRelationship,
      UiMessageKey.SharedExperienceTemplateHardInquiries12m,
      UiMessageKey.SharedExperienceTemplateIsBusinessApplication,
      UiMessageKey.SharedExperienceTemplateMinimumBalanceRequirement,
      UiMessageKey.SharedExperienceTemplateStatedIncomeRange,
      UiMessageKey.SharedExperienceTemplateTotalCreditLimitAllCards,
      UiMessageKey.SharedExperienceTemplateYearsOfCreditHistory
    ];
    Assert.Equal(published.Order(), mapped.Concat(financeLabels).Select(key => key.Value).Distinct().Order());

    var used = templates.SelectMany(template => template.Attempts)
        .SelectMany(attempt => attempt.Value.Append(attempt.Key))
        .ToHashSet();
    Assert.Equal(ExperienceTemplateTexts.Names.Keys.Order(), used.Order());

    using var contracts = JsonDocument.Parse(File.ReadAllText(ContractPaths.ApiContract("request-contracts.json")));
    var results = contracts.RootElement.GetProperty("operations").GetProperty("GET:/api/v1/posts")
        .GetProperty("query").GetProperty("properties").GetProperty("experience_result").GetProperty("enum")
        .EnumerateArray().Select(value => value.GetString()!);
    Assert.Subset(used, results.ToHashSet());
  }

  private static string? Resolve(UiText? text) => text is { } value ? English.Resolve(value) : null;

  private static Post Experience(string? template, string details) =>
      JsonSerializer.Deserialize<Post>(
          $$$"""
            {"id":"p1","post_type":"experience","experience_template_key":{{{JsonSerializer.Serialize(template)}}},
             "structured_data":{ {{{details}}} }}
            """,
          VouchaApiJson.Options)!;
}
