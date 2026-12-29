using System.Net;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel
{
  private readonly ReplyAttempts replies = new();
  private bool needsRecipientRefresh;
  private bool hasRecipientSnapshot;

  private bool HasRecipientSnapshot
  {
    get => hasRecipientSnapshot;
    set => SetPropertyAndNotify(ref hasRecipientSnapshot, value, [nameof(CanSendReply), nameof(NeedsRecipientRefresh)]);
  }

  public bool NeedsRecipientRefresh
  {
    get => !NeedsThreadRefresh && !IsThreadLoading && !createConversationLoading && SelectedConversationId is not null &&
        (needsRecipientRefresh || !HasRecipientSnapshot);
    private set => SetPropertyAndNotify(ref needsRecipientRefresh, value, nameof(CanSendReply));
  }

  public bool CanSendReply => HasRecipientSnapshot && !IsThreadLoading && !createConversationLoading && !needsRecipientRefresh;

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

  public Task RetryRecipientsAsync(CancellationToken cancellationToken = default)
  {
    if (!NeedsRecipientRefresh || SelectedConversationId is not { } id || !isCurrentMember()) return Task.CompletedTask;
    return needsRecipientRefresh
        ? ReviewRecipientsAsync(id, cancellationToken)
        : SelectConversationAsync(id, cancellationToken);
  }

  private void ApplyRecipients(IReadOnlyList<DirectMessageParticipant> roster)
  {
    Participants = ParticipantRows(roster);
    HasRecipientSnapshot = true;
  }

  // A successful re-read never means the rejected message was sent.
  private async Task<bool> ReviewRecipientsAsync(
      string conversationId, CancellationToken cancellationToken, UiMessageKey? notice = null)
  {
    var generation = selectionGeneration;
    rosterRevision++;
    NeedsRecipientRefresh = true;
    ThreadState = LoadState.Loading;
    try
    {
      var roster = await ReadCompleteRosterAsync(conversationId, cancellationToken).ConfigureAwait(true);
      if (!isCurrentMember() || selectionGeneration != generation) return false;
      if (roster is not null)
      {
        ApplyRecipients(roster);
        PublishRosterTitle(conversationId, null);
        NeedsRecipientRefresh = false;
      }
    }
    catch (Exception error) when (error is HttpRequestException or OperationCanceledException
        or InvalidOperationException or System.Text.Json.JsonException)
    {
      if (!isCurrentMember() || selectionGeneration != generation) return false;
    }
    SetThreadErrorMessage(UiText.Localized(notice ?? (needsRecipientRefresh
        ? UiMessageKey.SharedRequestErrorParticipantRefresh
        : UiMessageKey.SharedRequestErrorParticipantChanged)));
    ThreadState = LoadState.Error;
    return false;
  }
}
