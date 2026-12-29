using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityReportExcerptTests
{
  [Theory]
  [InlineData("Preview", true, "/post/slug#comment-42", true, true)]
  [InlineData("Preview", true, null, true, false)]
  [InlineData("Complete", false, "/post/slug", true, false)]
  [InlineData(" ", true, "/post/slug", false, false)]
  [InlineData(null, true, "/post/slug", false, false)]
  public void OnlyTruncatedExcerptsWithDestinationsCanOpen(
      string? text, bool truncated, string? path, bool visible, bool canOpen)
  {
    var target = new AuthoredContentText("comment", "Title")
    {
      Preview = text is null ? null : new AuthoredContentPreview(text, truncated, "en", null),
    };
    var row = new CommunityModerationRow("report", "Comment", "pending", null, target, TargetPath: path);

    Assert.Equal(text, row.Excerpt);
    Assert.Equal(visible, row.HasExcerpt);
    Assert.Equal(canOpen, row.CanOpenExcerpt);
  }
}
