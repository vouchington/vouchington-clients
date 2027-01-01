using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Support;

namespace Voucha.Client.Core.Posts;

public sealed class AuthorProofViewModel
{
  private const int MaximumSize = 1024 * 1024;
  private readonly ISessionStore session;
  private readonly (string? AccountId, long Epoch) owner;
  private readonly VouchaApiClient client;
  private readonly string postId;
  private bool closed;

  private AuthorProofViewModel(string postId, ISessionStore session, SessionSnapshot snapshot, VouchaApiClient client)
  {
    this.postId = postId;
    this.session = session;
    this.client = client;
    owner = snapshot.MemberBinding;
  }

  public static AuthorProofViewModel? ForPost(Post? post, ISessionStore session, VouchaApiClient client)
  {
    ArgumentNullException.ThrowIfNull(session);
    ArgumentNullException.ThrowIfNull(client);
    var viewer = session.Current;
    return post is not null && Eligible(post, viewer) ? new(post.Id, session, viewer, client) : null;
  }

  private static bool Eligible(Post? post, SessionSnapshot viewer) =>
      post is { DeletedAt: null, CreatedById.Length: > 0, PostType: not (null or "comment" or "topic_recommendation") }
      && !CommentPlaceholder.IsPlaceholder(post) && post.CreatedById == viewer.Identity?.Id;

  public bool Matches(Post? post) => Active && post?.Id == postId && Eligible(post, session.Current);
  public bool Active => !closed && session.Current.MemberBinding == owner;
  public bool Busy { get; private set; }
  internal bool? KnownVerification { get; private set; }
  public PostProofStatus? Status { get; private set; }
  public UiText? Message { get; private set; }
  private bool CanChange => Active && !Busy && session.Current.Identity?.SuspendedAt is null;
  public bool CanUpload => CanChange && Status is { HasProof: false };
  public bool CanRemove => CanChange && Status is { HasProof: true, LegalHold: false };

  public void Close()
  {
    closed = true;
    Status = null;
    KnownVerification = null;
    Message = null;
  }

  public async Task LoadAsync()
  {
    if (!Active || Busy) return;
    Busy = true;
    Message = null;
    try { await ReadAsync().ConfigureAwait(true); }
    finally { Busy = false; }
  }

  private async Task ReadAsync()
  {
    Status = null;
    try
    {
      var result = await client.SendAsync<PostProofStatus>(
          VouchaApiEndpoints.PostProof(postId) with { ExpectedSessionEpoch = owner.Epoch }).ConfigureAwait(true);
      if (!Active) return;
      Status = result;
      KnownVerification = result.HasProof && result.ProofVerified;
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or JsonException)
    {
      // Keep the mutation result separate. A retry reloads status without repeating a write.
    }
  }

  public async Task UploadAsync(Func<Task<Stream?>> pick)
  {
    ArgumentNullException.ThrowIfNull(pick);
    if (!CanUpload) return;
    Busy = true;
    Message = null;
    try
    {
      var stream = await pick().ConfigureAwait(true);
      if (stream is null) return;
      await using var lease = stream.ConfigureAwait(true);
      if (!Active) return;
      var bytes = new byte[MaximumSize + 1];
      try
      {
        var count = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false).ConfigureAwait(true);
        if (!Active) return;
        if (count > MaximumSize || !HasSignature(bytes.AsSpan(0, count)))
        {
          Message = UiText.Localized(UiMessageKey.SharedProofInvalidFile);
          return;
        }
        await ChangeAsync(VouchaApiEndpoints.UploadPostProof(postId, bytes.AsMemory(0, count)),
            UiMessageKey.SharedProofUploaded).ConfigureAwait(true);
      }
      finally { Array.Clear(bytes); }
    }
    catch (OperationCanceledException) { }
    catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or NotSupportedException)
    {
      if (Active) Message = UiText.Localized(UiMessageKey.SharedProofInvalidFile);
    }
    finally { Busy = false; }
  }

  private static bool HasSignature(ReadOnlySpan<byte> data) =>
      data.StartsWith("%PDF-"u8) || data is [0xff, 0xd8, 0xff, ..] or [0x89, 0x50, 0x4e, 0x47, 13, 10, 26, 10, ..];

  public async Task RemoveAsync(Func<Task<bool>> confirm)
  {
    ArgumentNullException.ThrowIfNull(confirm);
    if (!CanRemove) return;
    Busy = true;
    try
    {
      if (await confirm().ConfigureAwait(true))
        await ChangeAsync(VouchaApiEndpoints.RemovePostProof(postId), UiMessageKey.SharedProofRemoved).ConfigureAwait(true);
    }
    finally { Busy = false; }
  }

  private static UiText RefusalMessage(Exception error)
  {
    var fallback = UiMessageKey.SharedProofUpdateFailed;
    var text = ClientErrorText.For(error, fallback);
    // Display only the API message. Paths, diagnostics and transport failures stay private.
    if (error is VouchaApiException { StatusCode: System.Net.HttpStatusCode.Unauthorized or System.Net.HttpStatusCode.RequestTimeout }
        || text.VerbatimValue is not { } message || message.Contains('/', StringComparison.Ordinal)
        || message.Contains('\\', StringComparison.Ordinal)
        || message.Any(char.IsControl) || message.Contains("Exception:", StringComparison.OrdinalIgnoreCase))
      return UiText.Localized(fallback);
    return UiText.UserContent(message.Trim());
  }

  private async Task ChangeAsync(ApiRequest request, UiMessageKey success)
  {
    if (!Active || session.Current.Identity?.SuspendedAt is not null) return;
    try
    {
      await client.SendAsync(request with { ExpectedSessionEpoch = owner.Epoch }).ConfigureAwait(true);
      if (!Active) return;
      // A new file has not been reviewed. A removed file cannot retain its badge.
      KnownVerification = false;
      Message = UiText.Localized(success);
    }
    catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException or JsonException)
    {
      if (Active) Message = RefusalMessage(ex);
    }
    if (Active) await ReadAsync().ConfigureAwait(true);
  }
}
