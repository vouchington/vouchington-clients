using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel
{
  private readonly ReplyAttempts replies = new();
  private bool needsRecipientRefresh;

  public bool NeedsRecipientRefresh
  {
    get => needsRecipientRefresh;
    private set => SetPropertyAndNotify(ref needsRecipientRefresh, value, nameof(CanSendReply));
  }

  public bool CanSendReply => !NeedsRecipientRefresh;

  private Task<DirectMessageResponse> SendReplyAsync(
      string conversationId,
      string text,
      IReadOnlyList<string> recipients,
      CancellationToken cancellationToken) =>
      replies.SendAsync(conversationId, text, key => messagesService.SendDirectMessageAsync(
          new SendDirectMessageRequest(conversationId, text, key, recipients), cancellationToken));

  private static bool IsRecipientConflict(Exception ex) =>
      ex is HttpRequestException { StatusCode: HttpStatusCode.PreconditionFailed };

  private static UiMessageKey? ParticipantRestriction(string? code) => code switch
  {
    "CONVERSATION_MESSAGES_REFUSED" => UiMessageKey.SharedRequestErrorParticipantRefused,
    "CONVERSATION_PARTICIPANT_BLOCKED" => UiMessageKey.SharedRequestErrorParticipantBlocked,
    "CONVERSATION_PARTICIPANT_LIMIT" => UiMessageKey.SharedRequestErrorParticipantLimit,
    _ => null,
  };

  public Task RetryRecipientsAsync(CancellationToken cancellationToken = default) =>
      NeedsRecipientRefresh && !IsThreadLoading && SelectedConversationId is { } id && isCurrentMember()
          ? ReviewRecipientsAsync(id, cancellationToken)
          : Task.CompletedTask;

  // A successful re-read never means the rejected message was sent.
  private async Task<bool> ReviewRecipientsAsync(
      string conversationId, CancellationToken cancellationToken, UiMessageKey? notice = null)
  {
    var generation = selectionGeneration;
    NeedsRecipientRefresh = true;
    ThreadState = LoadState.Loading;
    try
    {
      var roster = await ReadCompleteRosterAsync(conversationId, cancellationToken).ConfigureAwait(true);
      if (!isCurrentMember() || selectionGeneration != generation) return false;
      if (roster is not null)
      {
        Participants = ParticipantRows(roster);
        PublishRosterTitle(conversationId, null);
        NeedsRecipientRefresh = false;
      }
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException
        or InvalidOperationException or System.Text.Json.JsonException)
    {
      if (!isCurrentMember() || selectionGeneration != generation) return false;
    }
    ThreadErrorMessage = localization.Localize(notice ?? (NeedsRecipientRefresh
        ? UiMessageKey.SharedRequestErrorParticipantRefresh
        : UiMessageKey.SharedRequestErrorParticipantChanged));
    ThreadState = LoadState.Error;
    return false;
  }
}
