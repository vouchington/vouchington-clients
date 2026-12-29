namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  public Task<PendingTopicClaimsResponse> FetchPendingTopicClaimsAsync(string? after = null, int? limit = null,
      long? expectedSessionEpoch = null, CancellationToken cancellationToken = default) =>
      SendAsync<PendingTopicClaimsResponse>(
          VouchaApiEndpoints.PendingTopicClaims(after, limit) with { ExpectedSessionEpoch = expectedSessionEpoch }, cancellationToken);

  public Task<PendingTopicClaimsResponse> FetchVerifiedTopicClaimsAsync(string? after, long expectedSessionEpoch,
      CancellationToken cancellationToken = default) =>
      SendAsync<PendingTopicClaimsResponse>(
          VouchaApiEndpoints.VerifiedTopicClaims(after) with { ExpectedSessionEpoch = expectedSessionEpoch }, cancellationToken);

  public Task<TopicClaimMutationResponse> VerifyTopicClaimAsync(string id, long expectedSessionEpoch,
      CancellationToken cancellationToken = default) =>
      SendAsync<TopicClaimMutationResponse>(
          VouchaApiEndpoints.VerifyTopicClaim(id) with { ExpectedSessionEpoch = expectedSessionEpoch }, cancellationToken);

  public Task<TopicClaimMutationResponse> RejectTopicClaimAsync(string id, string reason, long expectedSessionEpoch,
      CancellationToken cancellationToken = default) =>
      SendAsync<TopicClaimMutationResponse>(
          VouchaApiEndpoints.RejectTopicClaim(id, reason) with { ExpectedSessionEpoch = expectedSessionEpoch }, cancellationToken);

  public Task<TopicClaimMutationResponse> RevokeTopicClaimAsync(string id, string reason, long expectedSessionEpoch,
      CancellationToken cancellationToken = default) =>
      SendAsync<TopicClaimMutationResponse>(
          VouchaApiEndpoints.RevokeTopicClaim(id, reason) with { ExpectedSessionEpoch = expectedSessionEpoch }, cancellationToken);

  public Task<UserModerationNotesResponse> FetchUserModerationNotesAsync(string id, string? after = null, int limit = 20,
      CancellationToken cancellationToken = default) =>
      SendAsync<UserModerationNotesResponse>(VouchaApiEndpoints.UserModerationNotes(id, after, limit), cancellationToken);
  public Task<UserModerationNoteResponse> CreateUserModerationNoteAsync(string id, CreateUserModerationNoteBody body,
      CancellationToken cancellationToken = default) =>
      SendAsync<UserModerationNoteResponse>(VouchaApiEndpoints.CreateUserModerationNote(id, body), cancellationToken);
}
