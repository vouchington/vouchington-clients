using System.Security.Cryptography;
using System.Text;

namespace Voucha.Client.Core.Settings;

// Persist only a random attempt ID and its outcome. Even the preference key omits the raw account ID.
public sealed class PasskeyRegistrationRecovery(Func<string, string?> read, Action<string, string?> write)
{
  private readonly Lock gate = new();
  private readonly HashSet<string> active = [];

  internal static string Key(Uri origin, string accountId) =>
      "voucha.passkey.v1." + Convert.ToHexString(SHA256.HashData(
          Encoding.UTF8.GetBytes($"{origin.GetLeftPart(UriPartial.Authority)}\n{accountId}")));

  internal string? Pending(string key)
  {
    lock (gate)
    {
      if (active.Contains(key)) throw new InvalidOperationException("Registration is still in progress.");
      return read(key);
    }
  }

  internal string Begin(string key)
  {
    lock (gate)
    {
      if (Pending(key) is not null) throw new InvalidOperationException("Registration requires reconciliation.");
      var attempt = Guid.NewGuid().ToString("N");
      write(key, attempt);
      if (read(key) != attempt) throw new InvalidOperationException("Registration marker unavailable.");
      active.Add(key);
      return attempt;
    }
  }

  internal bool End(string key, string attempt, bool completed, bool refused, bool limitReached)
  {
    lock (gate)
    {
      active.Remove(key);
      if (read(key) != attempt) return false;
      if (completed) write(key, null);
      else if (refused) write(key, (limitReached ? "refused:limit:" : "refused:") + attempt);
      return true;
    }
  }

  internal void Acknowledge(string key, string marker)
  {
    lock (gate)
    {
      if (Pending(key) != marker) throw new InvalidOperationException("Registration changed during refresh.");
      write(key, null);
      if (read(key) is not null) throw new InvalidOperationException("Registration marker retained.");
    }
  }
}
