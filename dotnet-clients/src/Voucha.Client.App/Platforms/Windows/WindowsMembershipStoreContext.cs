using Microsoft.Maui.ApplicationModel;
using Voucha.Client.Core.NativeBilling;
using Windows.Services.Store;

namespace Voucha.Client.App;

/// <summary>Owner-bound Store bridge. Only its factory is registered. Live checkout remains disabled.</summary>
internal sealed class WindowsMembershipStoreContext(Microsoft.UI.Xaml.Window owner) : IMicrosoftPurchaseContext
{
  private readonly Microsoft.UI.Xaml.Window owner = owner ?? throw new ArgumentNullException(nameof(owner));
  private StoreContext? context;

  private StoreContext Context => context ??= StoreContext.GetDefault();

  public Task<string?> OwnedSubscriptionAsync(string productId, CancellationToken cancellationToken) =>
      MainThread.InvokeOnMainThreadAsync<string?>(async () =>
      {
        cancellationToken.ThrowIfCancellationRequested();
        var license = await Context.GetAppLicenseAsync().AsTask(cancellationToken);
        if (!license.IsActive) throw new MicrosoftStoreReconciliationException();
        return MicrosoftMembershipStoreAdapter.ActiveSubscriptionSku(productId,
            license.AddOnLicenses.Values.Select(item => (item.SkuStoreId, item.IsActive)));
      });

  public Task<MicrosoftPurchaseStatus> RequestPurchaseAsync(string productId, CancellationToken cancellationToken) =>
      MainThread.InvokeOnMainThreadAsync(async () =>
      {
        cancellationToken.ThrowIfCancellationRequested();
        var handle = WinRT.Interop.WindowNative.GetWindowHandle(owner);
        if (handle == 0) throw new MembershipStoreUnavailableException();
        WinRT.Interop.InitializeWithWindow.Initialize(Context, handle);
        cancellationToken.ThrowIfCancellationRequested();
        // Observe the actual result once the Store owns the purchase UI.
        var result = await Context.RequestPurchaseAsync(productId);
        return result.Status switch
        {
          StorePurchaseStatus.Succeeded => MicrosoftPurchaseStatus.Succeeded,
          StorePurchaseStatus.AlreadyPurchased => MicrosoftPurchaseStatus.AlreadyPurchased,
          StorePurchaseStatus.NotPurchased when result.ExtendedError is null => MicrosoftPurchaseStatus.NotPurchased,
          StorePurchaseStatus.NetworkError => MicrosoftPurchaseStatus.NetworkError,
          StorePurchaseStatus.ServerError => MicrosoftPurchaseStatus.ServerError,
          _ => throw new MicrosoftStoreReconciliationException(),
        };
      });

  public Task<string> GetCustomerCollectionsIdAsync(string ticket, string publisherUserId, CancellationToken cancellationToken) =>
      MainThread.InvokeOnMainThreadAsync<string>(() =>
      {
        cancellationToken.ThrowIfCancellationRequested();
        return Context.GetCustomerCollectionsIdAsync(ticket, publisherUserId).AsTask(cancellationToken);
      });

  public Task<string> GetCustomerPurchaseIdAsync(string ticket, string publisherUserId, CancellationToken cancellationToken) =>
      MainThread.InvokeOnMainThreadAsync<string>(() =>
      {
        cancellationToken.ThrowIfCancellationRequested();
        return Context.GetCustomerPurchaseIdAsync(ticket, publisherUserId).AsTask(cancellationToken);
      });
}
