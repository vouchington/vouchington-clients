using System.Text.Json;
using Voucha.Client.Core.Agent;
using Xunit;

namespace Voucha.Client.Core.Tests.Agent;

public sealed partial class MemberMcpSessionTests
{
  private const string LegacyWriteScope = "mcp.user:read mcp.user:write";

  [Fact]
  public async Task LegacyReauthorizationUsesOnlyServerCatalog()
  {
    var identity = new FakeSessionStore("account-a");
    var factory = new FakeFactory();
    using var session = new MemberMcpSession(identity, new FakeStore(), factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    var previous = Assert.IsType<MemberMcpConnectedSnapshot>(session.ConnectedSnapshot());
    Assert.Equal("mcp.user:read", factory.Connections[0].ConsentScopes[0]);

    // The server may return no write tools even though write was requested.
    await session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken);
    Assert.Equal("mcp.user:read mcp.user:write", factory.Connections[0].ConsentScopes[1]);
    Assert.Equal(0, session.Tools?.GetProperty("tools").GetArrayLength());
    Assert.False(session.IsCurrent(previous));

    // After an upgrade, explicit consent refreshes the catalog returned by the server.
    factory.Connections[0].Catalog = JsonDocument.Parse("""
        {"tools":[{"name":"write_post","description":"Write","inputSchema":{"type":"object"}}]}
        """).RootElement.Clone();
    await session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken);
    var tool = Assert.Single(session.Tools!.Value.GetProperty("tools").EnumerateArray());
    Assert.Equal("write_post", tool.GetProperty("name").GetString());
  }

  [Fact]
  public async Task ConsentFailureClearsCatalogAndCanBeRetried()
  {
    var factory = new FakeFactory();
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), new FakeStore(), factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    var previous = Assert.IsType<MemberMcpConnectedSnapshot>(session.ConnectedSnapshot());
    factory.Connections[0].FailRefresh = true;
    await Assert.ThrowsAsync<IOException>(() => session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken));
    Assert.Null(session.Tools);
    Assert.False(session.IsCurrent(previous));
    Assert.NotEqual(MemberMcpSessionStatus.Connected, session.Status);
    factory.Connections[0].FailRefresh = false;
    await session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken);
    Assert.Equal(MemberMcpSessionStatus.Connected, session.Status);
  }
  [Fact]
  public async Task CanceledConsentReloadsTheStillValidGrantWithoutRestoringOldSnapshots()
  {
    var factory = new FakeFactory();
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), new FakeStore(), factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    var previous = Assert.IsType<MemberMcpConnectedSnapshot>(session.ConnectedSnapshot());
    factory.Connections[0].CancelConsent = true;
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken));
    Assert.NotNull(session.Tools);
    Assert.Equal(MemberMcpSessionStatus.Connected, session.Status);
    Assert.False(session.IsCurrent(previous));
  }

  [Fact]
  public async Task AccountSwitchCannotRestoreCatalogFromCanceledConsent()
  {
    var identity = new FakeSessionStore("account-a");
    var factory = new FakeFactory { HoldRefresh = true };
    using var session = new MemberMcpSession(identity, new FakeStore(), factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    var consent = session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken);
    await factory.Connections[0].RefreshEntered.Task.WaitAsync(TestContext.Current.CancellationToken);
    identity.SetAccount("account-b");
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => consent);
    await session.WhenSettledAsync();
    Assert.Null(session.Tools);
    Assert.Equal(MemberMcpSessionStatus.Disconnected, session.Status);
  }

  [Fact]
  public async Task MalformedRecoveryResponseCannotLeaveConsentBusy()
  {
    var factory = new FakeFactory();
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), new FakeStore(), factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    factory.Connections[0].CancelConsent = true;
    factory.Connections[0].RefreshFailure = new JsonException("Malformed catalog");
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken));
    Assert.Null(session.Tools);
    Assert.NotEqual(MemberMcpSessionStatus.Connecting, session.Status);
  }

  [Fact]
  public async Task RealDeniedCallbackRetainsExistingGrantAndReloadsCatalog()
  {
    var factory = new FakeFactory();
    var store = new FakeStore();
    await store.SaveAsync(Scope("account-a"), Tokens);
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), store, factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    factory.Connections[0].DenyConsent = true;
    var error = await Assert.ThrowsAnyAsync<Exception>(() => session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken));
    Assert.Contains("denied", error.Message, StringComparison.OrdinalIgnoreCase);
    await session.WhenSettledAsync();
    Assert.NotNull(await store.LoadAsync(Scope("account-a")));
    Assert.NotNull(session.Tools);
    Assert.Equal(MemberMcpSessionStatus.Connected, session.Status);
  }

  [Fact]
  public async Task ConsentCancelsRunningToolBeforeWaitingForItsOperationLock()
  {
    var factory = new FakeFactory { HoldToolCall = true };
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), new FakeStore(), factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    var snapshot = Assert.IsType<MemberMcpConnectedSnapshot>(session.ConnectedSnapshot());
    var call = session.CallToolAsync(snapshot, "read_post", JsonDocument.Parse("{}").RootElement,
        TestContext.Current.CancellationToken);
    await factory.Connections[0].ToolEntered.Task.WaitAsync(TestContext.Current.CancellationToken);
    var consent = session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken);
    Assert.False(session.IsCurrent(snapshot));
    await Assert.ThrowsAnyAsync<OperationCanceledException>(() => call)
        .WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
    await consent.WaitAsync(TimeSpan.FromSeconds(2), TestContext.Current.CancellationToken);
    Assert.Equal(MemberMcpSessionStatus.Connected, session.Status);
  }

  [Theory]
  [InlineData(false)]
  [InlineData(true)]
  public async Task InvalidActiveGrantOrCatalogDuringRecoveryRequiresCleanup(bool malformedCatalog)
  {
    var factory = new FakeFactory();
    var store = new FakeStore();
    await store.SaveAsync(Scope("account-a"), Tokens);
    using var session = new MemberMcpSession(new FakeSessionStore("account-a"), store, factory);
    await session.ConnectAsync("mcp.user:read", TestContext.Current.CancellationToken);
    factory.Connections[0].CancelConsent = true;
    factory.Connections[0].UnauthorizedRefresh = !malformedCatalog;
    if (malformedCatalog) factory.Connections[0].RefreshFailure = new InvalidDataException("Invalid active catalog");
    await Assert.ThrowsAnyAsync<Exception>(() => session.AuthorizeAsync(LegacyWriteScope, TestContext.Current.CancellationToken));
    await session.WhenSettledAsync();
    Assert.Null(await store.LoadAsync(Scope("account-a")));
    Assert.Null(session.Tools);
    Assert.Equal(MemberMcpSessionStatus.Disconnected, session.Status);
  }

}
