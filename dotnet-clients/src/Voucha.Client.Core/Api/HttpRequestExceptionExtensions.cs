using System.Net;

namespace Voucha.Client.Core.Api;

internal static class HttpRequestExceptionExtensions
{
  /// <summary>The server answered that it did not make the change.</summary>
  internal static bool IsRefusal(this HttpRequestException exception) =>
      exception.StatusCode is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError
          and not HttpStatusCode.RequestTimeout;
}
