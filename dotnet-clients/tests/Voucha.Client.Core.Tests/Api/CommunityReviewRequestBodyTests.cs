using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed class CommunityReviewRequestBodyTests
{
  [Fact]
  public async Task ApprovingAPostSendsTheStaffReasonCodeAndNoText()
  {
    var body = await SendAsync((service, token) =>
        service.ReviewPostAsync("community-1", "post-1", ReviewCommunityPostRequest.Approve("v1"), token));

    Assert.Equal("""{"status":"approved","reason_code":"staff_approved","review_version":"v1"}""", body);
  }

  [Fact]
  public async Task PlatformStaffRejectingSendTheTypedTextOnlyAsThePrivateNote()
  {
    var body = await RejectAsync(CommunityPostRejection.StaffNote("spam"));

    Assert.Equal("""{"status":"rejected","reason_code":"staff_rejected","private_note":"spam"}""", body);
  }

  [Fact]
  public async Task ACommunityModeratorRejectingSendsTheTypedTextOnlyAsTheReason()
  {
    var body = await RejectAsync(CommunityPostRejection.ModeratorReason("spam", "v1"));

    Assert.Equal("""{"status":"rejected","reason_code":"staff_rejected","reason":"spam","review_version":"v1"}""", body);
  }

  [Theory]
  [InlineData(null)]
  [InlineData("   ")]
  public async Task RejectingAPostWithoutATypedTextSendsNoText(string? text)
  {
    var expected = """{"status":"rejected","reason_code":"staff_rejected"}""";

    Assert.Equal(expected, await RejectAsync(CommunityPostRejection.StaffNote(text)));
    Assert.Equal("""{"status":"rejected","reason_code":"staff_rejected","review_version":"v1"}""",
        await RejectAsync(CommunityPostRejection.ModeratorReason(text, "v1")));
  }

  [Fact]
  public async Task ReviewingAnApplicationSendsNoReasonCodeOrPrivateNote()
  {
    var body = await SendAsync((service, token) =>
        service.ReviewApplicationAsync(
            "community-1",
            "application-1",
            new UpdateCommunityPostReviewRequest("rejected", "spam"),
            token));

    Assert.Equal("""{"status":"rejected","reason":"spam"}""", body);
  }

  private static Task<string?> RejectAsync(CommunityPostRejection rejection) =>
      SendAsync((service, token) =>
          service.ReviewPostAsync("community-1", "post-1", ReviewCommunityPostRequest.Reject(rejection), token));

  private static async Task<string?> SendAsync(Func<ApiCommunitiesService, CancellationToken, Task> send)
  {
    var handler = new RecordingHandler("{}");
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    await send(new ApiCommunitiesService(new VouchaApiClient(http)), TestContext.Current.CancellationToken);
    return handler.RequestBody;
  }
}
