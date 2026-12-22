using System.Text.Json;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.ImportExport;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Tests.Api;
using Xunit;

namespace Voucha.Client.Core.Tests.ImportExport;

public sealed class ImportSkippedOutcomeTests
{
  [Theory]
  [InlineData("RELATION_LIMIT_REACHED", RssFeedImportErrorCode.RelationLimitReached)]
  [InlineData("ACCOUNT_SUSPENDED", RssFeedImportErrorCode.AccountSuspended)]
  public void RssErrorRowsDecodePublicCodes(string code, RssFeedImportErrorCode expected)
  {
    var json = $"{{\"input\":\"https://example.test/feed\",\"status\":\"error\",\"error_code\":\"{code}\"}}";
    var row = JsonSerializer.Deserialize<ImportResult>(json, VouchaApiJson.Options)!;
    Assert.Equal(expected, row.ErrorCode);
    Assert.Equal(ImportResultStatus.Error, row.Status);
    Assert.True(row.IsTerminalFailure());
    Assert.False(row.IsRetrying());
    var presentation = new ImportResultPresentation(row, UiLocalization.English);
    var text = expected == RssFeedImportErrorCode.RelationLimitReached
        ? UiLocalization.English.Localize(UiMessageKey.SharedRelationLimitFollow)
        : UiLocalization.English.Format(UiMessageKey.NativeSwiftImportExportFailed,
            ("error", UiText.Localized(UiMessageKey.NativeDotnetCsharpActionFailed)));
    Assert.Equal(text, presentation.LocalizedDisplayStatus);
    Assert.DoesNotContain(code, presentation.LocalizedDisplayStatus, StringComparison.Ordinal);
  }

  [Fact]
  public void TopicSkippedRefusalDecodesWithoutClaimingSuccess()
  {
    const string json = "{\"results\":[{\"input\":\"Travel\",\"status\":\"skipped\",\"error_code\":\"RELATION_LIMIT_REACHED\"}]}";
    var response = JsonSerializer.Deserialize<TopicImportResponse>(json, VouchaApiJson.Options)!;
    var row = Assert.Single(response.Results);
    Assert.Equal(ImportResultStatus.Skipped, row.Status);
    Assert.Equal(RssFeedImportErrorCode.RelationLimitReached, row.ErrorCode);
    Assert.True(row.IsTerminalFailure());
  }

  [Theory]
  [InlineData(ImportResultStatus.Error)]
  [InlineData(ImportResultStatus.Skipped)]
  public void RelationRefusalsUseFollowLimitTextInsteadOfServerCopy(ImportResultStatus status)
  {
    var row = new ImportResult("row", "Input", status, "RELATION_LIMIT_REACHED", null, null,
        RssFeedImportErrorCode.RelationLimitReached);
    var presentation = new ImportResultPresentation(row, UiLocalization.English);
    Assert.Null(presentation.ExternalContentError);
    Assert.Equal(UiLocalization.English.Localize(UiMessageKey.SharedRelationLimitFollow),
        presentation.LocalizedDisplayStatus);
  }

  [Fact]
  public async Task TopicRefusedRowsReportLimitCountsInsteadOfGenericFailure()
  {
    using var model = new ImportExportViewModel(ImportExportRouteContext.FromPath("/my/topics/import-export"), new OutcomeService());
    model.InputText = "Travel\nSkipped";
    await model.ImportAsync(TestContext.Current.CancellationToken);
    Assert.False(model.HasPartialFailures);
    Assert.Equal([ImportResultStatus.Followed, ImportResultStatus.Skipped], model.Results.Select(row => row.Status));
    Assert.Equal(ExpectedSummary(completed: 1, failed: 0, skipped: 1), model.ResultSummary);
  }

  [Theory]
  [InlineData(0, 2, false)]
  [InlineData(1, 1, false)]
  [InlineData(1, 2, true)]
  public async Task RssSummaryUsesBatchCountsWithSkippedAlreadyIncludedInFailed(int completed, int failed, bool partial)
  {
    using var model = new ImportExportViewModel(ImportExportRouteContext.FromPath("/my/sources/import-export"),
        new OutcomeService(completed, failed));
    model.InputText = "https://example.test/feed";
    await model.ImportAsync(TestContext.Current.CancellationToken);
    Assert.Equal(partial, model.HasPartialFailures);
    Assert.Equal(ExpectedSummary(completed, failed - 1, skipped: 1), model.ResultSummary);
    Assert.Equal(1, model.ProgressValue);
    Assert.Equal(1, model.Progress!.SkippedRows);
    Assert.Equal(failed, model.Progress.FailedRows);
    Assert.Single(model.Results); // A bounded page is not the batch summary.
    Assert.Equal(ImportResultStatus.Error, model.Results[0].Status);
    Assert.Equal(RssFeedImportErrorCode.RelationLimitReached, model.Results[0].ErrorCode);
    Assert.False(model.IsMonitoring);
    Assert.False(model.CanResume);
  }

