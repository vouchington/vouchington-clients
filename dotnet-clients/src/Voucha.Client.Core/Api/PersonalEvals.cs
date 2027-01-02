using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record PersonalEvalKey(string Id, string Provider,
    [property: JsonPropertyName("last_four")] string LastFour)
{
  public bool Supports(PersonalEvalSuite? suite) => suite?.Provider switch
  {
    "openai" or "gemini" => Provider == suite.Provider || Provider == "openrouter",
    "typesafe" => Provider == "openrouter",
    _ => false,
  };
}

public sealed record PersonalEvalSuite(string Id, string Provider, string Production,
    [property: JsonPropertyName("prompt_id")] string PromptId,
    [property: JsonPropertyName("classifier_slug")] string ClassifierSlug,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt,
    [property: JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? Preview,
    [property: JsonPropertyName("source_visibilities")] IReadOnlyList<string> SourceVisibilities);

public sealed record PersonalEvalRun(string Id, string Model, string Status, int Passed, int Failed, int Errors,
    [property: JsonPropertyName("set_id")] string SetId,
    [property: JsonPropertyName("classifier_slug")] string ClassifierSlug,
    [property: JsonPropertyName("created_at")] DateTimeOffset CreatedAt);

public sealed record PersonalEvalCase(string Id, string Priority, bool Required,
    [property: JsonPropertyName("expected_labels")] IReadOnlyList<string> ExpectedLabels,
    [property: JsonPropertyName("source_visibility")] string SourceVisibility,
    [property: JsonPropertyName("pilot_available")] bool PilotAvailable,
    [property: JsonPropertyName("skip_reason"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? SkipReason,
    [property: JsonPropertyName("source_deleted_at"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] DateTimeOffset? SourceDeletedAt,
    [property: JsonPropertyName("input_snapshot")] JsonElement InputSnapshot,
    [property: JsonPropertyName("candidate_snapshot")] IReadOnlyList<JsonElement> CandidateSnapshot);

public sealed record PersonalEvalCases(IReadOnlyList<PersonalEvalCase> Results,
    [property: JsonPropertyName("page_info")] PageInfo PageInfo);

public sealed record PersonalEvalOptions(IReadOnlyList<PersonalEvalKey> Keys, IReadOnlyDictionary<string, string> Models,
    IReadOnlyList<PersonalEvalSuite> Sets, IReadOnlyList<PersonalEvalRun> Runs,
    [property: JsonPropertyName("next_cursor"), JsonRequired, JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? NextCursor);

public sealed record PersonalEvalKeys(IReadOnlyList<PersonalEvalKey> Results);
public sealed record PersonalEvalSavedKey(PersonalEvalKey Key);
public sealed record PersonalEvalRemovedKey(bool Removed);
public sealed record PersonalEvalAdmission(string Id, [property: JsonPropertyName("pilot_id")] string? PilotId = null);

public static partial class VouchaApiEndpoints
{
  private sealed class ProviderKeyBody(string provider, string key)
  {
    public string Provider { get; } = provider;
    [JsonPropertyName("api_key")] public string ApiKey { get; } = key;
  }

  private static string PersonalEvalsPath(string community) => $"/api/v1/communities/{Path(community)}/personal-evals";

  public static ApiRequest PersonalEvals(string community, string? before = null) =>
      Get(PersonalEvalsPath(community), Query(("before", before)));

  public static ApiRequest PersonalEvalCases(string setId, string? before = null) =>
      Get($"/api/v1/evals/{Path(setId)}/cases", Query(("before", before)));

  public static ApiRequest SaveEvalKey(string community, string provider, string key) =>
      new(HttpMethod.Put, PersonalEvalsPath(community)) { Body = new ProviderKeyBody(provider, key) };

  public static ApiRequest CreateEvalSuite(string community, string rule, string text, bool matches, string action) =>
      new(HttpMethod.Post, $"{PersonalEvalsPath(community)}/suites")
      {
        Body = new { rule, text, matches, automod_action = action },
      };

  public static ApiRequest RunPersonalEval(string community, string setId, string keyId) =>
      new(HttpMethod.Post, PersonalEvalsPath(community)) { Body = new { set_id = setId, key_id = keyId } };

  public static ApiRequest MyEvalKeys() => Get("/api/v1/my/eval-provider-keys");

  public static ApiRequest RemoveEvalKey(string id) => new(HttpMethod.Delete, $"/api/v1/my/eval-provider-keys/{Path(id)}");
}
