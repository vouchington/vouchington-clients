using Voucha.Client.Core.Api;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Moderation;

public sealed class StaffClassifierTests
{
  [Fact]
  public async Task ClassifiersAppendByOpaqueCursorAndDisplayMissingPrompt()
  {
    using var handler = new RecordingHandler([
      new RecordedResponse("""
          {"results":[{"id":"first","slug":"classifier-one","active_prompt_version":null}],
           "page_info":{"has_next_page":true,"end_cursor":"a+b/c="}}
          """),
      new RecordedResponse(ApiFixtureLoader.LoadResponse("engineering.admin.classifiers.list")),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    using var staff = new ModerationAppealsViewModel(service, new NavigationViewer(true, ["moderator"]), classifierService: service);
    var list = Assert.IsType<ModerationViewModel>(staff.Classifiers);
    await list.LoadAsync(TestContext.Current.CancellationToken);
    Assert.True(list.HasMore);
    await list.LoadMoreAsync(TestContext.Current.CancellationToken);
    Assert.False(list.HasMore);
    Assert.Equal(["classifier-one", "post-topic"], list.Items.Select(i => i.Title));
    Assert.Equal(["No active prompt for this classifier.", "fixture-model"], list.Items.Select(i => i.Detail));
    Assert.Equal("/api/v1/admin/classifiers?limit=25", handler.Requests[0].PathAndQuery);
    Assert.Contains("after=a%2Bb%2Fc%3D", handler.Requests[1].PathAndQuery, StringComparison.OrdinalIgnoreCase);
  }

  [Theory]
  [InlineData(false, "administrator")]
  [InlineData(true, "developer")]
  public void ClassifiersAreNotAvailableWithoutStaffAccess(bool signedIn, string role)
  {
    using var handler = new RecordingHandler("{}");
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    var service = new ApiModerationService(new VouchaApiClient(http));
    using var model = new ModerationAppealsViewModel(service, new NavigationViewer(signedIn, [role]), classifierService: service);
    Assert.Null(model.Classifiers);
    Assert.Empty(handler.Requests);
  }
}
