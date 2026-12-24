namespace Voucha.Client.Core.Api;

/// <summary>Tells a failure that happened before a change was sent, so nothing was changed.</summary>
internal static class UnsentRequest
{
  private const string Marker = "Voucha.UnsentRequest";

  /// <summary>Marks a failure from a step that runs before the change is sent.</summary>
  public static void Mark(Exception error) => error.Data[Marker] = true;

  /// <summary>False also when it cannot be told whether anything was sent.</summary>
  public static bool Is(Exception error) =>
      error.Data.Contains(Marker) || error is HttpRequestException
      {
        HttpRequestError: HttpRequestError.NameResolutionError or HttpRequestError.ConnectionError or
            HttpRequestError.SecureConnectionError,
      };
}
