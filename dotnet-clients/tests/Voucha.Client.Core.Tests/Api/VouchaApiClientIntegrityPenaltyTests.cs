using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class VouchaApiClientIntegrityPenaltyTests
{
  [Fact]
  public async Task PenaltyMethodsUseScopedListAndExactMutationRoutes()
  {
    var handler = new RecordingHandler([
      new RecordedResponse(ApiFixtureLoader.LoadResponse("native.moderation.report-integrity.penalties.default")),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("native.moderation.report-integrity.penalties.get")),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("native.moderation.report-integrity.penalties.revoke")),
    ]);
    var client = new VouchaApiClient(new HttpClient(handler) { BaseAddress = new("https://api.test") });
    var token = TestContext.Current.CancellationToken;

    await client.FetchReportIntegrityPenaltiesAsync(
        IntegrityPenaltyStatus.All, "cursor-r", 12, "user-r", "flag-r", token);
    await client.FetchReportIntegrityPenaltyAsync("penalty-r", token);
    var report = await client.RevokeReportIntegrityPenaltyAsync("penalty-r", token);

    Assert.Equal("/api/v1/report-integrity/penalties?after=cursor-r&limit=12&source_flag_id=flag-r&user_id=user-r", handler.Requests[0].PathAndQuery);
    Assert.Equal("/api/v1/report-integrity/penalties/penalty-r", handler.Requests[1].PathAndQuery);
    Assert.Equal(HttpMethod.Delete, handler.Requests[2].Method);
    Assert.NotNull(report.Penalty.RevokedAt);
  }
}
