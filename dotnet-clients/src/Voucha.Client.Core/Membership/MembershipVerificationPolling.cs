namespace Voucha.Client.Core.NativeBilling;

public static class MembershipVerificationPolling
{
  public static bool IsTerminal(string status, string? reasonCode)
  {
    if (reasonCode == "purchase_pending")
    {
      return false;
    }

    return status is "verified" or "conflict" or "rejected";
  }

  private static readonly TimeSpan[] Schedule =
    [
      TimeSpan.FromSeconds(1),
      TimeSpan.FromSeconds(2),
      TimeSpan.FromSeconds(4),
      TimeSpan.FromSeconds(8),
      TimeSpan.FromSeconds(15),
    ];

  internal static int LastStep => Schedule.Length - 1;

  public static TimeSpan Delay(int attempt)
  {
    return Schedule[Math.Clamp(attempt, 0, LastStep)];
  }
}
