using Voucha.Client.Core.Api;
using Voucha.Client.Core.ImportExport;
using Xunit;

namespace Voucha.Client.Core.Tests.ImportExport;

public sealed partial class ImportExportViewModelTests
{
  [Theory]
  [InlineData("url,title", false)]
  [InlineData("url,title\nhttps://example.test/rss,News", true)]
  public async Task EmptySourceFilePreservesInputAndAvoidsPolling(string text, bool submitted)
  {
    var service = new FakeImportExportService { PendingSubmission = new(TaskCreationOptions.RunContinuationsAsynchronously) };
    using var model = SourceModel(service, (_, _) => Task.CompletedTask);
    model.SourceImportFormat = SourceImportFormat.Csv;
    model.InputText = text;
    var import = model.ImportAsync(TestContext.Current.CancellationToken);
    Assert.Equal(submitted ? 1 : 0, service.SubmitCalls);
    if (submitted)
      service.PendingSubmission.SetException(new VouchaApiException(System.Net.HttpStatusCode.BadRequest,
          """{"code":"IMPORT_FILE_HAS_NO_FEEDS"}"""));
    await import;
    Assert.Equal("No feeds were found in this file.", model.ErrorMessage);
    Assert.Equal(text, model.InputText);
    Assert.Equal(0, service.StatusCalls);
    Assert.False(model.IsBusy);
  }
}
