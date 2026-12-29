namespace Voucha.Client.Core.Support;

/// Retain only the latest unacknowledged reply per conversation in this composer.
internal sealed class ReplyAttempts
{
  private readonly Dictionary<string, (string Text, string Key)> attempts = new(StringComparer.Ordinal);
  private (string Community, (string? AccountId, long Epoch)? Member)? scope;

  public async Task<T> SendAsync<T>(
      string conversationId,
      string text,
      Func<string, Task<T>> send,
      (string Community, (string? AccountId, long Epoch)? Member)? context = null)
  {
    if (scope != context)
    {
      attempts.Clear();
      scope = context;
    }
    if (!attempts.TryGetValue(conversationId, out var attempt) || attempt.Text != text)
    {
      attempt = (text, Guid.NewGuid().ToString());
      attempts[conversationId] = attempt;
    }

    var response = await send(attempt.Key).ConfigureAwait(true);
    if (attempts.TryGetValue(conversationId, out var current) && current.Key == attempt.Key)
    {
      attempts.Remove(conversationId);
    }
    return response;
  }
}
