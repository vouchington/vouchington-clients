using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record PostProofStatus(
    [property: JsonRequired] bool HasProof,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] DateTimeOffset? ProofRequestedUntil,
    [property: JsonRequired] bool ProofVerified,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? ProofId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? ProofFacts,
    [property: JsonRequired] bool CanVerify,
    [property: JsonRequired] bool LegalHold);

public static partial class VouchaApiEndpoints
{
  public static ApiRequest PostProof(string postId) => new(HttpMethod.Get, $"/api/v1/posts/{Path(postId)}/proof");

  internal static ApiRequest UploadPostProof(string postId, ReadOnlyMemory<byte> data) =>
      PostProof(postId) with { Method = HttpMethod.Post, Body = new ProofUpload(data) };

  internal static ApiRequest RemovePostProof(string postId) => PostProof(postId) with { Method = HttpMethod.Delete };

  private sealed record ProofUpload([property: JsonPropertyName("contentBase64")] ReadOnlyMemory<byte> Content);
}
