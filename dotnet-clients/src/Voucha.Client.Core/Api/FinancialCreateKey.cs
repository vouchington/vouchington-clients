namespace Voucha.Client.Core.Api;

// One slot per screen. Record before awaiting so a late failure cannot restore a key after reopening.
internal sealed class FinancialCreateKey<T> where T : notnull
{
  private (T Body, string Key)? pending;

  public string For(T body)
  {
    if (pending is { } prior && EqualityComparer<T>.Default.Equals(body, prior.Body)) return prior.Key;
    var key = Guid.NewGuid().ToString();
    pending = (body, key);
    return key;
  }

  public void Reset() => pending = null;
}
