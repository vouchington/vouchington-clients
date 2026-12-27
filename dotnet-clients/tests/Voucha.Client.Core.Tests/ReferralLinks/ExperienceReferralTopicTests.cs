using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.ReferralLinks;

public sealed class ExperienceReferralTopicTests
{
  [Fact]
  public void ExperienceUsesFirstProgramInServerOrder()
  {
    var post = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.experience-referral"), VouchaApiJson.Options)!.Post;
    Assert.Equal("referral-program-1", post.ExperienceReferralProgramId);

    var direct = Assert.Single(post.ExperienceReferralTopics!);
    var unrelated = new ExperienceReferralTopic("topic", "no-program", "card");
    var linked = new ExperienceReferralTopic("topic-2", "card", "card", "program-2", "program-slug");
    Assert.Equal("program-2", (post with { ExperienceReferralTopics = [unrelated, linked, direct] }).ExperienceReferralProgramId);
    Assert.Equal("referral-program-1", (post with { ExperienceReferralTopics = [direct, linked] }).ExperienceReferralProgramId);
    Assert.Null((post with { ExperienceReferralTopics = [unrelated] }).ExperienceReferralProgramId);
    Assert.Null((post with { ExperienceReferralTopics = null }).ExperienceReferralProgramId);
    Assert.Null((post with { DeletedAt = DateTimeOffset.UnixEpoch }).ExperienceReferralProgramId);
    Assert.Null((post with { PlaceholderState = "deleted" }).ExperienceReferralProgramId);
    Assert.Null((post with { PostType = "discussion" }).ExperienceReferralProgramId);
  }
}
