using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

/// <summary>The server sends no appellant for an appeal about an anonymous post.</summary>
public sealed class ModerationAppealNullAppellantTests
{
  private const string ListFixture = "native.moderation.appeals.default";
  private const string DetailFixture = "native.moderation.appeals.detail.default";
  private const string AppealId = "00000000-0000-7000-8000-000000000102";

  [Fact]
  public async Task ModeratorOpensDraftsApprovesDeliversAndResolvesAnAppealWithoutAnAppellant()
  {
    using var handler = new NullAppellantHandler();
    using var http = new HttpClient(handler) { BaseAddress = new("https://api.test") };
    using var viewModel = new ModerationAppealsViewModel(
        new ApiModerationService(new VouchaApiClient(http)),
        new NavigationViewer(true, ["moderator"], IdentityId: "staff-1"));
    var token = TestContext.Current.CancellationToken;

    await viewModel.LoadAsync(token);
    var summary = Assert.Single(viewModel.Summaries);
    Assert.Null(summary.AppellantUserId);
    Assert.Null(summary.Appellant);
    await viewModel.FetchDetailAsync(summary.Id, token);
    Assert.Null(Assert.Single(viewModel.Appeals).StaffContext!.Appellant);
    viewModel.SetDraft(viewModel.Appeals[0], "Human response");
    Assert.True(await viewModel.SaveDraftAsync(viewModel.Appeals[0], token));
    await viewModel.ApproveAsync(viewModel.Appeals[0], token);
    Assert.NotNull(viewModel.Appeals[0].ApprovedAt);
    await viewModel.DeliverAsync(viewModel.Appeals[0], token);
    Assert.NotNull(viewModel.Appeals[0].SentAt);
    await viewModel.ResolveAsync(viewModel.Appeals[0], ModerationAppealAction.Accept, token);

    Assert.Null(viewModel.ErrorMessage);
    Assert.Equal(
        ["GET list", "GET detail", "PATCH detail", "POST approval", "POST delivery", "POST resolution"],
        handler.Calls);
  }

  [Theory]
  [InlineData("appellant_user_id")]
  [InlineData("appellant")]
  public void StaffListRejectsARowThatOmitsAnAppellantField(string field)
  {
    var page = NullAppellantList();
    page["appeals"]![0]!.AsObject().Remove(field);

    Assert.Throws<JsonException>(() =>
        page.Deserialize<StaffModerationAppealListResponse>(VouchaApiJson.Options));
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public void StaffDetailRejectsAResponseThatOmitsAnAppellantField(bool omitFromStaffContext)
  {
    var response = NullAppellantDetail();
    var appeal = response["appeal"]!.AsObject();
    if (omitFromStaffContext) appeal["staff_context"]!.AsObject().Remove("appellant");
    else appeal.Remove("appellant_user_id");

    Assert.Throws<JsonException>(() => response.Deserialize<ModerationAppealResponse>(VouchaApiJson.Options));
  }

  [Fact]
  public void ReencodingKeepsTheNullAppellantFieldsReadable()
  {
    var page = NullAppellantList().Deserialize<StaffModerationAppealListResponse>(VouchaApiJson.Options)!;
    var detail = NullAppellantDetail().Deserialize<ModerationAppealResponse>(VouchaApiJson.Options)!;

    var pageAgain = JsonSerializer.Deserialize<StaffModerationAppealListResponse>(
        JsonSerializer.Serialize(page, VouchaApiJson.Options), VouchaApiJson.Options)!;
    var detailAgain = JsonSerializer.Deserialize<ModerationAppealResponse>(
        JsonSerializer.Serialize(detail, VouchaApiJson.Options), VouchaApiJson.Options)!;

    Assert.Null(Assert.Single(pageAgain.Appeals).Appellant);
    Assert.Null(detailAgain.Appeal.StaffContext!.Appellant);
    Assert.True(detailAgain.Appeal.IsStaffDetail);
  }

  private static JsonNode NullAppellantList()
  {
    var page = JsonNode.Parse(ApiFixtureLoader.LoadResponse(ListFixture))!;
    var row = page["appeals"]![0]!;
    row["appellant_user_id"] = null;
    row["appellant"] = null;
    return page;
  }

  private static JsonNode NullAppellantDetail()
  {
    var response = JsonNode.Parse(ApiFixtureLoader.LoadResponse(DetailFixture))!;
    var appeal = response["appeal"]!;
    appeal["appellant_user_id"] = null;
    appeal["staff_context"]!["appellant"] = null;
    return response;
  }

  /// <summary>Answers each staff appeal request with the state that request would leave.</summary>
  private sealed class NullAppellantHandler : HttpMessageHandler
  {
    private const string Instant = "2026-06-01T13:00:00Z";
    private readonly JsonNode detail = NullAppellantDetail();

    public List<string> Calls { get; } = [];

    protected override Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request, CancellationToken cancellationToken)
    {
      var action = request.RequestUri!.AbsolutePath.Split('/')[^1];
      var name = action switch { "appeals" => "list", AppealId => "detail", _ => action };
      Calls.Add($"{request.Method} {name}");
      var appeal = detail["appeal"]!;
      if (name == "detail" && request.Method == HttpMethod.Patch) appeal["public_response"] = "Human response";
      if (name == "approval") appeal["approved_at"] = Instant;
      if (name == "delivery") appeal["sent_at"] = Instant;
      if (name == "resolution")
      {
        appeal["status"] = "resolved";
        appeal["resolution_action"] = "accept";
        appeal["resolved_at"] = Instant;
      }
      var body = name == "list" ? NullAppellantList() : detail;
      return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
      {
        Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json"),
      });
    }
  }
}
