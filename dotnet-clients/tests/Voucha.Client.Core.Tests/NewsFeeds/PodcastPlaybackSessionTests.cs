using Voucha.Client.Core.NewsFeeds;
using Xunit;

namespace Voucha.Client.Core.Tests.NewsFeeds;

public sealed class PodcastPlaybackSessionTests
{
  [Fact]
  public void SuccessiveReportsShareASessionAndStrictlyIncrease()
  {
    var session = new PodcastPlaybackSession();

    var first = session.NextReport();
    var second = session.NextReport();
    var third = session.NextReport();

    Assert.Equal(first.PlaybackSessionId, second.PlaybackSessionId);
    Assert.Equal(second.PlaybackSessionId, third.PlaybackSessionId);
    Assert.True(first.Sequence >= 0);
    Assert.True(second.Sequence > first.Sequence);
    Assert.True(third.Sequence > second.Sequence);
  }

  [Fact]
  public void EachPlayerHasItsOwnSession()
  {
    var first = new PodcastPlaybackSession().NextReport();
    var second = new PodcastPlaybackSession().NextReport();

    Assert.NotEqual(first.PlaybackSessionId, second.PlaybackSessionId);
  }
}
