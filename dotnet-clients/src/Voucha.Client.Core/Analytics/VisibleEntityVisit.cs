using Voucha.Client.Core.Auth;

namespace Voucha.Client.Core.Analytics;

/// <summary>One visit per viewer and entity while the page remains visible.</summary>
public sealed class VisibleEntityVisit
{
  private (string Viewer, string Entity)? recorded;

  public Action<string>? Prepare(
      ISessionStore session, IProductSurfaceAnalytics? analytics, EntityPage page, SessionSnapshot? startedAs = null)
  {
    ArgumentNullException.ThrowIfNull(session);
    var viewer = session.Current;
    if (startedAs is not null && startedAs.MemberBinding != viewer.MemberBinding) return null;
    if (viewer.Identity?.Id is not { } owner || analytics?.PrepareEntityVisit(page) is not { } send) return null;
    return id =>
    {
      if (viewer.MemberBinding != session.Current.MemberBinding || recorded == (owner, id)) return;
      recorded = (owner, id);
      send(id);
    };
  }

  public void Reset() => recorded = null;
}
