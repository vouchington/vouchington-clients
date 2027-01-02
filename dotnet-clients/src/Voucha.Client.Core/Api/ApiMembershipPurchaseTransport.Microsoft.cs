using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>The two Windows StoreContext calls. Implementations must never log tickets or keys.</summary>
public interface IMicrosoftStoreKeyProvider
{
  Task<string> GetCustomerCollectionsIdAsync(string ticket, string publisherUserId, CancellationToken cancellationToken);
  Task<string> GetCustomerPurchaseIdAsync(string ticket, string publisherUserId, CancellationToken cancellationToken);
}

/// <summary>The replacement service tickets also expired before both Store calls could start.</summary>
public sealed class MicrosoftServiceTicketsExpiredException : Exception
{
  public MicrosoftServiceTicketsExpiredException() : this("Microsoft Store service tickets expired.") { }

  public MicrosoftServiceTicketsExpiredException(string message) : this(message, null) { }

  public MicrosoftServiceTicketsExpiredException(string message, Exception? innerException) : base(message, innerException) { }
}

public sealed partial class ApiMembershipPurchaseTransport
{
  private sealed class TicketEnvelope
  {
    [JsonPropertyName("service_tickets")] public required MicrosoftTickets Tickets { get; init; }
  }

  private sealed class MicrosoftTickets
  {
    [JsonPropertyName("collections_service_ticket")] public required string Collections { get; init; }
    [JsonPropertyName("purchase_service_ticket")] public required string Purchase { get; init; }
    [JsonPropertyName("publisher_user_id")] public required string Publisher { get; init; }
    [JsonPropertyName("expires_at")] public required DateTimeOffset ExpiresAt { get; init; }
  }

  /// <summary>Mint evidence for a catalog-validated Windows launch using the account lifetime token.</summary>
  public async Task<JsonElement> CreateMicrosoftEvidenceAsync(
      JsonElement launch, IMicrosoftStoreKeyProvider store, TimeProvider clock, CancellationToken accountLifetime)
  {
    try
    {
      return await ExchangeTicketPairAsync(launch, store, clock, accountLifetime).ConfigureAwait(false);
    }
    catch (MicrosoftServiceTicketsExpiredException)
    {
      // Refresh once. Keys from different ticket pairs must never be combined.
      return await ExchangeTicketPairAsync(launch, store, clock, accountLifetime).ConfigureAwait(false);
    }
  }

  private async Task<JsonElement> ExchangeTicketPairAsync(
      JsonElement launch, IMicrosoftStoreKeyProvider store, TimeProvider clock, CancellationToken accountLifetime)
  {
    ArgumentNullException.ThrowIfNull(store);
    ArgumentNullException.ThrowIfNull(clock);
    accountLifetime.ThrowIfCancellationRequested();
    var (product, sku) = MicrosoftLaunch(launch);

    using var response = await client.SendMembershipRequestAsync(
        VouchaApiEndpoints.MicrosoftStoreServiceTickets(), sessionEpoch, accountLifetime).ConfigureAwait(false);
    if (response.StatusCode != HttpStatusCode.OK) throw UnexpectedStatus(response);
    var tickets = (await DecodeAsync<TicketEnvelope>(response, accountLifetime).ConfigureAwait(false)).Tickets;
    if (string.IsNullOrWhiteSpace(tickets.Publisher) || string.IsNullOrWhiteSpace(tickets.Collections) ||
        string.IsNullOrWhiteSpace(tickets.Purchase)) throw InvalidResponse(response);

    var collectionsKey = await ExchangeAsync(tickets.Collections, store.GetCustomerCollectionsIdAsync).ConfigureAwait(false);
    var purchaseKey = await ExchangeAsync(tickets.Purchase, store.GetCustomerPurchaseIdAsync).ConfigureAwait(false);
    return JsonSerializer.SerializeToElement(new
    {
      collections_store_id_key = collectionsKey,
      purchase_store_id_key = purchaseKey,
      publisher_user_id = tickets.Publisher,
      product_id = product,
      sku_id = sku,
    });

    async Task<string> ExchangeAsync(string ticket, Func<string, string, CancellationToken, Task<string>> exchange)
    {
      accountLifetime.ThrowIfCancellationRequested();
      if (clock.GetUtcNow() >= tickets.ExpiresAt) throw new MicrosoftServiceTicketsExpiredException();
      string key;
      try
      {
        key = await exchange(ticket, tickets.Publisher, accountLifetime).ConfigureAwait(false);
      }
      catch (Exception)
      {
        // A provider exception may contain a ticket. Discard its text and any partial credentials.
        accountLifetime.ThrowIfCancellationRequested();
        throw new InvalidOperationException("Microsoft Store key exchange failed.");
      }
      accountLifetime.ThrowIfCancellationRequested();
      if (string.IsNullOrWhiteSpace(key)) throw new InvalidOperationException("Microsoft Store key missing.");
      return key;
    }
  }

  internal static (string Product, string Sku) MicrosoftLaunch(JsonElement launch)
  {
    if (Required("kind") != "microsoft_store") throw new ArgumentException("Expected a Microsoft launch.", nameof(launch));
    return (Required("product_id"), Required("sku_id"));

    string Required(string name) =>
        launch.ValueKind == JsonValueKind.Object && launch.TryGetProperty(name, out var value) &&
        value.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(value.GetString())
            ? value.GetString()!
            : throw new ArgumentException("Invalid Microsoft launch.", nameof(launch));
  }
}
