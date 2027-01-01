using Microsoft.Extensions.DependencyInjection;
using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.NewsFeeds;
using Voucha.Client.Core.Posts;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Friends;
using Voucha.Client.Core.Profiles;
using Voucha.Client.Core.Topics;

namespace Voucha.Client.App.Pages;

public partial class ProfilePage
{
  private async void OnSharedFeedClicked(object? sender, EventArgs e)
  {
    if (viewModel.SharedFeed is { } feed)
      await RunProfileActionAsync(() => Launcher.Default.OpenAsync(feed));
  }

  private async void OnProfileShareClicked(object? sender, EventArgs e)
  {
    if (sender is not Button { CommandParameter: ProfileShareRow row } || !row.CanOpen || !viewModel.IsCurrentShare(row)) return;
    var id = $"{row.Share.EntityId:D}";
    if (row.Share.EntityType == "post")
      await RunProfileActionAsync(() => Navigation.PushAsync(new PostDetailPage(
          serviceProvider.GetRequiredService<ICommentThreadService>(),
          serviceProvider.GetRequiredService<IPostsService>(), sessionStore, serviceProvider, id)));
    else if (row.Share.EntityType == "rss_feed_item")
      await RunProfileActionAsync(() => Navigation.PushAsync(new RssFeedItemDetailPage(
          serviceProvider.GetRequiredService<IRssFeedItemDetailService>(), serviceProvider, id, NewsFeedItemKind.Automatic,
          serviceProvider.GetRequiredService<IUiLocalization>(), serviceProvider.GetRequiredService<IUiLocaleController>())));
  }

  private async void OnFollowUserClicked(object? sender, EventArgs e)
  {
    await RunProfileActionAsync(async () =>
    {
      if (viewModel.IsSignedInViewer)
      {
        await viewModel.ToggleFollowUserAsync();
      }
      else if (Shell.Current is AppShell shell)
      {
        await shell.OpenNativePathAsync(ProfileNavigationTargets.SignIn);
      }
    });
  }

  private async void OnProfileScopeClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: ProfileScopeTabRow row })
    {
      await RunProfileActionAsync(() => viewModel.SelectScopeAsync(row.Collection));
    }
  }

  private async void OnLoadMoreClicked(object? sender, EventArgs e) =>
      await RunProfileActionAsync(() => viewModel.LoadMoreAsync());

  private async void OnProfileFriendClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: FriendRow row } && Shell.Current is AppShell shell)
      await RunProfileActionAsync(() => shell.OpenNativePathAsync(ProfileNavigationTargets.User(row)));
  }

  private async void OnProfileTopicClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: TopicRow row } && Shell.Current is AppShell shell)
      await RunProfileActionAsync(() => shell.OpenNativePathAsync(ProfileNavigationTargets.Topic(row)));
  }

  private async void OnProfileSourceClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: ProfileSourceRow row } && Shell.Current is AppShell shell)
      await RunProfileActionAsync(() => shell.OpenNativePathAsync(ProfileNavigationTargets.Source(row.Source)));
  }

  private async void OnProfileCommunityClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: CommunityBrowseRow row } && Shell.Current is AppShell shell)
      await RunProfileActionAsync(() => shell.OpenNativePathAsync(ProfileNavigationTargets.Community(row)));
  }

  private async void OnProfileReferralLinkClicked(object? sender, EventArgs e)
  {
    if (sender is Button { CommandParameter: ProfileReferralLinkRow row } && Shell.Current is AppShell shell)
      await RunProfileActionAsync(() => shell.OpenNativePathAsync(ProfileNavigationTargets.ReferralLink(row)));
  }
}
