using Voucha.Client.Core.Api;
using Voucha.Client.Core.Messages;
using Voucha.Client.Core.Support;
using Xunit;

namespace Voucha.Client.Core.Tests.Messages;

public sealed class DirectMessagesViewModelMutationTests
{
  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task SecondAdditionWaitsForTheFirstRosterAcrossSameThreadReloads(bool sendMessage)
  {
    var token = TestContext.Current.CancellationToken;
    var firstResponse = new TaskCompletionSource<DirectMessageParticipantResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var owner = Participant("p1", "c1", "me", "owner", "me");
    var alice = Participant("p2", "c1", "u2", "member", "alice");
    var bob = Participant("p3", "c1", "u3", "member", "bob");
    var service = new RecordingDirectMessagesService
    {
      FirstAddition = firstResponse.Task,
      ParticipantResponse = new DirectMessageParticipantResponse(bob, [owner, alice, bob]),
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.SelectConversationAsync("c1", token);

    var first = model.AddParticipantAsync("u2", token);
    var second = model.AddParticipantAsync("u3", token);
    if (sendMessage) Assert.True(await model.SendMessageAsync("hello", token));
    Assert.Equal("u2", Assert.Single(service.AddRequests).UserId);
    Assert.False(second.IsCompleted);
    firstResponse.SetResult(new DirectMessageParticipantResponse(alice, [owner, alice]));
    await Task.WhenAll(first, second).WaitAsync(token);

    Assert.Equal(["u2", "u3"], service.AddRequests.Select(request => request.UserId));
    Assert.Equal(["me", "u2", "u3"], model.Participants.Select(row => row.UserId));
    Assert.Equal("alice, bob", Assert.Single(model.Conversations).Title);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task OlderInboxPageCannotUndoAnAdditionEvenWhenMetadataIsPending(bool metadataFirst)
  {
    var token = TestContext.Current.CancellationToken;
    var inbox = new TaskCompletionSource<DirectConversationsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var metadata = new TaskCompletionSource<DirectConversationResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var bob = Participant("p3", "c1", "u3", "member", "bob");
    var service = new RecordingDirectMessagesService
    {
      ParticipantResponse = new DirectMessageParticipantResponse(bob, [bob]),
      PendingInbox = inbox.Task,
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.SelectConversationAsync("c1", token);
    var reload = model.ReloadInboxAsync(token);
    service.PendingMetadata = metadata.Task;
    var add = model.AddParticipantAsync("u3", token);
    Assert.False(add.IsCompleted);
    if (metadataFirst)
    {
      metadata.SetResult(service.ConversationResponse);
      await add.WaitAsync(token);
    }

    inbox.SetResult(new DirectConversationsResponse(
        [Conversation("c1", "", "departed"), Conversation("c2", "Other")], new PageInfo("cursor", true, null)));
    await reload.WaitAsync(token);
    Assert.Equal(["bob", "Other"], model.Conversations.Select(row => row.Title));
    Assert.True(model.HasMoreConversations);
    if (!metadataFirst)
    {
      metadata.SetResult(service.ConversationResponse);
      await add.WaitAsync(token);
    }
    Assert.Equal(["bob", "Other"], model.Conversations.Select(row => row.Title));

    service.PendingInbox = null;
    service.ConversationsResponse = new DirectConversationsResponse(
        [Conversation("c1", "", "bob", "alice")], new PageInfo(null, false, null));
    await model.ReloadInboxAsync(token);
    Assert.Equal("bob, alice", Assert.Single(model.Conversations).Title);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task ThreadLoadStartedBeforeAdditionKeepsNewRosterAndLoadsMessages(bool sendMessage)
  {
    var token = TestContext.Current.CancellationToken;
    var roster = new TaskCompletionSource<DirectMessageParticipantsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var bob = Participant("p3", "c1", "u3", "member", "bob");
    var service = new RecordingDirectMessagesService
    {
      ParticipantResponse = new DirectMessageParticipantResponse(bob, [bob]),
      ConversationsResponse = new DirectConversationsResponse([Conversation("c1", "", "bob")], new PageInfo(null, false, null)),
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.SelectConversationAsync("c1", token);
    service.PendingRoster = roster.Task;
    service.MessagesResponse = new DirectMessagesResponse(
        [new DirectMessage("m1", "c1", "hello", "me", Time())], new PageInfo(null, false, null));
    Task load = sendMessage ? model.SendMessageAsync("hello", token) : model.SelectConversationAsync("c1", token);
    Assert.False(load.IsCompleted);
    service.ConversationResponse = new DirectConversationResponse(
        Conversation("c1", "") with { ParticipantAddPolicy = "all_members" });
    await model.AddParticipantAsync("u3", token);
    roster.SetResult(new DirectMessageParticipantsResponse(
        [Participant("p2", "c1", "u2", "member", "departed")], new PageInfo(null, false, null)));
    await load.WaitAsync(token);

    Assert.Equal("u3", Assert.Single(model.Participants).UserId);
    Assert.Equal("all_members", model.ParticipantAddPolicy);
    Assert.Equal("hello", Assert.Single(model.Messages).BodyText);
    Assert.Equal(LoadState.Loaded, model.ThreadState);
  }

  [Theory]
  [InlineData(false, false)]
  [InlineData(false, true)]
  [InlineData(true, false)]
  [InlineData(true, true)]
  public async Task ParticipantMutationsIgnoreStaleConversationChanges(bool fail, bool removeFirst)
  {
    var service = new BlockingDirectMessagesService();
    var viewModel = new DirectMessagesViewModel(service, "me");

    var firstLoad = viewModel.SelectConversationAsync("c1", TestContext.Current.CancellationToken);
    service.CompleteConversation("c1", new DirectConversationResponse(Conversation("c1", "Thread one", "Alice")));
    service.CompleteMessages("c1", new DirectMessagesResponse([], new PageInfo(null, false, null)));
    service.CompleteParticipants(
        "c1",
        new DirectMessageParticipantsResponse([Participant("p1", "c1", "me", "owner", "me")], new PageInfo(null, false, null)));
    await firstLoad;

    var token = TestContext.Current.CancellationToken;
    var first = removeFirst ? viewModel.RemoveParticipantAsync("u2", token) : viewModel.AddParticipantAsync("u2", token);
    var queued = removeFirst ? viewModel.AddParticipantAsync("u2", token) : viewModel.RemoveParticipantAsync("u2", token);
    var policy = viewModel.UpdateParticipantAddPolicyAsync("all_members", TestContext.Current.CancellationToken);
    var secondLoad = viewModel.SelectConversationAsync("c2", TestContext.Current.CancellationToken);

    if (fail)
    {
      if (removeFirst) service.FailRemoveParticipant("c1", new InvalidOperationException("remove failed"));
      else service.FailAddParticipant("c1", new InvalidOperationException("add failed"));
      service.FailPolicyUpdate("c1", new InvalidOperationException("policy failed"));
    }
    else
    {
      var added = Participant("p2", "c1", "u2", "member", "alice");
      if (removeFirst) service.CompleteRemoveParticipant("c1");
      else service.CompleteAddParticipant("c1", new DirectMessageParticipantResponse(added, [added]));
      service.CompletePolicyUpdate("c1", new DirectConversationPolicyResponse("all_members"));
    }

    await Task.WhenAll(first, queued, policy).WaitAsync(token);

    Assert.Equal("c2", viewModel.SelectedConversationId);
    Assert.Empty(viewModel.Participants);
    Assert.Equal("owner_only", viewModel.ParticipantAddPolicy);
    Assert.Null(viewModel.ThreadErrorMessage);
    Assert.Equal(LoadState.Loading, viewModel.ThreadState);
    if (removeFirst)
    {
      Assert.Equal("c1", Assert.Single(service.RemoveParticipantRequests).ConversationId);
      Assert.Empty(service.AddParticipantRequests);
    }
    else
    {
      Assert.Equal("c1", Assert.Single(service.AddParticipantRequests).ConversationId);
      Assert.Empty(service.RemoveParticipantRequests);
    }
    Assert.Equal("c1", service.PolicyRequests[0].ConversationId);

    service.CompleteConversation("c2", new DirectConversationResponse(Conversation("c2", "Thread two", "Bob")));
    service.CompleteMessages("c2", new DirectMessagesResponse([], new PageInfo(null, false, null)));
    service.CompleteParticipants(
        "c2",
        new DirectMessageParticipantsResponse([Participant("p3", "c2", "me", "owner", "me")], new PageInfo(null, false, null)));
    await secondLoad;
  }

  [Fact]
  public async Task CreateConversationIgnoresConcurrentDoubleClickRequests()
  {
    var service = new BlockingDirectMessagesService();
    var viewModel = new DirectMessagesViewModel(service, "me");

    var create = viewModel.CreateConversationAsync(["u1"], " hello ", cancellationToken: TestContext.Current.CancellationToken);
    var duplicateCreate = viewModel.CreateConversationAsync(["u1"], " hello ", cancellationToken: TestContext.Current.CancellationToken);

    Assert.True(duplicateCreate.IsCompletedSuccessfully);
    Assert.False(await duplicateCreate);
    Assert.Single(service.CreateRequests);

    service.FailCreateConversation(new InvalidOperationException("create failed"));
    await create;

    Assert.Equal(LoadState.Error, viewModel.State);
    Assert.Single(service.CreateRequests);
    Assert.Empty(service.SendRequests);
  }

  [Fact]
  public async Task CreateConversationRetainsCreatedThreadWhenInitialSendFails()
  {
    var service = new RecordingDirectMessagesService
    {
      ConversationResponse = new DirectConversationResponse(Conversation("c1", "Thread one", "Alice")),
      SendDirectMessageException = new InvalidOperationException("send failed"),
    };
    var viewModel = new DirectMessagesViewModel(service, "me");

    var created = await viewModel.CreateConversationAsync(
        ["u1", "u2"],
        " hello ",
        ["Alice", "Bob"],
        TestContext.Current.CancellationToken);

    Assert.False(created);
    Assert.Equal("c1", viewModel.SelectedConversationId);
    var row = Assert.Single(viewModel.Conversations);
    Assert.Equal("Alice", row.Title);
    Assert.Empty(viewModel.Messages);
    Assert.Equal("send failed", viewModel.ErrorMessage);
    Assert.Equal(LoadState.Error, viewModel.State);
    Assert.Single(service.CreateRequests);
    Assert.Single(service.SendRequests);
  }

  [Fact]
  public async Task ClearSelectedConversationStateResetsThreadFields()
  {
    var service = new RecordingDirectMessagesService
    {
      ConversationResponse = new DirectConversationResponse(Conversation("c1", "Thread one", "Alice")),
      MessagesResponse = new DirectMessagesResponse(
          [new DirectMessage("m1", "c1", "before", "me", Time(), "me")],
          new PageInfo(null, false, null)),
      ParticipantsResponse = new DirectMessageParticipantsResponse(
          [Participant("p1", "c1", "me", "owner", "me")],
          new PageInfo(null, false, null)),
    };
    var viewModel = new DirectMessagesViewModel(service, "me");

    await viewModel.SelectConversationAsync("c1", TestContext.Current.CancellationToken);
    viewModel.ClearSelectedConversationState();

    Assert.Null(viewModel.SelectedConversationId);
    Assert.Empty(viewModel.Messages);
    Assert.Empty(viewModel.Participants);
    Assert.Equal(LoadState.Idle, viewModel.ThreadState);
    Assert.Null(viewModel.ThreadErrorMessage);
    Assert.True(viewModel.HasMoreMessages);
    Assert.Equal("owner_only", viewModel.ParticipantAddPolicy);
  }

  [Fact]
  public async Task RemoveParticipantClearsThreadAndInboxWhenLeavingSelf()
  {
    var service = new RecordingDirectMessagesService
    {
      ConversationsResponse = new DirectConversationsResponse(
          [Conversation("c1", "Thread one", "Alice"), Conversation("c2", "Thread two", "Bob")],
          new PageInfo(null, false, null)),
      ConversationResponse = new DirectConversationResponse(Conversation("c1", "Thread one", "Alice")),
      MessagesResponse = new DirectMessagesResponse([], new PageInfo(null, false, null)),
      ParticipantsResponse = new DirectMessageParticipantsResponse(
          [Participant("p1", "c1", "me", "owner", "me"), Participant("p2", "c1", "u2", "member", "alice")],
          new PageInfo(null, false, null)),
    };
    var viewModel = new DirectMessagesViewModel(service, "me");

    await viewModel.LoadInboxAsync(TestContext.Current.CancellationToken);
    await viewModel.SelectConversationAsync("c1", TestContext.Current.CancellationToken);

    await viewModel.RemoveParticipantAsync("me", TestContext.Current.CancellationToken);

    Assert.Null(viewModel.SelectedConversationId);
    Assert.Empty(viewModel.Messages);
    Assert.Empty(viewModel.Participants);
    Assert.Equal(LoadState.Idle, viewModel.ThreadState);
    Assert.Equal(LoadState.Loaded, viewModel.State);
    Assert.Equal(["c2"], viewModel.Conversations.Select(row => row.Id));
    Assert.Equal(("c1", "me"), service.RemoveRequests[0]);
  }

  private static DirectConversation Conversation(string id, string title, params string[] names) =>
      new(id, "direct", title, Time(), Time(), null, names, "owner_only");

  private static DirectMessageParticipant Participant(
      string id,
      string conversationId,
      string userId,
      string role,
      string? username) =>
      new(id, conversationId, userId, role, Time(), null, username);

  private static DateTimeOffset Time() => new(2026, 7, 1, 10, 0, 0, TimeSpan.Zero);
}
