namespace Voucha.Client.Core.Auth;

/// <summary>A protected change was cancelled before its request was sent, so nothing changed.</summary>
public sealed class AccountChangeNotSentException : OperationCanceledException
{
  public AccountChangeNotSentException()
  {
  }

  public AccountChangeNotSentException(string message) : base(message)
  {
  }

  public AccountChangeNotSentException(string message, Exception innerException) : base(message, innerException)
  {
  }
}
