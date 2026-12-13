using System.Net.Http;
using System.Net.Http.Headers;

namespace Voucha.Client.Core.Auth
{
  public interface ISessionStore { }
}

namespace Voucha.Client.App.Pages
{
  public record CommunityPostsPage(Core.Auth.ISessionStore Session, HttpRequestException Error);
  public record ForbiddenClient(HttpClient Client);
  public record ForbiddenHeader(MediaTypeHeaderValue Header);
}

namespace Voucha.Client.Core.Api
{
  public record Transport(HttpClient Client, MediaTypeHeaderValue Header);
}

namespace Voucha.Client.Core.Agent.Nested
{
  public record Transport(HttpClient Client, MediaTypeHeaderValue Header);
}

namespace Voucha.Client.Core.ApiExtra
{
  public record ForbiddenHeader(MediaTypeHeaderValue Header);
}
