using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record ExperienceSubjectOption(
    [property: JsonPropertyName("individual_id"), JsonRequired] string IndividualId,
    [property: JsonPropertyName("name")] string? Name,
    [property: JsonPropertyName("awaiting_financial_access"), JsonRequired] bool AwaitingFinancialAccess);

public sealed record ExperienceSubjectsResponse(
    [property: JsonPropertyName("results"), JsonRequired] IReadOnlyList<ExperienceSubjectOption> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed record ExperienceFinancialProfile(
    [property: JsonPropertyName("individual_id"), JsonRequired] string IndividualId,
    [property: JsonPropertyName("currency"), JsonRequired] string Currency,
    [property: JsonPropertyName("credit_score_range")] string? CreditScoreRange,
    [property: JsonPropertyName("stated_income_range")] MoneyRange? StatedIncomeRange,
    [property: JsonPropertyName("total_credit_limit")] Money? TotalCreditLimit,
    [property: JsonPropertyName("years_of_credit_history")] int? YearsOfCreditHistory,
    [property: JsonPropertyName("hard_inquiries_12m")] int? HardInquiries12m,
    [property: JsonPropertyName("cards_opened_24m")] int? CardsOpened24m,
    [property: JsonPropertyName("updated_at")] DateTimeOffset UpdatedAt);

public sealed record ExperienceProfileResponse(
    [property: JsonPropertyName("financial_profile"), JsonRequired] ExperienceFinancialProfile? FinancialProfile);

public static partial class VouchaApiEndpoints
{
  public static ApiRequest ExperienceSubjects() => Get("/api/v1/my/experience-subjects");

  public static ApiRequest ExperienceProfile(string? individualId) =>
      Get("/api/v1/my/financial-profile", Query(("subject_individual_id", individualId)));

  public static ApiRequest UpdateExperienceProfile(string postId, IReadOnlyDictionary<string, JsonElement?> fields) =>
      new(HttpMethod.Put, "/api/v1/my/financial-profile")
      {
        Query = Query(("experience_post_id", postId)),
        Body = fields,
      };

  public static ApiRequest SaveExperienceRecord(string postId) =>
      new(HttpMethod.Put, $"/api/v1/my/experience-profile-records/{Path(postId)}") { Body = new { } };
}

public sealed partial class VouchaApiClient
{
  public Task<ExperienceSubjectsResponse> ExperienceSubjectsAsync(long epoch, CancellationToken cancellationToken) =>
      SendAsync<ExperienceSubjectsResponse>(
          VouchaApiEndpoints.ExperienceSubjects() with { ExpectedSessionEpoch = epoch }, cancellationToken);

  public Task<ExperienceProfileResponse> ExperienceProfileAsync(string? individualId, long epoch, CancellationToken cancellationToken) =>
      SendAsync<ExperienceProfileResponse>(
          VouchaApiEndpoints.ExperienceProfile(individualId) with { ExpectedSessionEpoch = epoch }, cancellationToken);

  public Task UpdateExperienceProfileAsync(string postId, IReadOnlyDictionary<string, JsonElement?> fields,
      long epoch, CancellationToken cancellationToken) =>
      SendAsync(VouchaApiEndpoints.UpdateExperienceProfile(postId, fields) with { ExpectedSessionEpoch = epoch }, cancellationToken);

  public Task SaveExperienceRecordAsync(string postId, long epoch, CancellationToken cancellationToken) =>
      SendAsync(VouchaApiEndpoints.SaveExperienceRecord(postId) with { ExpectedSessionEpoch = epoch }, cancellationToken);
}
