using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityRuleTextViewTests
{
  [Fact]
  public void ShowsTheRuleTextAndSendsOnlyWhatWasTyped()
  {
    var view = CreateView();
    var editor = Assert.Single(view.Children.OfType<Editor>());

    view.ShowRule("prompt-1", "Original");
    Assert.True(view.IsVisible);
    Assert.Equal("Original", editor.Text);
    Assert.Null(view.Edit.Edited);
    view.ShowRule("prompt-1", "Changed elsewhere");
    Assert.Equal("Changed elsewhere", editor.Text);
    Assert.Null(view.Edit.Edited);

    editor.Text = "Mine";
    view.ShowRule("prompt-1", "Changed again");
    Assert.Equal("Mine", editor.Text);
    Assert.Equal("Mine", view.Edit.Edited);
  }

  [Fact]
  public void HidesAndDropsTheEditWithoutAnEditableRule()
  {
    var view = CreateView();
    var editor = Assert.Single(view.Children.OfType<Editor>());
    view.ShowRule("prompt-1", "Original");
    editor.Text = "Mine";

    view.ShowRule("prompt-1", null);

    Assert.False(view.IsVisible);
    Assert.Null(view.Edit.Edited);
    view.ShowRule("prompt-1", "Original");
    Assert.Equal("Original", editor.Text);
  }

  [Fact]
  public void ShowsTheSavedTextOnceItsSaveSucceeds()
  {
    var view = CreateView();
    var editor = Assert.Single(view.Children.OfType<Editor>());
    view.ShowRule("prompt-1", "Original");
    editor.Text = "  Mine  ";
    var finish = view.Edit.Writing();
    view.ShowRule("prompt-1", "Mine");

    finish(true);

    Assert.Equal("Mine", editor.Text);
    Assert.Null(view.Edit.Edited);
  }

  private static CommunityRuleTextView CreateView()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
    return new CommunityRuleTextView("rule-text");
  }
}
