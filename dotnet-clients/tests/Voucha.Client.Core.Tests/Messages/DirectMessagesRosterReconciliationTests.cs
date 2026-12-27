using Voucha.Client.Core.Api;
using Voucha.Client.Core.Messages;
using Voucha.Client.Core.Tests.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Messages;

public sealed class DirectMessagesRosterReconciliationTests
{
  private static readonly DateTimeOffset Start = new(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
  private static readonly DirectMessageParticipant Owner = new("p1", "c1", "me", "owner", Start, Username: "me");
  private static readonly DirectMessageParticipant Alice = new("p2", "c1", "u2", "member", Start, Username: "alice");
  private static readonly DirectMessageParticipant Bob = new("p3", "c1", "u3", "member", Start, Username: "bob");
  private static readonly DirectMessageParticipant Carol = new("p4", "c1", "u4", "member", Start, Username: "carol");
  private static readonly PageInfo End = new(null, false, null);

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ReopeningBeforeCommitFetchesTheCurrentRoster(bool add)
  {
    var token = TestContext.Current.CancellationToken;
    var pending = new TaskCompletionSource<DirectMessageParticipantResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService
    {
      ParticipantsResponse = new([Owner, Alice], End),
      FirstAddition = pending.Task,
      PendingRemoval = pending.Task,
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.SelectConversationAsync("c1", token);
    var mutation = add ? model.AddParticipantAsync("u3", token) : model.RemoveParticipantAsync("u2", token);
    await model.SelectConversationAsync("c2", token);
    await model.SelectConversationAsync("c1", token);
    service.ParticipantsResponse = new([Owner, Bob, Carol], End);
    pending.SetResult(new(Bob, [Owner, Alice, Bob]));
    await mutation.WaitAsync(token);

    Assert.Equal(["c1", "c2", "c1", "c1"], service.ParticipantRequests);
    Assert.Equal(["me", "u3", "u4"], model.Participants.Select(row => row.UserId));
    Assert.Equal("bob, carol", Assert.Single(model.Conversations).Title);
    Assert.True(model.IsOwner);
  }

  [Fact]
  public async Task LeavingAfterReopeningClearsTheThreadAndInbox()
  {
    var token = TestContext.Current.CancellationToken;
    var pending = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService
    {
      ParticipantsResponse = new([Owner, Alice], End),
      PendingRemoval = pending.Task,
      ConversationsResponse = Inbox(Start),
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.LoadInboxAsync(token);
    await model.SelectConversationAsync("c1", token);
    var leave = model.RemoveParticipantAsync("me", token);
    await model.SelectConversationAsync("c2", token);
    await model.SelectConversationAsync("c1", token);
    pending.SetResult();
    await leave.WaitAsync(token);
    Assert.Null(model.SelectedConversationId);
    Assert.Empty(model.Participants);
    Assert.Empty(model.Conversations);
  }

  [Fact]
  public async Task RemovalDuringSameThreadReloadPublishesRemainingNamesEvenIfRefreshFails()
  {
    var token = TestContext.Current.CancellationToken;
    var stale = new TaskCompletionSource<DirectMessageParticipantsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService
    {
      ParticipantsResponse = new([Owner, Alice, Bob], End),
      ConversationsResponse = Inbox(Start),
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.LoadInboxAsync(token);
    await model.SelectConversationAsync("c1", token);
    service.PendingRoster = stale.Task;
    var reload = model.SelectConversationAsync("c1", token);
    service.FetchDirectConversationParticipantsException = new InvalidOperationException("offline");
    await model.RemoveParticipantAsync("u2", token);
    Assert.Equal("bob", Assert.Single(model.Conversations).Title);
    stale.SetResult(service.ParticipantsResponse);
    await reload.WaitAsync(token);
    Assert.Equal(["me", "u3"], model.Participants.Select(row => row.UserId));
    Assert.True(model.CanAddParticipants);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task AdditionKeepsNewerKnownActivityWhenMetadataIsOlderOrFails(bool fails)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new RecordingDirectMessagesService
    {
      ParticipantResponse = new(Bob, [Owner, Bob]),
      ConversationsResponse = Inbox(Start.AddMinutes(1)),
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.LoadInboxAsync(token);
    await model.SelectConversationAsync("c1", token);
    if (fails) service.FetchDirectConversationException = new InvalidOperationException("offline");
    await model.AddParticipantAsync("u3", token);
    var row = Assert.Single(model.Conversations);
    Assert.Equal("bob", row.Title);
    Assert.Equal(Start.AddMinutes(1), row.UpdatedAt);
  }

  [Theory]
  [InlineData(2, 2)]
  [InlineData(-1, 0)]
  public async Task InFlightInboxMergesActivityWithoutRestoringOldNames(int incomingMinutes, int expectedMinutes)
  {
    var token = TestContext.Current.CancellationToken;
    var pending = new TaskCompletionSource<DirectConversationsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService { ParticipantResponse = new(Bob, [Owner, Bob]), PendingInbox = pending.Task };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.SelectConversationAsync("c1", token);
    var reload = model.ReloadInboxAsync(token);
    await model.AddParticipantAsync("u3", token);
    pending.SetResult(Inbox(Start.AddMinutes(incomingMinutes)));
    await reload.WaitAsync(token);
    var row = Assert.Single(model.Conversations);
    Assert.Equal("bob", row.Title);
    Assert.Equal(Start.AddMinutes(expectedMinutes), row.UpdatedAt);
  }

  [Theory]
  [InlineData("other", 1)]
  [InlineData("me", 2)]
  public async Task AccountChangeDropsReconciliationAndQueuedWrites(string userId, long epoch)
  {
    var token = TestContext.Current.CancellationToken;
    var sessions = new DeletionSessionStore();
    sessions.Change("me", 1);
    var pending = new TaskCompletionSource<DirectMessageParticipantResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService { FirstAddition = pending.Task, ParticipantsResponse = new([Owner], End) };
    using var model = new DirectMessagesViewModel(service, "me", sessions: sessions);
    await model.SelectConversationAsync("c1", token);
    var first = model.AddParticipantAsync("u3", token);
    await model.SelectConversationAsync("c2", token);
    await model.SelectConversationAsync("c1", token);
    var second = model.AddParticipantAsync("u4", token);
    sessions.Change(userId, epoch);
    pending.SetResult(new(Bob, [Owner, Bob]));
    await Task.WhenAll(first, second).WaitAsync(token);

    Assert.Single(service.AddRequests);
    Assert.Equal(["c1", "c2", "c1"], service.ParticipantRequests);
    Assert.Equal("me", Assert.Single(model.Participants).UserId);
    Assert.Empty(model.Conversations);
  }

  private static DirectConversationsResponse Inbox(DateTimeOffset at) =>
      new([new DirectConversation("c1", "direct", "alice", Start, at)], End);
}
