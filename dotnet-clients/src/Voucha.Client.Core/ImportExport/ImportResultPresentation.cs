using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.ImportExport;

public sealed record ImportResultPresentation(
    ImportResult Result,
    IUiLocalization Localization)
{
  public string UserInput => Result.Input;

  public string LocalizedDisplayStatus => Localization.Resolve(StatusText());

  public string? ExternalContentError => Result.IsRelationLimitRefusal()
      ? null
      : Result.Error;

  private UiText StatusText() => Result.Status switch
  {
    ImportResultStatus.Error or ImportResultStatus.Skipped when Result.IsRelationLimitRefusal() =>
        UiText.Localized(UiMessageKey.SharedRelationLimitFollow),
    ImportResultStatus.Pending when Result.IsRetrying() =>
        UiText.Localized(
            UiMessageKey.NativeSwiftImportExportRetrying,
            ("error", string.IsNullOrWhiteSpace(Result.Error)
                ? UiText.Localized(UiMessageKey.NativeDotnetCsharpActionFailed)
                : UiText.ExternalContent(Result.Error))),
    ImportResultStatus.Pending =>
        UiText.Localized(UiMessageKey.NativeSwiftImportExportPending),
    ImportResultStatus.Followed =>
        UiText.Localized(UiMessageKey.NativeSwiftImportExportFollowed),
    ImportResultStatus.Imported =>
        UiText.Localized(UiMessageKey.NativeSwiftImportExportImported),
    ImportResultStatus.SourceCreated =>
        UiText.Localized(UiMessageKey.NativeSwiftImportExportSourceCreated),
    ImportResultStatus.RecommendationCreated =>
        UiText.Localized(UiMessageKey.NativeSwiftImportExportRecommendationCreated),
    ImportResultStatus.AlreadyFollowing =>
        UiText.Localized(UiMessageKey.NativeSwiftImportExportAlreadyFollowing),
    _ => UiText.Localized(
        UiMessageKey.NativeSwiftImportExportFailed,
        ("error", Result.Status == ImportResultStatus.Skipped ||
            string.IsNullOrWhiteSpace(Result.Error)
            ? UiText.Localized(UiMessageKey.NativeDotnetCsharpActionFailed)
            : UiText.ExternalContent(Result.Error))),
  };
}
