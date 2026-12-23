using Microsoft.Maui.Controls;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class CommunityRuleSimulationPageTests
{
  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AnUpdateWithAClearedBoxIsRefusedAndKeepsTheResult(bool picks)
  {
    var (handler, model, page) = await MountAsync();
    using var owned = model;
    var id = Find<Entry>(page, "community-agent-prompt-id");
    id.Text = "prompt-1";
    Find<Button>(page, "community-rule-simulation-run").SendClicked();
    await WaitAsync(() => Texts(page).Contains(NoMatches));
    var editor = Find<Editor>(page, "community-agent-prompt-text-editor");
    var picker = Find<Picker>(page, "community-agent-prompt-action-picker");
    var required = Find<Label>(page, "community-agent-prompt-text-required");
    if (picks) picker.SelectedIndex = 2;
    var picked = picker.SelectedIndex;
    editor.Text = string.Empty;
    Assert.False(required.IsVisible);

    Find<Button>(page, "community-agent-prompt-update").SendClicked();

    Assert.True(required.IsVisible);
    Assert.Equal("Prompt is required", required.Text);
    Assert.Empty(handler.Updates);
    Assert.Equal(string.Empty, editor.Text);
    Assert.Equal(picked, picker.SelectedIndex);
    Assert.NotNull(model.RuleSimulation);
    Assert.Contains(NoMatches, Texts(page));

    editor.Text = "Mine";
    Assert.False(required.IsVisible);
    editor.Text = string.Empty;
    Find<Button>(page, "community-agent-prompt-update").SendClicked();
    Assert.True(required.IsVisible);
    id.Text = "prompt-2";
    Assert.False(required.IsVisible);
  }
}
