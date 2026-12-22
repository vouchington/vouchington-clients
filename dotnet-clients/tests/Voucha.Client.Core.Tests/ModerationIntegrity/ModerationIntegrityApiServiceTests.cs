using Voucha.Client.Core.Api;
using Voucha.Client.Core.ModerationIntegrity;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.ModerationIntegrity;

public sealed class ModerationIntegrityApiServiceTests
{
  [Fact]
  public async Task AllFilterDecodesPendingAndResolvedRowsFromSharedDefaultFixtures()
  {
    var handler = new RecordingHandler([
      new RecordedResponse(ApiFixtureLoader.LoadResponse(
          "native.moderation.report-integrity.default")),
    ]);
    var service = new ApiModerationIntegrityService(new VouchaApiClient(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));

    var reports = await service.FetchReportFlagsAsync(
        IntegrityFlagStatus.All,
        cancellationToken: TestContext.Current.CancellationToken);

    Assert.Equal(2, reports.Results.Count);
    Assert.Contains(reports.Results, flag => flag.Resolution is null);
    Assert.Contains(reports.Results, flag => flag.Resolution == "dismissed");
    Assert.Equal(
        "/api/v1/report-integrity/flags?limit=25",
        handler.Requests[0].PathAndQuery);
  }

  [Fact]
  public async Task TypedMutationMethodsDecodeEverySharedResponseShape()
  {
    var handler = new RecordingHandler([
      new RecordedResponse(ApiFixtureLoader.LoadResponse(
          "native.moderation.report-integrity.resolution.dismissed")),
      new RecordedResponse(ApiFixtureLoader.LoadResponse(
          "native.moderation.report-integrity.penalty")),
    ]);
    var service = new ApiModerationIntegrityService(new VouchaApiClient(
        new HttpClient(handler) { BaseAddress = new Uri("https://api.test") }));
    var token = TestContext.Current.CancellationToken;

    var dismissed = await service.DismissReportFlagAsync("report-flag-1", token);
    var reportPenalty = await service.PenalizeReportersAsync("report-flag-1", token);

    Assert.Equal("dismissed", dismissed.Flag.Resolution);
    Assert.Equal("penalized", reportPenalty.Flag.Resolution);
    Assert.Equal(2, reportPenalty.Penalties.Count);
    Assert.Equal(HttpMethod.Patch, handler.Requests[0].Method);
    Assert.Equal(HttpMethod.Post, handler.Requests[1].Method);
  }

}
