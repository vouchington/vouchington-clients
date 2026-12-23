namespace Voucha.Client.Core.Auth;

public enum ReAuthInterruption
{
  Expired,
  Canceled,
}

/// <summary>A linked-provider confirmation that ended on this device without a server rejection.</summary>
public sealed class ReAuthInterruptedException : InvalidOperationException
{
  public ReAuthInterruptedException()
  {
  }

  public ReAuthInterruptedException(string? message)
      : base(message)
  {
  }

  public ReAuthInterruptedException(string? message, Exception? innerException)
      : base(message, innerException)
  {
  }

  public ReAuthInterruptedException(ReAuthInterruption reason, Exception? innerException = null)
      : base($"Provider confirmation ended: {reason}.", innerException)
  {
    Reason = reason;
  }

  public ReAuthInterruption Reason { get; }
}