  [Fact]
  public async Task TopicImportFixtureWithSkippedRowsShowsBothLimitTexts()
  {
    var service = new FixtureService();
    using var model = new ImportExportViewModel(ImportExportRouteContext.FromPath("/my/topics/import-export"), service);
    var changed = new List<string?>();
    model.PropertyChanged += (_, args) => changed.Add(args.PropertyName);
    model.InputText = "Local News";

    await model.ImportAsync(TestContext.Current.CancellationToken);

    Assert.Equal(ExpectedSummary(completed: 0, failed: 0, skipped: 1), model.ResultSummary);
    Assert.Contains(nameof(ImportExportViewModel.ResultSummary), changed);
    Assert.False(model.HasPartialFailures);
  }

  [Fact]
  public async Task SourceImportFixtureWithSkippedRowsShowsBothLimitTexts()
  {
    using var model = new ImportExportViewModel(ImportExportRouteContext.FromPath("/my/sources/import-export"),
        new FixtureService());
    model.InputText = "https://example.com/feed.xml";

    await model.ImportAsync(TestContext.Current.CancellationToken);

    Assert.Equal(ExpectedSummary(completed: 0, failed: 0, skipped: 1), model.ResultSummary);
    Assert.False(model.HasPartialFailures);
  }

  [Fact]
  public async Task FinishedSourceImportWithoutRefusalsOmitsTheSkippedSentence()
  {
    using var model = new ImportExportViewModel(ImportExportRouteContext.FromPath("/my/sources/import-export"),
        new OutcomeService(completed: 2, failed: 0, skipped: 0));
    model.InputText = "https://example.test/feed";
    Assert.Null(model.ResultSummary);

    await model.ImportAsync(TestContext.Current.CancellationToken);

    Assert.Equal(UiLocalization.English.Format(UiMessageKey.SharedRelationLimitImportResult,
        ("completed", UiText.Number(2)), ("failed", UiText.Number(0)), ("skipped", UiText.Number(0))),
        model.ResultSummary);
  }

  private static string ExpectedSummary(int completed, int failed, int skipped) =>
      UiLocalization.English.Format(UiMessageKey.SharedRelationLimitImportResult,
          ("completed", UiText.Number(completed)), ("failed", UiText.Number(failed)), ("skipped", UiText.Number(skipped))) +
      " " + UiLocalization.English.Format(UiMessageKey.SharedRelationLimitImportSkipped, ("count", UiText.Number(skipped)));

  private sealed class FixtureService : IImportExportService
  {
    private static T Fixture<T>(string id) =>
        JsonSerializer.Deserialize<T>(ApiFixtureLoader.LoadResponse(id), VouchaApiJson.Options)!;
    private static RssFeedImportStatus Status =>
        Fixture<RssFeedImportStatus>("native.relation-limits.rss-feeds.import.skipped");
    public Task<TopicImportResponse> ImportTopicsAsync(IReadOnlyList<string> names, CancellationToken cancellationToken) =>
        Task.FromResult(Fixture<TopicImportResponse>("native.relation-limits.topics.import.skipped"));
    public Task<RssFeedImportSubmission> SubmitSourcesAsync(SourceImportRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new RssFeedImportSubmission(Status.Import, new("/status", UriKind.Relative)));
    public Task<RssFeedImportStatus> GetSourceStatusAsync(string importId, string? after, CancellationToken cancellationToken) =>
        Task.FromResult(Status);
    public Task<ExportDocument> ExportTopicsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<ExportDocument> ExportSourcesAsync(string? feedType, SourceExportFormat format, CancellationToken cancellationToken) => throw new NotSupportedException();
  }

  private sealed class OutcomeService(int completed = 1, int failed = 1, int skipped = 1) : IImportExportService
  {
    private static ImportResult Skipped => new("row-1", "Skipped", ImportResultStatus.Skipped, null, null, null,
        RssFeedImportErrorCode.RelationLimitReached);
    private RssFeedImportSummary Summary => new("batch", completed + failed, completed, failed, 0,
        DateTimeOffset.UnixEpoch, DateTimeOffset.UnixEpoch, SkippedRows: skipped);
    public Task<TopicImportResponse> ImportTopicsAsync(IReadOnlyList<string> names, CancellationToken cancellationToken) =>
        Task.FromResult(new TopicImportResponse([new(null, "Travel", ImportResultStatus.Followed, null, null, null), Skipped]));
    public Task<RssFeedImportSubmission> SubmitSourcesAsync(SourceImportRequest request, CancellationToken cancellationToken) =>
        Task.FromResult(new RssFeedImportSubmission(Summary, new("/status", UriKind.Relative)));
    public Task<RssFeedImportStatus> GetSourceStatusAsync(string importId, string? after, CancellationToken cancellationToken) =>
        Task.FromResult(new RssFeedImportStatus(Summary, [Skipped with { Status = ImportResultStatus.Error }], new(null, false, null)));
    public Task<ExportDocument> ExportTopicsAsync(CancellationToken cancellationToken) => throw new NotSupportedException();
    public Task<ExportDocument> ExportSourcesAsync(string? feedType, SourceExportFormat format, CancellationToken cancellationToken) => throw new NotSupportedException();
  }
}
