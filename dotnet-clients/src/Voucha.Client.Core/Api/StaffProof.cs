using System.Net;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  internal static ApiRequest VerifyProof(string postId, string proofId) =>
      new(HttpMethod.Post, PostProof(postId).Path + "/verify") { Body = new VerifyProofBody(proofId) };

  private sealed record VerifyProofBody([property: JsonPropertyName("proofId")] string ProofId);
}

public sealed partial class VouchaApiClient
{
  internal async Task<byte[]> DownloadProofAsync(string postId, string proofId, long epoch)
  {
    const int maximum = 1024 * 1024;
    var request = new ApiRequest(HttpMethod.Get, VouchaApiEndpoints.PostProof(postId).Path + "/file")
    {
      ExpectedSessionEpoch = epoch,
      Headers = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase) { ["Cache-Control"] = "no-store" },
    };
    using var response = await SendMutationAsync(request, CancellationToken.None).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.OK ||
        !response.Headers.TryGetValues("X-Proof-Id", out var values) || !values.SequenceEqual([proofId]) ||
        response.Content.Headers.ContentType?.MediaType != "application/octet-stream" ||
        response.Content.Headers.ContentLength is > maximum or 0) throw new InvalidDataException();

    using var input = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
    var data = new byte[maximum + 1];
    var count = await input.ReadAtLeastAsync(data, data.Length, throwOnEndOfStream: false).ConfigureAwait(false);
    if (count is 0 or > maximum || (response.Content.Headers.ContentLength is long size && size != count))
      throw new InvalidDataException();
    return data[..count];
  }

  internal async Task VerifyProofAsync(string postId, string proofId, long epoch)
  {
    var request = VouchaApiEndpoints.VerifyProof(postId, proofId) with { ExpectedSessionEpoch = epoch };
    using var response = await SendMutationAsync(request, CancellationToken.None).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.NoContent) throw new InvalidDataException();
  }
}
