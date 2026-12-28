namespace Voucha.Client.Core.Api;

public sealed partial class VouchaApiClient
{
  // The purchase transport needs the HTTP status as well as the response body to distinguish replays.
  internal Task<HttpResponseMessage> SendMembershipRequestAsync(
      ApiRequest request, long sessionEpoch, CancellationToken cancellationToken) =>
      SendMutationAsync(request with { ExpectedSessionEpoch = sessionEpoch }, cancellationToken);
}
