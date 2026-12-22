using Voucha.Client.Core.Communities;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityRuleActionPickTests
{
  [Fact]
  public void LoadingARuleIsNotAPickAndAReloadShowsItsNewAction()
  {
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", null);
    Assert.Null(pick.Shown);

    pick.Load("prompt-1", "record_only");
    pick.Load("prompt-1", "unpublish");

    Assert.Equal("unpublish", pick.Shown);
    Assert.Null(pick.Picked);
  }

  [Fact]
  public void UnsavedPickSurvivesReloadsUntilAnotherRuleIsTyped()
  {
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", "record_only");
    pick.Pick("review_queue");

    pick.Load("prompt-1", "unpublish");
    Assert.Equal("review_queue", pick.Shown);
    Assert.Equal("review_queue", pick.Picked);

    // A list that no longer holds the rule shows nothing, so nothing is sent.
    pick.Load("prompt-1", null);
    Assert.Null(pick.Picked);
    pick.Load("prompt-1", "unpublish");
    Assert.Equal("review_queue", pick.Picked);

    pick.Load("prompt-2", "record_only");
    Assert.Null(pick.Picked);
    Assert.Equal("record_only", pick.Shown);
  }

  [Theory]
  [InlineData("hold")]
  [InlineData(null)]
  public void PickingAnUnknownActionLeavesNothingUnsaved(string? picked)
  {
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", "record_only");
    pick.Pick("unpublish");

    pick.Pick(picked);

    Assert.Null(pick.Picked);
    Assert.Equal("record_only", pick.Shown);
  }

  [Fact]
  public void ReturningToTheLoadedActionWhileASaveIsPendingSurvivesIt()
  {
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", "record_only");
    pick.Pick("unpublish");
    var sent = pick.Picked;

    pick.Pick("record_only");
    pick.Load("prompt-1", "unpublish");
    pick.Saved("prompt-1", sent);

    Assert.Equal("record_only", pick.Shown);
    Assert.Equal("record_only", pick.Picked);
  }

  [Fact]
  public void SavingOneRuleKeepsTheSamePickOnAnother()
  {
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", "record_only");
    pick.Pick("unpublish");
    pick.Load("prompt-2", "record_only");
    pick.Pick("unpublish");

    pick.Saved("prompt-1", "unpublish");

    Assert.Equal("unpublish", pick.Picked);
  }

  [Fact]
  public void SavingClearsThePickThatWasSentButNotALaterOne()
  {
    var pick = new CommunityRuleActionPick();
    pick.Load("prompt-1", "record_only");
    pick.Pick("unpublish");

    pick.Saved("prompt-1", "review_queue");
    Assert.Equal("unpublish", pick.Picked);

    pick.Saved("prompt-1", "unpublish");
    Assert.Null(pick.Picked);
  }
}
