using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed partial class CommunityModlogPostTests
{
  [Fact]
  public async Task AReinstateThatReturnsThePostToTheQueueDoesNotReportItReinstated()
  {
    var offered = Page([new("row", Post: """{"reinstate_source_key":"source-1"}""")]);
    var (model, _) = await LoadAsync(
        offered, new("""{"applied_action":true,"returned_to_queue":true}"""), new(Page([new("row")])));

    Assert.True(await model.ReinstateModlogPostAsync("row", TestContext.Current.CancellationToken));

    Assert.True(model.ModlogReinstate.ReturnedToQueue);
    Assert.Equal("Returned to the approval queue", Text(model.ModlogReinstate.Result));
  }
}
