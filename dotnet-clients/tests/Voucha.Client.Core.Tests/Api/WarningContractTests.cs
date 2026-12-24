using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Xunit;
using Voucha.Client.Core.Communities;

namespace Voucha.Client.Core.Tests.Api;

public sealed class WarningContractTests
{
  [Fact]
  public void AdminWarningNamesExactlyTheReportOrThePerson()
  {
    Assert.Equal(
        """{"reason":"Spam","resolveReport":true,"reportId":"report-1"}""",
        Json(new IssueAdminWarningRequest(WarningTarget.Report("report-1"), "Spam", ResolveReport: true)));
    Assert.Equal(
        """{"reason":"Spam","userId":"user-2"}""",
        Json(new IssueAdminWarningRequest(WarningTarget.User("user-2"), "Spam")));
  }

  [Fact]
  public void CommunityWarningNamesExactlyTheReportOrThePerson()
  {
    Assert.Equal(
        """{"reason":"Spam","reportId":"report-1"}""",
        Json(new IssueCommunityWarningRequest(WarningTarget.Report("report-1"), "Spam")));
    Assert.Equal(
        """{"reason":"Spam","userId":"user-2"}""",
        Json(new IssueCommunityWarningRequest(WarningTarget.User("user-2"), "Spam")));
  }

  [Theory]
  [InlineData("")]
  [InlineData("  ")]
  public void ATargetNeedsAnId(string id)
  {
    Assert.Throws<ArgumentException>(() => WarningTarget.User(id));
    Assert.Throws<ArgumentException>(() => WarningTarget.Report(id));
  }

  [Fact]
  public void BothRepliesAcceptNullIds()
  {
    var admin = Decode<AdminUserWarningResponse>(Warning()).Warning;
    var community = Decode<CommunityWarningResponse>(Warning()).Warning;

    Assert.Equal("warning-1", admin.Id);
    Assert.Null(admin.UserId);
    Assert.Null(admin.CaseId);
    Assert.Null(admin.ReportId);
    Assert.Equal("warning-1", community.Id);
    Assert.Null(community.UserId);
    Assert.Null(community.CaseId);
    Assert.Null(community.CommunityId);
  }

  [Fact]
  public void BothRepliesRejectAMissingFieldOrANullThatIsNotAllowed()
  {
    foreach (var field in Warning().Select(pair => pair.Key))
    {
      var warning = Warning();
      warning.Remove(field);
      Assert.Throws<JsonException>(() => Decode<AdminUserWarningResponse>(warning));
      Assert.Throws<JsonException>(() => Decode<CommunityWarningResponse>(warning.DeepClone().AsObject()));
    }
    foreach (var field in new[] { "id", "reason", "created_at" })
    {
      var warning = Warning();
      warning[field] = null;
      Assert.Throws<JsonException>(() => Decode<AdminUserWarningResponse>(warning));
      Assert.Throws<JsonException>(() => Decode<CommunityWarningResponse>(warning.DeepClone().AsObject()));
    }
  }

  [Theory]
  [InlineData("pending", false, "report-1", "user-1", null, "report-1")]
  [InlineData("pending", false, "report-1", null, null, "report-1")]
  [InlineData("pending", false, null, "user-1", "user-1", null)]
  [InlineData("pending", false, null, null, null, null)]
  [InlineData("actioned", false, "report-1", "user-1", null, null)]
  [InlineData("pending", true, "report-1", "user-1", null, null)]
  public void CommunityRowsWarnThroughTheirReport(
      string status, bool banEvasion, string? reportId, string? userId, string? expectedUser, string? expectedReport)
  {
    var row = new CommunityModerationRow(
        "row", "target", status, null, UserId: userId, ReportId: reportId, HasBanEvasion: banEvasion);

    Assert.Equal(expectedUser, row.WarningTarget?.UserId);
    Assert.Equal(expectedReport, row.WarningTarget?.ReportId);
  }

  private static JsonObject Warning() => JsonNode.Parse("""
      {"id":"warning-1","reason":"Spam","created_at":"2026-06-01T12:30:00.000Z","user_id":null,
       "case_id":null,"report_id":null,"community_id":null,"issued_by_id":null,"public_message":null,
       "revoked_at":null,"revoked_by_id":null}
      """)!.AsObject();

  private static T Decode<T>(JsonObject warning) =>
      new JsonObject { ["warning"] = warning.DeepClone() }.Deserialize<T>(VouchaApiJson.Options)!;

  private static string Json<T>(T body) => JsonSerializer.Serialize(body, VouchaApiJson.Options);
}
