using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.MembershipAdministration;

internal static class MembershipGrantConflict
{
  internal static UiText Message(VouchaApiException error)
  {
    using var response = JsonDocument.Parse(error.ResponseBody!);
    var root = response.RootElement;
    if (root.TryGetProperty("error", out var nested) && nested.ValueKind == JsonValueKind.Object) root = nested;
    if (root.TryGetProperty("details", out var details) && details.ValueKind == JsonValueKind.Object &&
        details.TryGetProperty("kind", out var kind) && kind.ValueKind == JsonValueKind.String)
    {
      if (kind.GetString() == "paid_subscription") return UiText.Localized(UiMessageKey.SharedMembershipGrantPaidConflict);
      if (kind.GetString() == "staff_grant" && details.TryGetProperty("grant_id", out var grant) &&
          grant.ValueKind == JsonValueKind.String && grant.GetString() is { Length: > 0 } id)
        return UiText.Localized(UiMessageKey.SharedMembershipGrantStaffConflict, ("id", UiText.ProtocolValue(id)));
    }
    return UiText.Localized(UiMessageKey.SharedMembershipGrantConflict);
  }
}
