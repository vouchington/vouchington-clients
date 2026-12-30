using System.Reflection;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.ImportExport;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class SourceImportRecoveryTests
{
  [Theory]
  [InlineData(SourceImportFormat.Csv, "url,title", false)]
  [InlineData(SourceImportFormat.Opml, "<opml><body /></opml>", false)]
  [InlineData(SourceImportFormat.Csv, "   ", false)]
  [InlineData(SourceImportFormat.Csv, "url,title\nhttps://example.test/rss,News", true)]
  public async Task EmptyFeedFilesExplainTheFailureAndKeepTheInput(SourceImportFormat format, string input, bool submitted)
  {
    DispatcherProvider.SetCurrent(new ImmediateDispatcherProvider());
    _ = new Application
    {
      Resources =
      {
        ["Title"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
      },
    };
    using var controller = new UiLocaleController(new StubDeviceLanguageProvider("en"));
    var service = DispatchProxy.Create<IImportExportService, EmptySourceService>();
    var files = DispatchProxy.Create<IImportExportFileAdapter, EmptySourceService>();
    using var page = new ImportExportPage(
        ImportExportRouteContext.FromPath("/my/news-sources/import-export"), service, files, new UiLocalization(controller), controller);
    var model = Assert.IsType<ImportExportViewModel>(page.BindingContext);
    model.SelectedSourceExportFeedType = SourceExportFeedType.Podcast;
    model.SelectedSourceExportFeedTypeOption = null;
    Assert.Equal(SourceExportFeedType.Podcast, model.SelectedSourceExportFeedType);
    model.SourceImportFormat = format;
    model.InputText = input;
    await model.ImportAsync(TestContext.Current.CancellationToken);
    Assert.Equal(submitted, ((EmptySourceService)service).Submitted);
    Assert.Equal(input, model.InputText);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == "No feeds were found in this file.");
  }

  public class EmptySourceService : DispatchProxy
  {
    public bool Submitted { get; private set; }
    protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
    {
      if (targetMethod?.Name != nameof(IImportExportService.SubmitSourcesAsync)) throw new NotSupportedException();
      Submitted = true;
      throw new VouchaApiException(System.Net.HttpStatusCode.BadRequest, """{"code":"IMPORT_FILE_HAS_NO_FEEDS"}""");
    }
  }
}
