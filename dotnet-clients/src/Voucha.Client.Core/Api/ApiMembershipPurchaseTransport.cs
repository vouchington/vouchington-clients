using System.Net;
using System.Text.Json;
using Voucha.Client.Core.NativeBilling;

namespace Voucha.Client.Core.Api;

public sealed partial class ApiMembershipPurchaseTransport(VouchaApiClient client, long sessionEpoch)
    : IMembershipPurchaseTransport
{
  private readonly VouchaApiClient client = client ?? throw new ArgumentNullException(nameof(client));
  private static readonly JsonSerializerOptions ResponseOptions = new(VouchaApiJson.Options)
  {
    RespectRequiredConstructorParameters = true,
    RespectNullableAnnotations = true,
    AllowDuplicateProperties = false,
  };

  public async Task<MembershipIntentSubmission> CreateIntentAsync(
      NativeMembershipIntentBody body, CancellationToken cancellationToken)
  {
    ArgumentNullException.ThrowIfNull(body);
    RequireNativeProvider(body.Provider);
    using var response = await client.SendMembershipRequestAsync(
        VouchaApiEndpoints.CreateMembershipPurchaseIntent(body), sessionEpoch, cancellationToken).ConfigureAwait(false);
    if (response.StatusCode == HttpStatusCode.Conflict)
    {
      var conflict = await DecodeAsync<NativeMembershipPurchaseConflict>(response, cancellationToken).ConfigureAwait(false);
      if (conflict.Code != "CONFLICT" || string.IsNullOrWhiteSpace(conflict.EligibleAt) ||
          string.IsNullOrWhiteSpace(conflict.Management.Destination)) throw InvalidResponse(response);
      return new(MembershipIntentKind.Conflict, null, conflict);
    }
    if (response.StatusCode != HttpStatusCode.Created) throw UnexpectedStatus(response);
    var created = await DecodeAsync<NativeMembershipPurchaseIntentResponse>(response, cancellationToken).ConfigureAwait(false);
    var intent = created.PurchaseIntent;
    if (intent.ProductId != body.ProductId || intent.Provider != body.Provider ||
        string.IsNullOrWhiteSpace(intent.Id) || intent.Launch.ValueKind != JsonValueKind.Object)
      throw InvalidResponse(response);
    return new(MembershipIntentKind.Created, created, null);
  }

  public async Task<MembershipVerificationSubmissionResult> SubmitVerificationAsync(
      NativeMembershipVerificationSubmission body, CancellationToken cancellationToken)
  {
    ArgumentNullException.ThrowIfNull(body);
    RequireNativeProvider(body.Provider);
    using var response = await client.SendMembershipRequestAsync(
        VouchaApiEndpoints.CreateMembershipVerification(body), sessionEpoch, cancellationToken).ConfigureAwait(false);
    var kind = response.StatusCode switch
    {
      HttpStatusCode.Accepted => MembershipVerificationKind.Created,
      HttpStatusCode.OK => MembershipVerificationKind.Replayed,
      _ => throw UnexpectedStatus(response),
    };
    var result = await DecodeVerificationAsync(response, cancellationToken).ConfigureAwait(false);
    if (result.Verification.Provider != body.Provider) throw InvalidResponse(response);
    return new(kind, result);
  }

  public async Task<NativeMembershipVerificationResponse> VerificationAsync(
      string id, CancellationToken cancellationToken)
  {
    ArgumentException.ThrowIfNullOrWhiteSpace(id);
    using var response = await client.SendMembershipRequestAsync(
        VouchaApiEndpoints.MembershipVerification(id), sessionEpoch, cancellationToken).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.OK) throw UnexpectedStatus(response);
    var result = await DecodeVerificationAsync(response, cancellationToken).ConfigureAwait(false);
    if (result.Verification.Id != id) throw InvalidResponse(response);
    return result;
  }

  public async Task<NativeMembershipOverview> MembershipAsync(CancellationToken cancellationToken)
  {
    using var response = await client.SendMembershipRequestAsync(
        VouchaApiEndpoints.MembershipMe(), sessionEpoch, cancellationToken).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.OK) throw UnexpectedStatus(response);
    return await DecodeAsync<NativeMembershipOverview>(response, cancellationToken).ConfigureAwait(false);
  }

  private static void RequireNativeProvider(string provider)
  {
    if (provider is not ("apple_app_store" or "google_play" or "microsoft_store"))
      throw new ArgumentException("A native store provider is required.", nameof(provider));
  }

  private static async Task<NativeMembershipVerificationResponse> DecodeVerificationAsync(
      HttpResponseMessage response, CancellationToken cancellationToken)
  {
    var result = await DecodeAsync<NativeMembershipVerificationResponse>(response, cancellationToken).ConfigureAwait(false);
    var verification = result.Verification;
    if (string.IsNullOrWhiteSpace(verification.Id) || string.IsNullOrWhiteSpace(verification.Provider) ||
        verification.Status is not ("pending" or "verified" or "conflict" or "rejected"))
      throw InvalidResponse(response);
    return result;
  }

  private static async Task<T> DecodeAsync<T>(HttpResponseMessage response, CancellationToken cancellationToken)
      where T : class
  {
    // Bound conflict bodies like other API errors. Never include a body or JSON path in a purchase exception.
    try
    {
      if (!response.IsSuccessStatusCode)
      {
        var json = await VouchaApiClient.ReadErrorBodyAsync(response.Content, cancellationToken).ConfigureAwait(false);
        cancellationToken.ThrowIfCancellationRequested();
        if (string.IsNullOrEmpty(json)) throw InvalidResponse(response);
        return JsonSerializer.Deserialize<T>(json, ResponseOptions) ?? throw InvalidResponse(response);
      }
      using var stream = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false);
      var result = await JsonSerializer.DeserializeAsync<T>(stream, ResponseOptions, cancellationToken).ConfigureAwait(false);
      cancellationToken.ThrowIfCancellationRequested();
      return result ?? throw InvalidResponse(response);
    }
    catch (JsonException)
    {
      throw InvalidResponse(response);
    }
  }

  private static VouchaApiDecodeException InvalidResponse(HttpResponseMessage response) =>
      new(response.StatusCode, "Invalid membership purchase response.");

  private static VouchaApiException UnexpectedStatus(HttpResponseMessage response)
  {
    var retry = response.Headers.RetryAfter;
    return new VouchaApiException(response.StatusCode, null, retry?.Delta ?? (retry?.Date - DateTimeOffset.UtcNow));
  }
}
