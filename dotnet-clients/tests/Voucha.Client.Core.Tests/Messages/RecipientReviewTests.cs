using System.Net;
using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Messages;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.Messages;

public sealed class RecipientReviewTests
{
  private sealed class EnglishDevice : IDeviceLanguageProvider
  {
    public IReadOnlyList<string> PreferredLanguages => ["en"];
  }

  private const string Conversation = """
      {"conversation":{"id":"thread","channel_type":"direct","title":"Thread","created_at":"2026-07-01T10:00:00Z","updated_at":"2026-07-01T10:00:00Z"}}
      """;
  private const string Empty = """{"results":[],"page_info":{"has_next_page":false}}""";
  private const string Initial = """
      {"results":[
        {"id":"owner","conversation_id":"thread","user_id":"me","role":"owner","created_at":"2026-07-01T00:00:00Z"},
        {"id":"p1","conversation_id":"thread","user_id":"bob","role":"member","created_at":"2026-07-01T00:00:00Z"}
      ],"page_info":{"has_next_page":false}}
      """;
  private const string Updated = """
      {"results":[
        {"id":"owner","conversation_id":"thread","user_id":"me","role":"owner","created_at":"2026-07-01T00:00:00Z"},
        {"id":"p1","conversation_id":"thread","user_id":"bob","role":"member","created_at":"2026-07-01T00:00:00Z"},
        {"id":"p2","conversation_id":"thread","user_id":"cam","role":"member","created_at":"2026-07-01T00:00:00Z"}
      ],"page_info":{"has_next_page":false}}
      """;

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task FirstReplyCanRecoverAfterTheConfirmedSendReloadFails(bool timeout)
  {
    var token = TestContext.Current.CancellationToken;
    var service = new RecordingDirectMessagesService
    {
      FetchDirectConversationMessagesException = timeout ? new TaskCanceledException() : new JsonException(),
      ParticipantsResponse = new DirectMessageParticipantsResponse(
          [new DirectMessageParticipant("p1", "c1", "bob", "member", DateTimeOffset.UnixEpoch)], new PageInfo(null, false, null)),
    };
    using var model = new DirectMessagesViewModel(service, "me");

    Assert.True(await model.CreateConversationAsync(["bob"], "Hello", cancellationToken: token));
    Assert.False(model.IsThreadLoading);
    Assert.True(model.CanSendReply);
    Assert.Equal("bob", Assert.Single(model.Participants).UserId);
    Assert.False(model.NeedsRecipientRefresh);
    Assert.True(model.NeedsThreadRefresh);
    Assert.Equal(service.SendResponse.Message.Id, Assert.Single(model.Messages).Id);

    service.FetchDirectConversationMessagesException = null;
    service.MessagesResponse = new DirectMessagesResponse([service.SendResponse.Message], new PageInfo(null, false, null));
    await model.RetryThreadRefreshAsync(token);
    Assert.False(model.NeedsThreadRefresh);
    Assert.All(service.MessageFetchRequests, request => Assert.True(request.Primary));
    Assert.True(model.CanSendReply);
    Assert.False(model.NeedsRecipientRefresh);
    Assert.Equal("bob", Assert.Single(model.Participants).UserId);
    Assert.Single(service.SendRequests);
  }

