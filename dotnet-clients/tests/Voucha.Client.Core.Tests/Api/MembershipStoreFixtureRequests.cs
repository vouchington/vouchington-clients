using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static class MembershipStoreFixtureRequests
{
  public static Dictionary<string, ApiRequest> AddTo(Dictionary<string, ApiRequest> registry)
  {
    registry["native.memberships.me.default"] = VouchaApiEndpoints.MembershipMe();
    registry["web.memberships.refundable-charges.default"] =
        registry["web.memberships.refundable-charges.unavailable"] =
        VouchaApiEndpoints.MembershipRefundableCharges("019fafb8-a44c-73e2-890a-497ff3dd27a6");
    return registry;
  }
}
