using System.Net;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Fediverse;

public sealed class FediverseAdministratorTests
{
  [Theory]
  [InlineData(false, HttpStatusCode.OK, "blocked", null)]
  [InlineData(true, HttpStatusCode.Forbidden, "blocked", null)]
  [InlineData(true, HttpStatusCode.OK, "blocked", "Federation blocked")]
  [InlineData(true, HttpStatusCode.OK, "allowed", "Federation allowed")]
  [InlineData(true, HttpStatusCode.OK, "unknown", null)]
  public async Task DecisionIsPrivateAndClearsOnDeparture(bool admin, HttpStatusCode status, string decision, string? expected)
  {
    var detail = ApiFixtureLoader.LoadResponse("native.fediverse.instance.slug");
    var response = JsonNode.Parse(ApiFixtureLoader.LoadResponse("native.fediverse.instance.integration-status"))!;
    response["integration_status"] = decision;
    using var handler = new RecordingHandler([
      new RecordedResponse(detail), new RecordedResponse(detail), new RecordedResponse(response.ToJsonString(), status),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new FediverseInstanceDetailViewModel(new VouchaApiClient(http));
    await model.LoadAsync("social-example", admin, TestContext.Current.CancellationToken);
    Assert.Equal("social.example", model.Name);
    Assert.Null(model.ErrorMessage);
    Assert.Equal(expected, model.IntegrationLabel);
    Assert.Equal(expected is not null, model.HasIntegrationLabel);
    Assert.Equal(admin ? 3 : 2, handler.Requests.Count);
    if (admin)
      Assert.Equal("/api/v1/admin/fediverse/instances/00000000-0000-7000-8000-00000000f001/integration-status", handler.PathAndQuery);
    model.ClearIntegrationStatus();
    Assert.False(model.HasIntegrationLabel);
    Assert.Null(model.IntegrationLabel);
  }
}
