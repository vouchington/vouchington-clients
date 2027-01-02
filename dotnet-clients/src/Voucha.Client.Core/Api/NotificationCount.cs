using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public sealed record NotificationCount(
    [property: JsonPropertyName("unread_count")] int? Count,
    [property: JsonPropertyName("unread_count_capped")] bool? Capped,
    [property: JsonPropertyName("unread_count_observed_at_us")] long? ObservedAtUs,
    [property: JsonPropertyName("poll_interval_seconds")] int? PollIntervalSeconds = null);
