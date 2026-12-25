using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

/// <summary>An experience a review links to, with the latest entries of its series when it has one.</summary>
public sealed record ReviewLinkedExperience(
    [property: JsonPropertyName("id")] string Id,
    [property: JsonPropertyName("title")] string Title,
    [property: JsonPropertyName("lingua_rs_detected_language")] string? LinguaRsDetectedLanguage = null,
    [property: JsonPropertyName("series_preview")] IReadOnlyList<ExperienceSeriesMember>? SeriesPreview = null);
