using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests.Posts;

public sealed class PostComposeExperienceTests
{
  private const string TopicId = "11111111-1111-4111-8111-111111111111";

  [Theory]
  [InlineData(3, "airline_loyalty", "status_match", "approved")]
  [InlineData(4, "university", "apply", "waitlisted")]
  [InlineData(5, "employer", "apply", "offer")]
  [InlineData(6, "citizenship_visa", "renew", "pending")]
  [InlineData(7, "property_management", "maintenance", "completed")]
  public async Task EachOtherTemplateSendsItsFieldsAndNeedsEveryOne(
      int index, string template, string attempt, string result)
  {
    var fields = new Dictionary<string, object>
    {
      ["topic_ids"] = new[] { TopicId },
      ["application_date"] = "2026-03-01",
      ["attempt"] = attempt,
      ["result"] = result,
    };
    var service = new ExperiencePostsService();
    var model = Composer(service, fields);
    model.ExperienceTemplateIndex = index;

    foreach (var name in fields.Keys)
    {
      model.StructuredDataJson = Json(fields.Where(field => field.Key != name).ToDictionary());
      Assert.False(model.Validation.CanPublish, name);
    }
    model.StructuredDataJson = Json(new Dictionary<string, object>(fields) { ["credit_score_range"] = "740-799" });
    Assert.False(model.Validation.CanPublish);
    var priced = new Dictionary<string, object>(fields) { ["currency"] = "jpy" };
    model.StructuredDataJson = Json(priced);
    Assert.True(model.Validation.CanPublish);
    foreach (var invalid in new object[] { "xyz", "USD", " usd ", 5 })
    {
      priced["currency"] = invalid;
      model.StructuredDataJson = Json(priced);
      Assert.False(model.Validation.CanPublish);
    }
    model.StructuredDataJson = Json(fields);
    Assert.True(await model.PublishAsync(TestContext.Current.CancellationToken));

    var body = Assert.Single(service.Bodies);
    Assert.Equal(template, body.ExperienceTemplateKey);
    Assert.Equal(attempt, Assert.IsType<JsonElement>(body.StructuredData).GetProperty("attempt").GetString());
    Assert.Equal(result, Assert.IsType<JsonElement>(body.StructuredData).GetProperty("result").GetString());
  }

  [Fact]
  public async Task FreeFormSendsNoTemplateAndTakesOneShortLine()
  {
    var service = new ExperiencePostsService();
    var model = Composer(service, FreeForm(new string('a', 141)));
    Assert.False(model.Validation.CanPublish);
    model.StructuredDataJson = Json(FreeForm(" "));
    Assert.False(model.Validation.CanPublish);
    model.StructuredDataJson = Json(new Dictionary<string, object>(FreeForm("Worked")) { ["result"] = "approved" });
    Assert.False(model.Validation.CanPublish);
    model.StructuredDataJson = Json(FreeForm(new string('a', 140)));

    Assert.True(await model.PublishAsync(TestContext.Current.CancellationToken));

    Assert.Equal(0, model.ExperienceTemplateIndex);
    Assert.Null(Assert.Single(service.Bodies).ExperienceTemplateKey);
    Assert.DoesNotContain("experience_template_key", JsonSerializer.Serialize(service.Bodies[0], VouchaApiJson.Options),
        StringComparison.Ordinal);
  }

  [Theory]
  [InlineData("REQUIRED", "result", "", "Choose a result.")]
  [InlineData("REQUIRED", "credit_score_range", "", "Choose your credit score range.")]
  [InlineData("REQUIRED", "topic_ids", "credit_card", "Choose a credit card.")]
  [InlineData("REQUIRED", "topic_ids", "bank_account", "Choose a bank account.")]
  [InlineData("INVALID", "topic_ids.0", "", "This value is not valid. Check it and try again.")]
  [InlineData("INVALID", "stated_income_range.minimum", "", "Some details are not valid. Check the form and try again.")]
  public async Task AServerFieldErrorShowsItsMessage(string kind, string field, string template, string message)
  {
    var service = new ExperiencePostsService
    {
      Error = new VouchaApiException(
          HttpStatusCode.UnprocessableEntity,
          $$"""{"message":"x","code":"STRUCTURED_DATA_{{(kind == "REQUIRED" ? "FIELD_REQUIRED" : "INVALID")}}","field":"{{field}}"}"""),
    };
    var model = Composer(service, template.Length == 0
        ? FreeForm("Worked")
        : new Dictionary<string, object>
        {
          ["topic_ids"] = new[] { TopicId },
          ["application_date"] = "2026-03-01",
          ["attempt"] = "apply",
          ["result"] = "approved",
        }, template);

    Assert.False(await model.PublishAsync(TestContext.Current.CancellationToken));

    Assert.Equal(message, model.ErrorMessage);
  }

  private static Dictionary<string, object> FreeForm(string outcome) => new()
  {
    ["topic_ids"] = new[] { TopicId },
    ["application_date"] = "2026-03-01",
    ["outcome_text"] = outcome,
  };

  private static string Json(Dictionary<string, object> fields) => JsonSerializer.Serialize(fields);

  private static PostComposeViewModel Composer(IPostsService service, Dictionary<string, object> fields, string template = "")
  {
    var model = new PostComposeViewModel(service, new AppConfig(new Uri("https://api.example.test"), "site-key", true));
    model.PostType = PostComposeTypes.Experience;
    model.ExperienceTemplateKey = template;
    model.Title = "Title";
    model.Markdown = "Body";
    model.StructuredDataJson = Json(fields);
    return model;
  }

  private sealed class ExperiencePostsService : IPostsService
  {
    public List<CreatePostBody> Bodies { get; } = [];

    public VouchaApiException? Error { get; init; }

    public Task<PostMutationResponse> CreatePostAsync(
        CreatePostBody body, string idempotencyKey, CancellationToken cancellationToken = default)
    {
      if (Error is not null) throw Error;
      Bodies.Add(body);
      return Task.FromResult(new PostMutationResponse(new Post("post-1", "experience", "Title", "Body", "user-1")));
    }

    public Task<PostResponse> FetchPostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostsFeedResponse> FetchFeedAsync(
        FetchPostsFeedRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostsFeedResponse> FetchPostsAsync(
        FetchPostsRequest request, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> UpdatePostAsync(
        string postIdOrSlug, UpdatePostBody body, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> ArchivePostAsync(
        string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task<PostMutationResponse> UnarchivePostAsync(
        string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();

    public Task DeletePostAsync(string postIdOrSlug, CancellationToken cancellationToken = default) =>
        throw new NotSupportedException();
  }
}
