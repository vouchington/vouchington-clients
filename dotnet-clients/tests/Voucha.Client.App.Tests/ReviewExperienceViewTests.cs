using System.Text.Json;
using Microsoft.Maui;
using Microsoft.Maui.Controls;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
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

    var load = Assert.Single(view.Children.OfType<Button>());
    ((IButtonController)load).SendClicked();
    await Task.Yield();
    var box = Assert.Single(view.GetVisualTreeDescendants().OfType<CheckBox>());
    box.IsChecked = true;

    Assert.Equal(["mine"], picker.SubmittedIds);
    Assert.Contains(view.GetVisualTreeDescendants().OfType<Label>(), label => label.Text == "Title mine");
    Assert.Same(box, Assert.Single(view.GetVisualTreeDescendants().OfType<CheckBox>()));
    Assert.Same(load, Assert.Single(view.Children.OfType<Button>()));

    stub.Page(ReviewExperienceStub.Feed(null, ("mine", false), ("next", false)));
    ((IButtonController)load).SendClicked();
    await Task.Yield();
    var boxes = view.GetVisualTreeDescendants().OfType<CheckBox>().ToArray();
    Assert.Equal(2, boxes.Length);
    Assert.Same(box, boxes[0]);
    Assert.True(box.IsChecked);
    Assert.False(load.IsVisible);
  }

  [Fact]
  public async Task CheckingTheSecondRowUpdatesTheLimitWithoutMovingEitherControl()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var stub = new ReviewExperienceStub
    {
      Limits = """{"post_images_max":20,"review_experience_links_max_items":1,"copyright_claimant_targets_max":20,"follower_distribution_recipients_max":100}""",
    };
    stub.Page(ReviewExperienceStub.Feed("c1", ("one", false), ("two", false)));
    var picker = stub.Picker();
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    var view = new ReviewExperiencePickerView(picker);
    var boxes = view.GetVisualTreeDescendants().OfType<CheckBox>().ToArray();
    var load = Assert.Single(view.Children.OfType<Button>());

    boxes[1].IsChecked = true;

    Assert.False(boxes[0].IsEnabled);
    Assert.True(boxes[1].IsEnabled);
    Assert.Equal(boxes, view.GetVisualTreeDescendants().OfType<CheckBox>());
    Assert.Same(load, Assert.Single(view.Children.OfType<Button>()));
    picker.SetSelected("two", false);
    Assert.False(boxes[1].IsChecked);
    Assert.True(boxes[0].IsEnabled);
    Assert.Null(picker.SubmittedIds);
  }

  [Fact]
  public async Task AccountChangeRemovesCheckedRowsAndOffersAFreshLoad()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var stub = new ReviewExperienceStub();
    stub.Page(ReviewExperienceStub.Feed(null, ("mine", false)));
    var picker = stub.Picker();
    var view = new ReviewExperiencePickerView(picker);
    picker.AttachSession();
    await picker.LoadMoreAsync(TestContext.Current.CancellationToken);
    var box = Assert.Single(view.GetVisualTreeDescendants().OfType<CheckBox>());
    box.IsChecked = true;

    stub.Current = new(new User("user-1", "updated"));
    Assert.Same(box, Assert.Single(view.GetVisualTreeDescendants().OfType<CheckBox>()));
    Assert.True(box.IsChecked);
    stub.Current = new(new User("user-2", "other"));

    Assert.Empty(view.GetVisualTreeDescendants().OfType<CheckBox>());
    Assert.Null(picker.SubmittedIds);
    Assert.True(Assert.Single(view.Children.OfType<Button>()).IsVisible);
    picker.DetachSession();
    Assert.False(stub.HasListener);
    stub.Current = SessionSnapshot.Anonymous;
    picker.AttachSession();
    Assert.False(view.IsVisible);
    picker.DetachSession();
  }

  [Fact]
  public void LinkedExperiencesListEachLinkAndItsSeries()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    var response = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.review-linked-experiences"), VouchaApiJson.Options)!;
    var rows = ReviewLinkedExperienceRow.From(response.ReviewLinkedExperiences!, UiLocalization.English);

    var view = new ReviewLinkedExperiencesView(rows);

    var buttons = view.GetVisualTreeDescendants().OfType<Button>().ToArray();
    var untitled = UiLocalization.English.Localize(UiMessageKey.ExtractedPostsReviewLinkedExperiencesUntitled);
    Assert.Equal(["Applied", "Followed up", untitled], buttons.Select(button => button.Text));
    Assert.Equal(FlowDirection.RightToLeft, buttons[2].FlowDirection);
  }
}
