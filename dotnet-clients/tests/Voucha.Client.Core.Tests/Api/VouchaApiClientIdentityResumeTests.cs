using Voucha.Client.Core.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Api;

public sealed partial class VouchaApiClientTests
{
  [Fact]
  public async Task IdentityResumePostsWithoutInputAndReadsTheVerificationLocation()
  {
    var (client, handler) = CreateClient("native.my.identity-verification.session-url");
    var response = await client.ResumeIdentityVerificationAsync(1, TestContext.Current.CancellationToken);

    AssertRequest(handler, HttpMethod.Post, "/api/v1/my/identity-verification/session-url");
    Assert.Null(handler.RequestBody);
    Assert.Equal(new Uri("https://verify.stripe.com/vs_test"), response.Url);
  }
}
