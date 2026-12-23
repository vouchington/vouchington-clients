using Voucha.Client.Core.Api;
using Voucha.Client.Core.ReferralLinks;
using Xunit;

namespace Voucha.Client.Core.Tests.ReferralLinks;

public sealed partial class ReferralLinksViewModelTests
{
  [Theory]
  [InlineData("named", "testuser")]
  [InlineData("display", "Display Name")]
  [InlineData("unnamed", "Deleted user")]
  [InlineData("missing", "")]
  public async Task FeedRowsNameTheOwnerOnTheFirstAndLaterPages(string owner, string expected)
  {
    var users = new Dictionary<string, ReferralLinkFeedUser>(StringComparer.Ordinal)
    {
      ["named"] = new("named", "testuser", "Ignored"),
      ["display"] = new("display", null, "Display Name"),
      ["unnamed"] = new("unnamed", null),
    };
    ReferralLinkFeedResponse Page(string id, PageInfo pageInfo) => new(
        [new ReferralLinkFeedItem(id, owner, "program-1", "Program", "program", "https://example.com/ref", id)],
        users,
        pageInfo);
    var viewModel = new ReferralLinksViewModel(new RecordingReferralLinksService
    {
      FetchFeed = request => Task.FromResult(request.After is null
          ? Page("first", new PageInfo("later", true, null))
          : Page("second", new PageInfo(null, false, null))),
    });

    await viewModel.LoadFeedAsync(cancellationToken: TestContext.Current.CancellationToken);
    await viewModel.LoadMoreFeedAsync(TestContext.Current.CancellationToken);

    Assert.Equal([expected, expected], viewModel.Items.Select(item => item.Detail));
  }
}
