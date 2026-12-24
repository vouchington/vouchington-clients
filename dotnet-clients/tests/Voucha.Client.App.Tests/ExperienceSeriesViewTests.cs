using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.ExperienceSeries;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ExperienceSeriesViewTests
{
  [Fact]
  public void LinksOfferEveryEntryButTheCurrentOneAndHideWhenEmpty()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var view = new ExperienceSeriesLinksView();
    Assert.False(view.IsVisible);

    view.Rows =
    [
      new("post-1", "/experiences/post-1", UiText.UserContent("Current"), null, true, UiLocalization.English),
      new("post-2", "/experiences/post-2", UiText.UserContent("Later"), null, false, UiLocalization.English),
    ];

    Assert.True(view.IsVisible);
    Assert.Equal("Later", Assert.Single(view.Children.OfType<Button>()).Text);
    Assert.Contains(view.Children.OfType<Label>(), label => label.Text == "Current");
  }
}
