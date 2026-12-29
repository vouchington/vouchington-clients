using System.Text.Json.Serialization;

namespace Voucha.Client.Core.Api;

public enum CalibrationField { StoryDistance, TopicDistance, SpamSimilarity, BanEvasionSimilarity, SearchDistance }
public enum CalibrationLabel { Same, Different, Skip }

public sealed record CalibrationReport(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] string? SetId,
    string RateScope,
    double Current,
    double Floor,
    int Size,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] int? Limit,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? TopK,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CalibrationPoint? Suggestion,
    IReadOnlyList<CalibrationPoint> Points,
    IReadOnlyList<CalibrationPair> Rows);

public sealed record CalibrationPoint(
    double Threshold,
    int Predicted,
    int Correct,
    int Relevant,
    double F1,
    int MissedLimit,
    int MissedThreshold,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] double? Cleared,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CalibrationRate? Precision,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CalibrationRate? Recall);

public sealed record CalibrationRate(double Rate, CalibrationInterval Confidence95);
public sealed record CalibrationInterval(double Low, double High);

public sealed record CalibrationPair(
    string Id,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] CalibrationLabel? Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.Never)] bool? Hint,
    [property: JsonPropertyName("left_text")] string LeftText,
    [property: JsonPropertyName("right_text")] string RightText,
    double Distance,
    int Rank,
    bool Stale);