  [Fact]
  public async Task PendingAndFailedInitialRosterBlockSendUntilTheReadSucceeds()
  {
    var token = TestContext.Current.CancellationToken;
    var roster = new TaskCompletionSource<DirectMessageParticipantsResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService { PendingRoster = roster.Task };
    using var model = new DirectMessagesViewModel(service, "me");
    var load = model.SelectConversationAsync("c1", token);
    Assert.False(model.CanSendReply);
    Assert.False(await model.SendMessageAsync("Private", token));
    roster.SetException(new TaskCanceledException());
    await load;
    Assert.False(model.CanSendReply);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedRequestErrorParticipantRefresh), model.ThreadErrorMessage);
    Assert.True(model.NeedsRecipientRefresh);
    Assert.False(await model.SendMessageAsync("Private", token));
    service.PendingRoster = null;
    service.ParticipantsResponse = new DirectMessageParticipantsResponse(
        [new DirectMessageParticipant("p1", "c1", "bob", "member", DateTimeOffset.UnixEpoch)],
        new PageInfo(null, false, null));
    await model.RetryRecipientsAsync(token);
    Assert.Empty(service.SendRequests);
    Assert.False(model.NeedsRecipientRefresh);
    Assert.True(model.CanSendReply);
    Assert.True(await model.SendMessageAsync("Private", token));
    Assert.Equal(["bob"], Assert.Single(service.SendRequests).ExpectedRecipientIds);
  }

  [Fact]
  public async Task DelayedThreadReadCannotRestoreAnEarlierRosterAfterReview()
  {
    var token = TestContext.Current.CancellationToken;
    var metadata = new TaskCompletionSource<DirectConversationResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    var service = new RecordingDirectMessagesService
    {
      ParticipantsResponse = new DirectMessageParticipantsResponse(
          [new DirectMessageParticipant("p1", "c1", "bob", "member", DateTimeOffset.UnixEpoch)], new PageInfo(null, false, null)),
    };
    using var model = new DirectMessagesViewModel(service, "me");
    await model.SelectConversationAsync("c1", token);
    var response = new TaskCompletionSource<DirectMessageResponse>(TaskCreationOptions.RunContinuationsAsynchronously);
    service.PendingSend = response.Task;
    var send = model.SendMessageAsync("Private", token);
    // A same-thread load has read the old roster, but has not yet published it.
    service.PendingMetadata = metadata.Task;
    var load = model.SelectConversationAsync("c1", token);
    service.ParticipantsResponse = new DirectMessageParticipantsResponse(
        [new DirectMessageParticipant("p2", "c1", "cam", "member", DateTimeOffset.UnixEpoch)], new PageInfo(null, false, null));
    response.SetException(new VouchaApiException(HttpStatusCode.PreconditionFailed, "{}"));
    Assert.False(await send);
    Assert.Equal("cam", Assert.Single(model.Participants).UserId);
    metadata.SetResult(service.ConversationResponse);
    await load;
    Assert.Equal("cam", Assert.Single(model.Participants).UserId);
  }

  [Theory]
  [InlineData(true)]
  [InlineData(false)]
  public async Task ConflictRequiresAnExplicitSendToTheUpdatedGroup(bool firstMessage)
  {
    var token = TestContext.Current.CancellationToken;
    var reads = new List<RecordedResponse> { new(Conversation) };
    if (!firstMessage) reads.AddRange([new(Empty), new(Initial)]);
    using var handler = new RecordingHandler([
      .. reads, new("{}", HttpStatusCode.PreconditionFailed), new(Updated), new("{}", HttpStatusCode.BadGateway),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var locale = new UiLocaleController(new EnglishDevice());
    var localization = new UiLocalization(locale);
    using var model = new DirectMessagesViewModel(
        new ApiDirectMessagesService(new VouchaApiClient(http)), "me", localization, locale);
    if (firstMessage)
    {
      Assert.False(await model.CreateConversationAsync(["bob"], "Private", cancellationToken: token));
    }
    else
    {
      await model.SelectConversationAsync("thread", token);
      Assert.False(await model.SendMessageAsync("Private", token));
    }

    Assert.Equal("thread", model.SelectedConversationId);
    Assert.Equal(["me", "bob", "cam"], model.Participants.Select(row => row.UserId));
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedRequestErrorParticipantChanged), model.ThreadErrorMessage);
    var changed = new List<string?>();
    model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
    locale.ApplySavedLocale("es");
    var translated = localization.Localize(UiMessageKey.SharedRequestErrorParticipantChanged);
    Assert.NotEqual(UiLocalization.English.Localize(UiMessageKey.SharedRequestErrorParticipantChanged), translated);
    Assert.Contains(nameof(model.ThreadErrorMessage), changed);
    Assert.Equal(translated, model.ThreadErrorMessage);
    if (firstMessage)
    {
      Assert.Contains(nameof(model.ErrorMessage), changed);
      Assert.Equal(translated, model.ErrorMessage);
    }
    Assert.Empty(model.Messages);
    Assert.Equal(["bob"], Assert.Single(SubmittedRecipients(handler)));
    Assert.False(await model.SendMessageAsync("Private", token));
    Assert.Equal(["bob", "cam"], SubmittedRecipients(handler).Last());
  }

  [Fact]
  public async Task FailedRosterRefreshRequiresAReadBeforeTheNextSend()
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
      new(Conversation), new(Empty), new(Initial), new("{}", HttpStatusCode.PreconditionFailed),
      new("{}", HttpStatusCode.BadGateway), new(Updated),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new DirectMessagesViewModel(new ApiDirectMessagesService(new VouchaApiClient(http)), "me");
    await model.SelectConversationAsync("thread", token);
    Assert.False(await model.SendMessageAsync("Private", token));
    Assert.True(model.NeedsRecipientRefresh);
    Assert.False(model.CanSendReply);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedRequestErrorParticipantRefresh), model.ThreadErrorMessage);
    Assert.False(await model.SendMessageAsync("Private", token));
    await model.RetryRecipientsAsync(token);
    Assert.False(model.NeedsRecipientRefresh);
    Assert.True(model.CanSendReply);
    Assert.Equal("cam", model.Participants.Last().UserId);
    Assert.Single(SubmittedRecipients(handler));
  }

  [Theory]
  [InlineData("CONVERSATION_MESSAGES_REFUSED", "This person does not accept messages from you.")]
  [InlineData("CONVERSATION_PARTICIPANT_BLOCKED", "A block or mute prevents this person from joining the group.")]
  [InlineData("CONVERSATION_PARTICIPANT_LIMIT", "This group has reached its participant limit.")]
  public async Task ParticipantRestrictionExplainsWhyTheMemberWasNotAdded(string code, string expected)
  {
    var token = TestContext.Current.CancellationToken;
    using var handler = new RecordingHandler([
      new(Conversation), new(Empty), new(Initial), new(JsonSerializer.Serialize(new { code }), HttpStatusCode.Forbidden), new(Updated),
    ]);
    using var http = new HttpClient(handler) { BaseAddress = new Uri("https://api.test") };
    using var model = new DirectMessagesViewModel(new ApiDirectMessagesService(new VouchaApiClient(http)), "me");
    await model.SelectConversationAsync("thread", token);
    await model.AddParticipantAsync("other", token);
    Assert.Equal(expected, model.ThreadErrorMessage);
    Assert.Equal("cam", model.Participants.Last().UserId);
  }

  private static IEnumerable<string[]> SubmittedRecipients(RecordingHandler handler)
  {
    foreach (var request in handler.Requests.Where(request =>
        request.Method == HttpMethod.Post && request.PathAndQuery == "/api/v1/my/messages/thread/messages"))
    {
      using var json = JsonDocument.Parse(request.Body!);
      Assert.Equal("Private", json.RootElement.GetProperty("text").GetString());
      yield return json.RootElement.GetProperty("expected_recipient_ids").EnumerateArray().Select(item => Assert.IsType<string>(item.GetString())).ToArray();
    }
  }
}
