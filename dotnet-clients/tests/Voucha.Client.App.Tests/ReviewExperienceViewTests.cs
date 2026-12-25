using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Tests.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class ReviewExperienceViewTests
{
  [Fact]
  public async Task PickerLoadsOnRequestAndChecksTheChosenExperience()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var stub = new ReviewExperienceStub();
    stub.Page(ReviewExperienceStub.Feed("c1", ("mine", false)));
    var picker = stub.Picker();
    var view = new ReviewExperiencePickerView(picker);
    Assert.Empty(view.GetVisualTreeDescendants().OfType<CheckBox>());

    ((IButtonController)Assert.Single(view.Children.OfType<Button>())).SendClicked();
    await Task.Yield();
    var box = Assert.Single(view.GetVisualTreeDescendants().OfType<CheckBox>());
    box.IsChecked = true;

    Assert.Equal(["mine"], picker.SubmittedIds);
    Assert.Contains(view.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Title mine");
    Assert.Single(view.Children.OfType<Button>());
  }

  [Fact]
  public void LinkedExperiencesListEachLinkAndItsSeries()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var rows = ReviewLinkedExperienceRow.From(
        [new("e1", "Applied", SeriesPreview: [new("e3", "Followed up")])], UiLocalization.English);

    var view = new ReviewLinkedExperiencesView(rows);

    Assert.Equal(
        ["Applied", "Followed up"],
        view.GetVisualTreeDescendants().OfType<Button>().Select(button => button.Text));
  }
}
