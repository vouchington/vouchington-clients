using System.Text.Json;
using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.NativeBilling;

public enum NativeMembershipStore
{
  AppleIos,
  AppleMacOs,
  GooglePlay,
  MicrosoftStore,
  MacCatalyst,
}

public enum MembershipPurchaseRefusal
{
  Conflict,
  StripeCheckout,
  NoStoreRow,
  PlayLaunchMismatch,
  ReplacementUnavailable,
}

public sealed record NativeMembershipStoreRow(
    string CanonicalProductId,
    string Plan,
    string Provider,
    string ApplicationId,
    string StoreProductId,
    string? BasePlanId,
    string? SkuId,
    string? OfferId);

public static class NativeMembershipCatalog
{
  public const string AppleIosApplication = "ai.voucha.ios";
  public const string AppleMacOsApplication = "ai.voucha.macos";
  public const string AndroidApplication = "ai.voucha.android";

  public static IReadOnlyList<NativeMembershipStoreRow> Rows(
      IReadOnlyList<MembershipCatalogProduct> products,
      NativeMembershipStore store)
  {
    ArgumentNullException.ThrowIfNull(products);
    return products.SelectMany(product => product.Providers
        .Where(provider => Matches(provider, store))
        .Select(provider => new NativeMembershipStoreRow(
            product.Id,
            product.Plan,
            provider.Provider,
            provider.ApplicationId,
            provider.ProductId,
            provider.BasePlanId,
            provider.SkuId,
            provider.OfferId)))
        .ToArray();
  }

  public static MembershipPurchaseRefusal? Admission(
      string provider,
      string productId,
      NativeMembershipStore store,
      IReadOnlyList<MembershipCatalogProduct> products,
      NativeMembershipOverview overview)
  {
    ArgumentNullException.ThrowIfNull(provider);
    ArgumentNullException.ThrowIfNull(productId);
    ArgumentNullException.ThrowIfNull(products);
    ArgumentNullException.ThrowIfNull(overview);
    if (provider == "stripe")
    {
      return MembershipPurchaseRefusal.StripeCheckout;
    }

    if (!SurfaceAccepts(provider, store))
    {
      return MembershipPurchaseRefusal.NoStoreRow;
    }

    if (overview.BlocksStoreReplacement)
    {
      return MembershipPurchaseRefusal.ReplacementUnavailable;
    }

    var matched = Rows(products, store).Where(row => row.CanonicalProductId == productId).ToArray();
    return matched.Length == 1 ? null : MembershipPurchaseRefusal.NoStoreRow;
  }

  public static MembershipPurchaseRefusal? Refusal(
      NativeMembershipPurchaseIntent intent,
      IReadOnlyList<MembershipCatalogProduct> products,
      NativeMembershipStore store,
      NativeMembershipOverview overview)
  {
    ArgumentNullException.ThrowIfNull(intent);
    var admitted = Admission(intent.Provider, intent.ProductId, store, products, overview);
    if (admitted is not null)
    {
      return admitted;
    }

    var launch = intent.Launch;
    var kind = LaunchString(launch, "kind");
    if (kind == "stripe_checkout")
    {
      return MembershipPurchaseRefusal.StripeCheckout;
    }

    if (kind != intent.Provider) return MembershipPurchaseRefusal.NoStoreRow;
    var row = Rows(products, store).Single(item => item.CanonicalProductId == intent.ProductId);
    if (store == NativeMembershipStore.GooglePlay && !PlayLaunchMatches(row, launch))
    {
      return MembershipPurchaseRefusal.PlayLaunchMismatch;
    }

    if (string.IsNullOrWhiteSpace(row.StoreProductId) || LaunchString(launch, "product_id") != row.StoreProductId ||
        (store == NativeMembershipStore.MicrosoftStore && !MatchesField(launch, "sku_id", row.SkuId)))
    {
      return MembershipPurchaseRefusal.NoStoreRow;
    }

    return null;
  }

  private static bool Matches(MembershipCatalogProvider provider, NativeMembershipStore store) => store switch
  {
    NativeMembershipStore.AppleIos => provider.Provider == "apple_app_store" &&
        provider.ApplicationId == AppleIosApplication,
    NativeMembershipStore.AppleMacOs => provider.Provider == "apple_app_store" &&
        provider.ApplicationId == AppleMacOsApplication,
    NativeMembershipStore.GooglePlay => provider.Provider == "google_play" &&
        provider.ApplicationId == AndroidApplication,
    NativeMembershipStore.MicrosoftStore => provider.Provider == "microsoft_store",
    _ => false,
  };

  private static bool SurfaceAccepts(string provider, NativeMembershipStore store) => store switch
  {
    NativeMembershipStore.AppleIos or NativeMembershipStore.AppleMacOs => provider == "apple_app_store",
    NativeMembershipStore.GooglePlay => provider == "google_play",
    NativeMembershipStore.MicrosoftStore => provider == "microsoft_store",
    _ => false,
  };

  private static bool PlayLaunchMatches(NativeMembershipStoreRow row, JsonElement launch) =>
      LaunchString(launch, "product_id") == row.StoreProductId &&
      MatchesField(launch, "base_plan_id", row.BasePlanId) &&
      MatchesField(launch, "offer_id", row.OfferId);

  private static bool MatchesField(JsonElement launch, string key, string? expected) =>
      expected is null ? launch.TryGetProperty(key, out var value) && value.ValueKind == JsonValueKind.Null
          : LaunchString(launch, key) == expected;

  private static string? LaunchString(JsonElement launch, string name)
  {
    if (launch.ValueKind != JsonValueKind.Object ||
        !launch.TryGetProperty(name, out var value) ||
        value.ValueKind != JsonValueKind.String)
    {
      return null;
    }

    return value.GetString();
  }
}
