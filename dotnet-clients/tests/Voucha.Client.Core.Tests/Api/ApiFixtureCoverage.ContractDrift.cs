using Voucha.Client.Core.Api;

namespace Voucha.Client.Core.Tests.Api;

internal static partial class ApiFixtureCoverage
{
  private static Dictionary<string, Type> WithContractDriftFixtures(this Dictionary<string, Type> registry)
  {
    registry["native.topics.hierarchy"] = typeof(TopicResponse);
    registry["native.topics.hierarchy.parents"] = typeof(TopicResponse);
    registry["native.topics.hierarchy.children"] = typeof(TopicResponse);
    registry["native.copyright.repeat-infringer-accounts"] = typeof(CopyrightRepeatInfringerAccountsResponse);
    registry["web.copyright.email-notice-association-search"] = typeof(CopyrightAssociationTargetsResponse);
    registry["web.copyright.staff-queue.default"] = typeof(CopyrightStaffQueueResponse);
    foreach (var suffix in new[] { "report", "sample", "label", "apply" })
      registry["native.calibration." + suffix] = typeof(CalibrationReport);
    registry["engineering.admin.classifiers.list"] = typeof(ListResponse<StaffClassifier>);
    registry["web.admin.psql.jobs.classifier-range"] = typeof(EngineeringSuccessResponse);
    registry["native.moderation.report-integrity.flag"] = typeof(ReportIntegrityFlagResponse);
    const string prefix = "native.moderation.report-integrity.penalties.";
    registry[prefix + "review"] = typeof(ReportAbusePenaltyResponse);
    foreach (var suffix in new[] { "review-due", "review-due.page-1", "review-due.page-2" })
      registry[prefix + suffix] = typeof(ReportIntegrityPenaltiesResponse);
    return registry;
  }

  private static Dictionary<string, ApiRequest> WithContractDriftEndpoints(this Dictionary<string, ApiRequest> registry)
  {
    registry["native.topics.hierarchy"] = VouchaApiEndpoints.Topic("test-topic");
    registry["native.topics.hierarchy.parents"] = VouchaApiEndpoints.TopicHierarchy(
        "test-topic", TopicHierarchySide.Parents, "parent+/=");
    registry["native.topics.hierarchy.children"] = VouchaApiEndpoints.TopicHierarchy(
        "test-topic", TopicHierarchySide.Children, "child+/=");
    registry["native.copyright.repeat-infringer-accounts"] = VouchaApiEndpoints.CopyrightRepeatInfringerAccounts(
        ApiFixtureLoader.RouteParameterValue("native.copyright.repeat-infringer-accounts", "id"));
    registry["web.copyright.email-notice-association-search"] = VouchaApiEndpoints.CopyrightAssociationTargets("Claimant");
    registry["web.copyright.staff-queue.default"] = VouchaApiEndpoints.CopyrightStaffQueue();
    const CalibrationField field = CalibrationField.TopicDistance;
    registry["native.calibration.report"] = VouchaApiEndpoints.Calibration(field);
    registry["native.calibration.sample"] = VouchaApiEndpoints.SampleCalibration(field);
    registry["native.calibration.label"] = VouchaApiEndpoints.LabelCalibration(
        field, "00000000-0000-7000-8000-000000000941", CalibrationLabel.Same);
    registry["native.calibration.apply"] = VouchaApiEndpoints.ApplyCalibration(field, 0.1251);
    registry["engineering.admin.classifiers.list"] = VouchaApiEndpoints.StaffClassifiers();
    registry["web.admin.psql.jobs.classifier-range"] = VouchaApiEndpoints.EnqueuePsqlJob(
        new PsqlJobBody("createPartitions", new PsqlClassifierRange("2020-02-01", "2020-02-02", 100)));
    registry["native.moderation.report-integrity.flag"] = VouchaApiEndpoints.ReportIntegrityFlag("report-flag-1");
    const string prefix = "native.moderation.report-integrity.penalties.";
    var id = ApiFixtureLoader.RouteParameterValue(prefix + "review", "id");
    registry[prefix + "review"] = VouchaApiEndpoints.ReviewReportIntegrityPenalty(id);
    foreach (var suffix in new[] { "review-due", "review-due.page-1", "review-due.page-2" })
    {
      var fixture = ApiFixtureLoader.DotnetCoreRouteFixtures.Single(row => row.Id == prefix + suffix);
      fixture.Query.TryGetValue("after", out var after);
      int? limit = fixture.Query.TryGetValue("limit", out var value) ? int.Parse(value, System.Globalization.CultureInfo.InvariantCulture) : null;
      registry[fixture.Id] = VouchaApiEndpoints.ReportIntegrityPenaltyReviewsDue(after, limit);
    }
    return registry;
  }
}
