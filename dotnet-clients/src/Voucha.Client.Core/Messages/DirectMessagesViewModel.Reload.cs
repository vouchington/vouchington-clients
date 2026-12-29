using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel
{
  private string? conversationCursor;
  private bool hasMoreConversations = true;
  private bool conversationLoading;
  private bool pendingInboxReload;

  public Task LoadInboxAsync(CancellationToken cancellationToken = default) =>
      Conversations.Count == 0 ? ReloadInboxAsync(cancellationToken) : Task.CompletedTask;

  public async Task ReloadInboxAsync(CancellationToken cancellationToken = default)
  {
    await LoadConversationPageAsync(null, replaceRows: true, cancellationToken).ConfigureAwait(true);
  }

  public async Task LoadMoreConversationsAsync(CancellationToken cancellationToken = default)
  {
    await LoadConversationPageAsync(conversationCursor, replaceRows: false, cancellationToken).ConfigureAwait(true);
  }

  private async Task LoadConversationPageAsync(
      string? cursor,
      bool replaceRows,
      CancellationToken cancellationToken)
  {
    if (!isCurrentMember()) return;
    if (conversationLoading)
    {
      if (replaceRows)
      {
        pendingInboxReload = true;
      }

      return;
    }

    if (!replaceRows && !HasMoreConversations)
    {
      return;
    }

    if (replaceRows) NeedsInboxRefresh = false;
    conversationLoading = true;
    State = LoadState.Loading;
    ErrorMessage = null;
    try
    {
      var response = await messagesService
          .FetchDirectMessagesAsync(new FetchDirectMessagesRequest(cursor), cancellationToken)
          .ConfigureAwait(true);
      if (!isCurrentMember()) return;
      MergeInboxPage(response.Results, replaceRows);
      conversationCursor = response.PageInfo.EndCursor;
      HasMoreConversations = response.PageInfo.HasMorePages;
      State = LoadState.Loaded;
    }
    catch (Exception ex) when (IsReadFailure(ex))
    {
      if (!isCurrentMember()) return;
      if (replaceRows) NeedsInboxRefresh = true;
      ErrorMessage = ex.Message;
      State = LoadState.Error;
    }
    finally
    {
      rosterChangesDuringInboxLoad.Clear();
      conversationLoading = false;
    }

    if (pendingInboxReload)
    {
      pendingInboxReload = false;
      await ReloadInboxAsync(cancellationToken).ConfigureAwait(true);
    }
  }

  private async Task ReloadSelectedThreadAsync(CancellationToken cancellationToken, bool primary = true)
  {
    if (!isCurrentMember() || SelectedConversationId is not { Length: > 0 } conversationId) return;
    NeedsThreadRefresh = false;
    var loadGeneration = BeginSelectedConversationLoad();
    var initialRosterRevision = rosterRevision;
    ThreadState = LoadState.Loading;
    ThreadErrorMessage = null;
    Task<IReadOnlyList<DirectMessageParticipant>?>? participantsTask = null;
    try
    {
      var conversationTask = messagesService.FetchDirectConversationAsync(conversationId, cancellationToken);
      var messagesTask = messagesService.FetchDirectConversationMessagesAsync(
          new FetchDirectConversationMessagesRequest(conversationId, Primary: primary), cancellationToken);
      participantsTask = ReadCompleteRosterAsync(conversationId, cancellationToken);
      await Task.WhenAll(conversationTask, messagesTask, participantsTask).ConfigureAwait(true);

      var conversation = await conversationTask.ConfigureAwait(true);
      var messagePage = await messagesTask.ConfigureAwait(true);
      var participantPage = await participantsTask.ConfigureAwait(true);
      if (!IsCurrentSelectedConversationLoad(conversationId, loadGeneration))
      {
        return;
      }
      CompleteMessagePage(messagePage, replace: true);
      ApplyLoadedRoster(initialRosterRevision, conversation.Conversation, participantPage);
      ThreadState = LoadState.Loaded;
    }
    catch (Exception ex) when (IsReadFailure(ex))
    {
      if (!IsCurrentSelectedConversationLoad(conversationId, loadGeneration)) return;
      if (participantsTask is { IsCompletedSuccessfully: true } &&
          await participantsTask.ConfigureAwait(true) is { } roster && initialRosterRevision == rosterRevision)
      {
        ApplyRecipients(roster);
      }
      if (primary)
      {
        NeedsThreadRefresh = true;
        SetThreadErrorMessage(UiText.Localized(UiMessageKey.SharedRequestErrorThreadRefresh));
      }
      else if (HasRecipientSnapshot) ThreadErrorMessage = ex.Message;
      else SetThreadErrorMessage(UiText.Localized(UiMessageKey.SharedRequestErrorParticipantRefresh));
      ThreadState = LoadState.Error;
    }
  }

  private async Task ApplyMutationAsync(string conversationId, Task mutationTask, Action apply)
  {
    try
    {
      await mutationTask.ConfigureAwait(true);
      if (!string.Equals(SelectedConversationId, conversationId, StringComparison.Ordinal))
      {
        return;
      }

      apply();
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (!string.Equals(SelectedConversationId, conversationId, StringComparison.Ordinal))
      {
        return;
      }

      ThreadErrorMessage = ex.Message;
      ThreadState = LoadState.Error;
    }
  }

  private async Task ApplyMutationAsync<T>(string conversationId, Task<T> mutationTask, Action<T> apply)
  {
    try
    {
      var response = await mutationTask.ConfigureAwait(true);
      if (!string.Equals(SelectedConversationId, conversationId, StringComparison.Ordinal))
      {
        return;
      }

      apply(response);
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (!string.Equals(SelectedConversationId, conversationId, StringComparison.Ordinal))
      {
        return;
      }

      ThreadErrorMessage = ex.Message;
      ThreadState = LoadState.Error;
    }
  }
}
