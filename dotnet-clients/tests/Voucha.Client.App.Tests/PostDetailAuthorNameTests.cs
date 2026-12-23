using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed class PostDetailAuthorNameTests
{
  [Theory]
  [InlineData("named", 0, "testuser")]
  [InlineData("unnamed", 0, "Deleted user")]
  [InlineData("deleted", 0, "Unknown")]
  [InlineData("deleted", 1, "[deleted]")]
  [InlineData("anonymous", 0, "Anonymous")]
  public void AuthorTextNeverShowsAnAccountId(string account, int depth, string expected)
  {
    var post = new Post(
        "post-1",
        "discussion",
        "Title",
        "Body",
        account == "anonymous" ? null : "user-9",
        IsAnonymous: account == "anonymous",
        CreatedBy: account switch
        {
          "named" => new User("user-9", "testuser"),
          "unnamed" => new User("user-9", null),
          _ => null,
        });

    var row = new PostDetailPageRow(
        post, "discussion", "post-1", depth, false, false, false, false, false, false, false,
        false, false, false, false, false, false, null, null, null, null, UiLocalization.English);

    Assert.Equal(expected, row.AuthorText);
  }
}
