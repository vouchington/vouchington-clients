using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class CommunityRuleActionViewTests
{
  [Theory]
  [InlineData("record_only")]
  [InlineData("review_queue")]
  [InlineData("unpublish")]
  public void SelectsTheRuleActionAndDescribesIt(string action)
  {
    ConfigureResources();
    var view = new CommunityRuleActionView("rule-action");

    view.Show(action);

    Assert.True(view.IsVisible);
    Assert.Equal(action, view.SelectedAction);
    Assert.Equal(3, Assert.Single(view.Children.OfType<Picker>()).ItemsSource.Count);
    Assert.Equal(UiCopy.Localize(CommunityRuleActions.DescriptionKey(action)!.Value),
        Assert.Single(view.Children.OfType<Label>(), label => label.AutomationId == "rule-action-description").Text);
  }

  [Fact]
  public void ListsAnUnknownActionByItsRawValueWithoutOfferingToSendIt()
  {
    ConfigureResources();
    var view = new CommunityRuleActionView("rule-action");

    view.Show("hold");

    var picker = Assert.Single(view.Children.OfType<Picker>());
    Assert.Equal(["Record only", "Send to review queue", "Unpublish", "hold"], picker.ItemsSource.Cast<string>());
    Assert.Equal(3, picker.SelectedIndex);
    Assert.Null(view.SelectedAction);
    picker.SelectedIndex = 2;
    Assert.Equal("unpublish", view.SelectedAction);
  }

  [Fact]
  public void HidesWithoutARule()
  {
    ConfigureResources();
    var view = new CommunityRuleActionView("rule-action");

    view.Show(null);

    Assert.False(view.IsVisible);
    Assert.Null(view.SelectedAction);
  }

  private static void ConfigureResources()
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    UiCopy.UseLocalization(UiLocalization.English);
    _ = new Application();
    foreach (var key in UiMessageKey.All)
      Application.Current!.Resources[key.Value] = UiLocalization.English.Localize(key);
  }
}
