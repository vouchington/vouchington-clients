using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Tests.Posts;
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
      new("post-1", "/experience/post-1", UiText.UserContent("Current"), null, true, UiLocalization.English),
      new("post-2", "/experience/post-2", UiText.UserContent("Later"), null, false, UiLocalization.English),
    ];

    Assert.True(view.IsVisible);
    Assert.Equal("Later", Assert.Single(view.Children.OfType<Button>()).Text);
    Assert.Contains(view.Children.OfType<Label>(), label => label.Text == "Current");
  }

  [Fact]
  public void FollowedTitlesUseTheAuthoredDirectionAndResetWhenReused()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var store = new ReviewExperienceStub();
    using var http = new HttpClient(store) { BaseAddress = new Uri("https://api.test") };
    using var model = new ExperienceSeriesRelationshipsViewModel(new VouchaApiClient(http), store);
    var view = new ExperienceSeriesRelationshipsView(model);
    var rows = Assert.Single(view.Children.OfType<VerticalStackLayout>());
    var row = Assert.IsType<VerticalStackLayout>(BindableLayout.GetItemTemplate(rows).CreateContent());
    row.BindingContext = new ExperienceSeriesRelationshipRow(new("id", "البداية", "ar"), 1, true, UiLocalization.English);
    var title = Assert.Single(row.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "البداية");
    Assert.Equal(FlowDirection.RightToLeft, title.FlowDirection);

    row.BindingContext = new ExperienceSeriesRelationshipRow(new("id", "Start", "en"), 1, true, UiLocalization.English);
    Assert.Equal(FlowDirection.LeftToRight, title.FlowDirection);
    row.BindingContext = new ExperienceSeriesRelationshipRow(new("id", "No language"), 1, true, UiLocalization.English);
    Assert.Equal(FlowDirection.MatchParent, title.FlowDirection);
  }
}
