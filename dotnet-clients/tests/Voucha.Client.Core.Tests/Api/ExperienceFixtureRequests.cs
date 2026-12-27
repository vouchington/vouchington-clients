using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static class ExperienceFixtureRequests
{
  public const string Member = "70000000-0000-7000-8000-000000005611";
  public const string Post = "70000000-0000-7000-8000-000000005613";

  internal static ApiRequest Create() => VouchaApiEndpoints.CreatePost(
      new CreatePostBody("experience", "Card application", "The application was approved.",
          ExperienceTemplateKey: "credit_card", SubjectIndividualId: Member,
          StructuredData: new Dictionary<string, object>
          {
            ["topic_ids"] = new[] { "70000000-0000-7000-8000-000000005614" },
            ["attempt"] = "apply",
            ["result"] = "approved",
            ["application_date"] = "2026-11-12",
            ["currency"] = "usd",
            ["credit_score_range"] = "740-799",
          }),
      "70000000-0000-7000-8000-000000005615");

  internal static ApiRequest Update() => VouchaApiEndpoints.UpdateExperienceProfile(Post,
      new Dictionary<string, JsonElement?> { ["credit_score_range"] = JsonSerializer.SerializeToElement("740-799") });
}
