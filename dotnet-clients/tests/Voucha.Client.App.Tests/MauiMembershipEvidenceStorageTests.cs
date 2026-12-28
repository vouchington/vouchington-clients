using Microsoft.Maui.Storage;
using Voucha.Client.App;
using Xunit;

namespace Voucha.Client.App.Tests;

public sealed class MauiMembershipEvidenceStorageTests
{
  [Fact]
  public async Task NewAdapterUsesTheSameSecureStoreAndDeletesOnlyTheSelectedAccount()
  {
    var storage = new SecureStore();
    var first = new MauiMembershipEvidenceStorage(storage);
    await first.WriteAsync("first", "pending");
    await first.WriteAsync("second", "other");
    var reopened = new MauiMembershipEvidenceStorage(storage);
    Assert.Equal("pending", await reopened.ReadAsync("first"));
    reopened.Remove("first");
    Assert.Null(await first.ReadAsync("first"));
    Assert.Equal("other", await first.ReadAsync("second"));
  }

  private sealed class SecureStore : ISecureStorage
  {
    private readonly Dictionary<string, string> values = new(StringComparer.Ordinal);

    public Task<string?> GetAsync(string key) => Task.FromResult(values.GetValueOrDefault(key));

    public Task SetAsync(string key, string value)
    {
      values[key] = value;
      return Task.CompletedTask;
    }

    public bool Remove(string key) => values.Remove(key);

    public void RemoveAll() => throw new NotSupportedException();
  }
}
