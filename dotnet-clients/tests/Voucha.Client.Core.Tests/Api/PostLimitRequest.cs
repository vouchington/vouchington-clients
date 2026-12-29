using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static class PostLimitRequest
{
  internal static ApiRequest Create() => VouchaApiEndpoints.CreatePost(
      new CreatePostBody("discussion", "Travel plans", "Where should we go? #travel"),
      "70000000-0000-7000-8000-000000005641");
}
