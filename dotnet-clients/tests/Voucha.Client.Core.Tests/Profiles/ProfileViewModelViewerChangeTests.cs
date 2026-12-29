using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Profiles;
using Xunit;

namespace Voucha.Client.Core.Tests.Profiles;

public sealed partial class ProfileViewModelSafetyTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task LateBookmarksDoNotReplaceTheCurrentViewerState(bool fails)
  {
    var pending = new TaskCompletionSource<BookmarkPredicates>(TaskCreationOptions.RunContinuationsAsynchronously);
    var safety = new RecordingProfileSafetyService { PendingRead = pending.Task, Bookmarks = new BookmarkPredicates(Follow: true) };
    using var model = NewViewModel(new User("user-2", "bob"), safety);
    model.SetCurrentViewer("user-1", "alice");
    var token = TestContext.Current.CancellationToken;
    var earlier = model.LoadPublicScopeAsync("bob", NativeUserProfileScope.Overview, token);
    Assert.Single(safety.FetchedUserIds);
    safety.PendingRead = null;
    model.SetCurrentViewer("user-3", "other");
    await model.LoadPublicScopeAsync("bob", NativeUserProfileScope.Overview, token);
    if (fails) pending.SetException(new HttpRequestException("older read"));
    else pending.SetResult(new BookmarkPredicates(Block: true, Mute: true));
    await earlier;

    Assert.True(model.IsFollowingUser);
    Assert.False(model.IsBlockedUser);
    Assert.False(model.IsMutedUser);
    Assert.Null(model.ErrorMessage);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task LateTrustReadDoesNotReplaceTheCurrentViewerVote(bool fails)
  {
    var handler = new DelayedTrustHandler();
    using var model = NewUserTrustViewModel(handler);
    var token = TestContext.Current.CancellationToken;
    var earlier = model.LoadPublicScopeAsync("bob", NativeUserProfileScope.Overview, token);
    var trustRequestDeadline = TimeSpan.FromSeconds(5);
    await handler.Started.Task.WaitAsync(trustRequestDeadline, token);
    model.SetCurrentViewer("user-3", "other");
    await model.LoadPublicScopeAsync("bob", NativeUserProfileScope.Overview, token);
    if (fails) handler.Pending.SetException(new HttpRequestException("older read"));
    else handler.Pending.SetResult(DelayedTrustHandler.Response(ElectionVoteChoice.Like));
    await earlier;

    Assert.Equal(ElectionVoteChoice.Vouch, model.UserTrustChoice);
    Assert.Equal(4, model.PositiveSignalsFromFollowingCount);
    model.SetCurrentViewer(null, null);
    Assert.Null(model.UserTrustChoice);
    Assert.Equal(0, model.PositiveSignalsFromFollowingCount);
  }

  [Fact]
  public async Task LateFollowingPageCannotRestoreAnotherViewersRows()
  {
    var pending = new TaskCompletionSource<ProfileCollectionPage<User>>(TaskCreationOptions.RunContinuationsAsynchronously);
    using var model = NewViewModel(new User("user-2", "bob"));
    model.ConfigureProfileCollectionsService(new RecordingProfileCollectionsService { PendingFollowing = pending.Task });
    model.SetCurrentViewer("user-1", "alice");
    var earlier = model.LoadPublicScopeAsync("bob",
        new NativeUserProfileScope(NativeUserProfileSection.Friends, NativeUserProfileCollectionKind.UsersFollowing),
        TestContext.Current.CancellationToken);
    Assert.False(earlier.IsCompleted);
    model.SetCurrentViewer(null, null);
    pending.SetResult(new ProfileCollectionPage<User>([new User("user-3", "other")], new PageInfo(null, false, null)));
    await earlier;
    Assert.Empty(model.FriendItems);
  }

  private sealed class DelayedTrustHandler : HttpMessageHandler
  {
    public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource<HttpResponseMessage> Pending { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
        Started.TrySetResult() ? Pending.Task.WaitAsync(cancellationToken) : Task.FromResult(Response(ElectionVoteChoice.Vouch));

    public static HttpResponseMessage Response(ElectionVoteChoice choice) => new(HttpStatusCode.OK)
    {
      Content = new StringContent(UserTrustContextJson(choice), System.Text.Encoding.UTF8, "application/json"),
    };
  }
}
