using Voucha.Client.Core.Communities;
using Xunit;

namespace Voucha.Client.Core.Tests.Communities;

public sealed class CommunityRuleTextEditTests
{
  [Fact]
  public void LoadingARuleIsNotAnEditAndAReloadShowsItsNewText()
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", null);
    Assert.Null(edit.Shown);
    edit.Type("Ignored without a rule");

    edit.Load("prompt-1", "First\nSecond");
    edit.Type("First\rSecond");
    edit.Load("prompt-1", "Changed elsewhere");

    Assert.Equal("Changed elsewhere", edit.Shown);
    Assert.Null(edit.Edited);
  }

  [Fact]
  public void AnEditSurvivesReloadsUntilAnotherRuleIsChosen()
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", "Original");
    edit.Type("Mine\rsecond line");

    edit.Load("prompt-1", "Changed elsewhere");
    Assert.Equal("Mine\nsecond line", edit.Shown);
    Assert.Equal("Mine\nsecond line", edit.Edited);

    edit.Load("prompt-2", "Another rule");
    Assert.Null(edit.Edited);
    Assert.Equal("Another rule", edit.Shown);
  }

  [Fact]
  public void ARuleThatLeavesTheListDropsItsEdit()
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", "Original");
    edit.Type("Mine");

    edit.Load("prompt-1", null);
    edit.Load("prompt-1", "Original");

    Assert.Null(edit.Edited);
  }

  [Fact]
  public void AnUndoneEditIsNeverSentBackOverALaterChange()
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", "Original");
    edit.Type("Half typed");
    edit.Type("Original");

    edit.Load("prompt-1", "Changed elsewhere");

    Assert.Null(edit.Edited);
    Assert.Equal("Changed elsewhere", edit.Shown);
  }

  [Theory]
  [InlineData("Newer text")]
  [InlineData("Original")]
  public void TextTypedWhileASaveIsPendingSurvivesIt(string newer)
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", "Original");
    edit.Type("Sent");
    var sent = edit.Edited;
    edit.Writing();

    edit.Type(newer);
    edit.Load("prompt-1", sent);

    Assert.Equal(newer, edit.Edited);
  }

  [Fact]
  public void LoadingTheSentTextSettlesItSoItIsNotSentAgain()
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", "Original");
    edit.Type("  Sent  ");
    edit.Writing();

    edit.Load("prompt-1", "Sent");

    Assert.Null(edit.Edited);
  }

  [Fact]
  public void AnEarlierWriteFinishingLeavesALaterWritesTextMarked()
  {
    var edit = new CommunityRuleTextEdit();
    edit.Load("prompt-1", "Original");
    edit.Type("First");
    var finishFirst = edit.Writing();
    edit.Type("Second");
    edit.Writing();

    finishFirst();
    edit.Type("Original");
    edit.Load("prompt-1", "Second");

    Assert.Equal("Original", edit.Edited);
  }
}
