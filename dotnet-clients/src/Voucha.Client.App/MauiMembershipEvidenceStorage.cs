using Microsoft.Maui.Storage;
using Voucha.Client.Core.NativeBilling;

namespace Voucha.Client.App;

public sealed class MauiMembershipEvidenceStorage : IMembershipEvidenceStorage
{
  private readonly ISecureStorage storage;

  public MauiMembershipEvidenceStorage() : this(SecureStorage.Default)
  {
  }

  internal MauiMembershipEvidenceStorage(ISecureStorage storage)
  {
    this.storage = storage ?? throw new ArgumentNullException(nameof(storage));
  }

  public Task<string?> ReadAsync(string key) => storage.GetAsync(key);

  public Task WriteAsync(string key, string value) => storage.SetAsync(key, value);

  public void Remove(string key) => storage.Remove(key);
}
