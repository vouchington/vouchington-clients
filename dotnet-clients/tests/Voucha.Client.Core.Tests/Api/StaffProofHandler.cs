using System.Net;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal sealed class StaffProofHandler : HttpMessageHandler
{
  internal const string PostId = "70000000-0000-7000-8000-000000005543";
  internal const string Token = "70000000-0000-7000-8000-000000005544";
  internal static Post Post => new(PostId, "review", null, "Text", "owner")
  {
    ReviewTopicRatings = [Rating("6", 5), Rating("5", 3)],
  };

  private static ReviewRating Rating(string suffix, int rating)
  {
    var id = "70000000-0000-7000-8000-00000000554" + suffix;
    return new(id, rating, 1, new Topic(id, id, id, "tag"), null, DateTimeOffset.UnixEpoch);
  }

  internal Func<CancellationToken, Task>? BeforeTopicResponse { get; set; }
  internal string? TopicResponse { get; set; }
  internal Action? BeforeStatusRead { get; set; }
  internal string Status { get; set; } = ApiFixtureLoader.LoadResponse("native.posts.staff-proof.review");
  internal byte[] File { get; set; } = "%PDF-example"u8.ToArray();
  internal string? FileToken { get; set; } = Token;
  internal string? Verification { get; private set; }
  internal List<string> Paths { get; } = [];

  protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
  {
    var path = request.RequestUri!.AbsolutePath;
    Paths.Add(path);
    if (path == "/api/v1/topics/70000000-0000-7000-8000-000000005614")
    {
      if (BeforeTopicResponse is { } wait) await wait(cancellationToken).ConfigureAwait(false);
      return TopicResponse is null ? new HttpResponseMessage(HttpStatusCode.NotFound)
          : new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(TopicResponse) };
    }
    if (request.Method == HttpMethod.Post)
    {
      Verification = await request.Content!.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
      return new HttpResponseMessage(HttpStatusCode.NoContent);
    }
    if (!path.EndsWith("/file", StringComparison.Ordinal))
    {
      BeforeStatusRead?.Invoke();
      return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Status) };
    }
    var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(File) };
    response.Content.Headers.ContentType = new("application/octet-stream");
    if (FileToken != null) response.Headers.Add("X-Proof-Id", FileToken);
    return response;
  }
}
