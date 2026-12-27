using System.Text.Json;
using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.Core.Tests.Api;
using Voucha.Client.Core.Tests.Posts;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Fact]
  public async Task ReviewEditorShowsSavedSelectionsAlongsideTheBodyOnlyForTheAuthor()
  {
    AccountTypeAuthorRenderingTests.InstallPageResources();
    using var stub = new ReviewExperienceStub();
    using var http = new HttpClient(stub) { BaseAddress = new Uri("https://api.test") };
    var api = new VouchaApiClient(http);
    var review = JsonSerializer.Deserialize<PostResponse>(
        ApiFixtureLoader.LoadResponse("native.posts.review-editable-experiences"), VouchaApiJson.Options)!;
    var reads = new ThreadService(review, Response([]), Response([]));
    var model = new CommentThreadViewModel(reads, stub.Service(), review.Post.Id, "user-1");
    await model.LoadAsync(TestContext.Current.CancellationToken);
    var picker = model.BeginReviewEdit(review.Post.Id, stub, UiLocalization.English)!;
    var dialog = new NativeMarkdownEditorDialog("Edit", "Save", review.Post.Markdown!, api, picker);
    var controls = dialog.GetVisualTreeDescendants();
    Assert.Equal(review.Post.Markdown, Assert.Single(controls.OfType<NativeMarkdownEditorView>()).Markdown);
    var view = Assert.Single(controls.OfType<ReviewExperiencePickerView>());
    var box = Assert.Single(view.GetVisualTreeDescendants().OfType<CheckBox>());
    Assert.True(box.IsChecked);
    box.IsChecked = false;
    Assert.False(Assert.Single(picker.Choices).IsSelected);

    var plain = new NativeMarkdownEditorDialog("Edit", "Save", "Comment", api, null);
    Assert.Empty(plain.GetVisualTreeDescendants().OfType<ReviewExperiencePickerView>());
  }
}
