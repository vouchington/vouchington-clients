using Voucha.Client.Core.Api;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.Core.Tests;

/// <summary>
/// Feed rows and thread authors name a named account, one with only a display name, one without any name,
/// one missing from the response and an anonymous post, never by ID.
/// </summary>
public sealed class AccountNameScreensTests
{
  [Theory]
  [InlineData("named", "Review by testuser")]
  [InlineData("display", "Review by Display Name")]
  [InlineData("unnamed", "Review")]
  [InlineData("deleted", "Review")]
  [InlineData("anonymous", "Review")]
  public void FeedRowsNameTheAuthorOrNoOne(string account, string expected)
  {
    var row = PostRows.From(ByAccount(account), null, null, null);

    Assert.Equal(expected, row.Subtitle);
  }

  [Theory]
  [InlineData("named", "testuser")]
  [InlineData("display", "Display Name")]
  [InlineData("unnamed", "Deleted user")]
  [InlineData("deleted", "[deleted]")]
  [InlineData("anonymous", "Anonymous")]
  public void ThreadRowsNameTheAuthor(string account, string expected)
  {
    var row = new CommentThreadRow(ByAccount(account), 1, false, false);

    Assert.Equal(expected, row.Author);
  }

  private static Post ByAccount(string account) =>
      new(
          "post-1",
          "review",
          "Title",
          "Body",
          account == "anonymous" ? null : "user-9",
          IsAnonymous: account == "anonymous",
          CreatedBy: account switch
          {
            "named" => new User("user-9", "testuser"),
            "display" => new User("user-9", null, DisplayAccount: new("Display Name")),
            "unnamed" => new User("user-9", null),
            _ => null,
          });
}
