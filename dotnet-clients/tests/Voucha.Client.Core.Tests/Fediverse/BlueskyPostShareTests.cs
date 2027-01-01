using System.Globalization;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Fediverse;
using Voucha.Client.Core.Navigation;
using Xunit;

namespace Voucha.Client.Core.Tests.Fediverse;

public sealed class BlueskyPostShareTests
{
  private static readonly NavigationViewer Viewer = new(true, [], new Dictionary<string, bool> { ["fediverse"] = true }, "author");
  private static readonly Uri Web = new("https://web.test/");
  private static readonly Post Root = new("original", "discussion", "Post", null, "author", "everyone", "approved", Privacy: "public");

  [Fact]
  public void ShareRequiresApprovedPublicRootAndEnabledSignedInViewer()
  {
    Assert.Null(BlueskyPostShare.Compose(Root, null, Viewer with { IsAuthenticated = false }, Web));
    Assert.Null(BlueskyPostShare.Compose(Root, null, Viewer with { FeatureFlags = null }, Web));
    Assert.Null(BlueskyPostShare.Compose(Root, "pending_approval", Viewer, Web));
    foreach (var post in new[]
    {
      Root with { PostType = "comment" }, Root with { Privacy = "private" }, Root with { Broadcast = "users" },
      Root with { ClearanceStatus = "rejected" }, Root with { DeletedAt = DateTimeOffset.UnixEpoch },
      Root with { PlaceholderState = "deleted" }, Root with { ParentId = "parent" }, Root with { Slug = ".." },
      Root with { Slug = new string('a', 300) },
    })
      Assert.Null(BlueskyPostShare.Compose(post, null, Viewer, Web));
  }

  [Fact]
  public void KeepsTheWholeLinkWithoutSplittingCombiningCharactersOrEmoji()
  {
    const string emoji = "👩🏽‍💻";
    var longTitle = string.Concat(Enumerable.Repeat(emoji, 310));
    var post = Root with { Title = longTitle, Slug = "safe-name", PostType = "blog_post" };
    var url = Assert.IsType<Uri>(BlueskyPostShare.Compose(post, null, Viewer, Web));
    var draft = Uri.UnescapeDataString(url.Query["?text=".Length..]);
    Assert.Equal(300, new StringInfo(draft).LengthInTextElements);
    Assert.EndsWith(emoji + "…\n\nhttps://web.test/blog-post/safe-name", draft);
    var linkOnly = Assert.IsType<Uri>(BlueskyPostShare.Compose(Root with { Title = null }, null, Viewer, Web));
    Assert.Equal("https://web.test/discussion/original", Uri.UnescapeDataString(linkOnly.Query["?text=".Length..]));
  }
}
