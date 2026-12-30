namespace Voucha.Client.Core.Api;

public static partial class VouchaApiEndpoints
{
  private const string CalibrationPath = "/api/v1/embedding-calibration";

  public static ApiRequest Calibration(CalibrationField field) =>
      Get(CalibrationPath, Query(("field", field switch
      {
        CalibrationField.StoryDistance => "story_distance",
        CalibrationField.TopicDistance => "topic_distance",
        CalibrationField.SpamSimilarity => "spam_similarity",
        CalibrationField.BanEvasionSimilarity => "ban_evasion_similarity",
        CalibrationField.SearchDistance => "search_distance",
        _ => throw new ArgumentOutOfRangeException(nameof(field)),
      })));

  public static ApiRequest SampleCalibration(CalibrationField field) =>
      new(HttpMethod.Post, $"{CalibrationPath}/samples") { Body = new { field } };

  public static ApiRequest LabelCalibration(CalibrationField field, string id, CalibrationLabel label) =>
      new(HttpMethod.Post, $"{CalibrationPath}/labels") { Body = new { field, id, label } };

  public static ApiRequest ApplyCalibration(CalibrationField field, double threshold) =>
      new(HttpMethod.Post, $"{CalibrationPath}/applied-thresholds") { Body = new { field, threshold } };
}
