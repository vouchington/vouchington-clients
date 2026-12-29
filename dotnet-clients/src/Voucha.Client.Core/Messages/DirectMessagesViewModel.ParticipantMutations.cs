using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Messages;

public sealed partial class DirectMessagesViewModel
{
  private readonly Dictionary<string, Task> participantMutations = new(StringComparer.Ordinal);

  public Task AddParticipantAsync(string userId, CancellationToken cancellationToken = default) =>
      ChangeParticipantAsync(userId, AddParticipantCoreAsync, cancellationToken);

  public Task RemoveParticipantAsync(string userId, CancellationToken cancellationToken = default) =>
      ChangeParticipantAsync(userId, RemoveParticipantCoreAsync, cancellationToken);

  // Responses contain unversioned snapshots. Start the next change only after applying the last one.
  private async Task ChangeParticipantAsync(
      string userId, Func<string, string, long, CancellationToken, Task> change, CancellationToken cancellationToken)
  {
    if (SelectedConversationId is not { Length: > 0 } conversationId || string.IsNullOrWhiteSpace(userId)) return;
    var generation = selectionGeneration;
    var completed = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
    Task? previous;
    lock (participantMutations)
    {
      previous = participantMutations.GetValueOrDefault(conversationId);
      participantMutations[conversationId] = completed.Task;
    }

    try
    {
      if (previous is not null) await previous.ConfigureAwait(true);
      cancellationToken.ThrowIfCancellationRequested();
      if (!isCurrentMember() || generation != selectionGeneration) return;
      await change(conversationId, userId, generation, cancellationToken).ConfigureAwait(true);
    }
    finally
    {
      lock (participantMutations)
      {
        if (participantMutations[conversationId] == completed.Task) participantMutations.Remove(conversationId);
      }
      completed.SetResult();
    }
  }

  private async Task AddParticipantCoreAsync(
      string conversationId, string userId, long generation, CancellationToken cancellationToken)
  {
    try
    {
      var response = await messagesService.AddDirectConversationParticipantAsync(
          new AddDirectConversationParticipantRequest(conversationId, userId),
          cancellationToken).ConfigureAwait(true);
      if (!isCurrentMember() || SelectedConversationId != conversationId) return;

      RecordRosterChange(conversationId);
      if (generation != selectionGeneration)
      {
        // A was reopened while its write was pending. Read it again instead of applying the old snapshot.
        generation = selectionGeneration;
        await RefreshRosterAsync(conversationId, generation, response.Participant.CreatedAt, cancellationToken)
            .ConfigureAwait(true);
        return;
      }

      Participants = ParticipantRows(response.Participants);
      PublishRosterTitle(conversationId, response.Participant.CreatedAt);
      await RefreshParticipantMetadataAsync(conversationId, generation, cancellationToken).ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (!isCurrentMember() || generation != selectionGeneration) return;
      if (ex is VouchaApiException api && ParticipantRestriction(api.ErrorCode) is { } notice)
      {
        await ReviewRecipientsAsync(conversationId, cancellationToken, notice).ConfigureAwait(true);
        return;
      }
      ThreadErrorMessage = ex.Message;
      ThreadState = LoadState.Error;
    }
  }

  private async Task RemoveParticipantCoreAsync(
      string conversationId, string userId, long generation, CancellationToken cancellationToken)
  {
    try
    {
      await messagesService.RemoveDirectConversationParticipantAsync(conversationId, userId, cancellationToken)
          .ConfigureAwait(true);
      if (!isCurrentMember() || SelectedConversationId != conversationId) return;

      generation = selectionGeneration;
      RecordRosterChange(conversationId);
      if (string.Equals(userId, currentUserId, StringComparison.Ordinal))
      {
        ClearSelectedConversationState();
        Conversations = Conversations.Where(row => row.Id != conversationId).ToArray();
        return;
      }

      Participants = Participants.Where(row => row.UserId != userId).ToArray();
      PublishRosterTitle(conversationId, null);
      await RefreshRosterAsync(conversationId, generation, null, cancellationToken).ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (!isCurrentMember() || generation != selectionGeneration) return;
      ThreadErrorMessage = ex.Message;
      ThreadState = LoadState.Error;
    }
  }

  private async Task RefreshRosterAsync(
      string conversationId, long generation, DateTimeOffset? addedAt, CancellationToken cancellationToken)
  {
    var roster = await ReadCompleteRosterAsync(conversationId, cancellationToken)
        .ConfigureAwait(true);
    if (!isCurrentMember() || generation != selectionGeneration || roster is null) return;
    Participants = ParticipantRows(roster);
    var activity = addedAt ?? Conversations.FirstOrDefault(row => row.Id == conversationId)?.UpdatedAt
        ?? roster.Max(participant => (DateTimeOffset?)participant.CreatedAt);
    PublishRosterTitle(conversationId, activity);
    await RefreshParticipantMetadataAsync(conversationId, generation, cancellationToken).ConfigureAwait(true);
  }

  private async Task RefreshParticipantMetadataAsync(
      string conversationId, long generation, CancellationToken cancellationToken)
  {
    var metadata = await messagesService.FetchDirectConversationAsync(conversationId, cancellationToken)
        .ConfigureAwait(true);
    if (!isCurrentMember() || generation != selectionGeneration) return;
    ParticipantAddPolicy = metadata.Conversation.ParticipantAddPolicy ?? "owner_only";
    var existing = Conversations.FirstOrDefault(row => row.Id == conversationId);
    if (existing is null) PublishRosterTitle(conversationId, metadata.Conversation.UpdatedAt);
    else Conversations = Conversations.Select(row => row.Id == conversationId
        ? WithLatestActivity(row, metadata.Conversation.UpdatedAt) : row).ToArray();
  }

  private void PublishRosterTitle(string conversationId, DateTimeOffset? activity)
  {
    var existing = Conversations.FirstOrDefault(row => row.Id == conversationId);
    if (existing is null && activity is null) return;
    var others = Participants.Where(row => row.UserId != currentUserId).ToArray();
    var title = string.Join(", ", others.Select(row => row.Username).Where(name => !string.IsNullOrWhiteSpace(name)));
    if (others.Length > 0 && title.Length == 0) title = localization.Localize(UiMessageKey.NativeDotnetDirectMessagesMember);
    var row = new DirectConversationRow(conversationId, title, activity ?? existing!.UpdatedAt);
    Conversations = [WithLatestActivity(row, existing?.UpdatedAt), .. Conversations.Where(item => item.Id != conversationId)];
  }

  private void UpsertConversationFallbackRow(DirectConversationRow row)
  {
    var existing = Conversations.FirstOrDefault(conversation =>
        string.Equals(conversation.Id, row.Id, StringComparison.Ordinal));
    if (existing is null && string.IsNullOrWhiteSpace(row.Title))
    {
      return;
    }

    var nextRow = existing is not null && string.IsNullOrWhiteSpace(row.Title)
        ? row with { Title = existing.Title }
        : row;
    Conversations = [nextRow, .. Conversations.Where(conversation =>
        !string.Equals(conversation.Id, row.Id, StringComparison.Ordinal))];
  }
}
