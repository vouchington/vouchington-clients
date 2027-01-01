namespace Voucha.Client.Core.Auth;

internal interface IShareVisibilitySession
{
  bool ApplyShareVisibility((string? AccountId, long Epoch) member, string audience);
}

public sealed partial class CookieSessionStore : IShareVisibilitySession
{
  private long shareChangeGeneration;

  bool IShareVisibilitySession.ApplyShareVisibility((string? AccountId, long Epoch) member, string audience)
  {
    SessionSnapshot updated;
    lock (syncLock)
    {
      if (signingOut || current.Identity is not { } identity || member != current.MemberBinding || !CanPublish(current))
        return false;
      // A refresh already reading the identity can still publish other fields, but its audience predates this PATCH.
      shareChangeGeneration = refreshGeneration;
      if (identity.SharesVisibility == audience) return true;
      updated = current with { Identity = identity with { SharesVisibility = audience } };
      current = updated;
    }
    SessionChanged?.Invoke(this, new SessionChangedEventArgs(updated));
    return true;
  }
}
