using Microsoft.Maui.Controls;
using Voucha.Client.App.Controls;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Posts;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed partial class PostDetailFocusedPermalinkTests
{
  [Fact]
  public async Task StaleEditShowsTheMutationFailureAndAllowsAnotherEdit()
  {
    PrepareCollapseResources();
    var page = new PostDetailPage();
    var patch = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var failures = new List<string>();
    var opened = 0;

    var saving = page.RunEditAsync(() => PostDetailPage.RunMutationAsync(() => patch.Task, message =>
    {
      failures.Add(message);
      return Task.CompletedTask;
    }));
    await page.RunEditAsync(OpenEditor);
    Assert.Equal(0, opened);
    patch.SetException(new UnauthorizedAccessException("Session changed"));
    await saving;
    Assert.Equal("Session changed", Assert.Single(failures));
    await page.RunEditAsync(OpenEditor);
    Assert.Equal(1, opened);

    Task OpenEditor()
    {
      opened++;
      return Task.CompletedTask;
    }
  }

  [Theory]
  [InlineData("pending", true)]
  [InlineData("in_review", true)]
  [InlineData("approved", false)]
  [InlineData("rejected", false)]
  [InlineData(null, false)]
  [InlineData("pending", false, true)]
  [InlineData("in_review", false, false, "unmoderated")]
  public async Task ReviewLabelFollowsCommentStatusAcrossThreadFocusAndAncestors(
      string? status, bool visible, bool deleted = false, string? placeholder = null)
  {
    PrepareCollapseResources();
    var root = Post("root", null) with { ClearanceStatus = "pending" };
    var parent = Post("parent", root.Id) with
    {
      ClearanceStatus = status,
      DeletedAt = deleted ? DateTimeOffset.UnixEpoch : null,
      PlaceholderState = placeholder,
    };
    var target = parent with { Id = "target", ParentId = parent.Id };
    var service = new ThreadService(new PostResponse(root), Response([parent]), Response([root, parent, target]));
    var binding = new PostDetailPageBinding(new CommentThreadViewModel(service, root.Id, "author"),
        new SessionStore(new(new User("author", "author"))));
    await binding.LoadAsync(target.Id, TestContext.Current.CancellationToken);

    var page = new PostDetailPage { BindingContext = binding };
    var pending = UiLocalization.English.Localize(UiMessageKey.ExtractedCommentsCommentNodeContentPendingReviewF1c45f3f);
    Assert.DoesNotContain(page.GetVisualTreeDescendants().OfType<Label>(), label => label.IsVisible && label.Text == pending);
    var ancestors = Assert.Single(page.GetVisualTreeDescendants().OfType<CollectionView>(),
        view => ReferenceEquals(view.ItemsSource, binding.AncestorRows));
    var ancestor = Assert.IsAssignableFrom<View>(ancestors.ItemTemplate.CreateContent());
    ancestor.BindingContext = Assert.Single(binding.AncestorRows, row => row.Id == parent.Id);
    var thread = CommentCard(binding, Assert.Single(binding.CommentRows, row => row.Id == parent.Id));
    var focus = CommentCard(binding, Assert.Single(binding.CommentRows, row => row.IsFocused));
    foreach (var view in new[] { thread, focus, ancestor })
    {
      var elements = view.GetVisualTreeDescendants().ToList();
      var badges = elements.OfType<Label>().Where(label => label.IsVisible && label.Text == pending);
      if (!visible)
      {
        Assert.Empty(badges);
        continue;
      }
      var badge = Assert.Single(badges);
      if (view == ancestor) continue;
      var body = Assert.Single(elements.OfType<NativeHtmlContentView>());
      Assert.True(body.IsVisible);
      Assert.True(elements.IndexOf(badge) < elements.IndexOf(body));
    }
  }
}
