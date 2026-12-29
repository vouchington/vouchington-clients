using Voucha.Client.Core.Api;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.Core.Search;

public sealed partial class OmnisearchViewModel
{
  private string? errorMessage;
  private int? searchWordLimit;

  public string? ErrorMessage
  {
    get => searchWordLimit is int limit
        ? F(localization, UiMessageKey.SharedSearchWordLimit, ("max", limit))
        : errorMessage;
    private set
    {
      if (errorMessage == value && searchWordLimit is null) return;
      searchWordLimit = null;
      errorMessage = value;
      OnPropertyChanged();
      OnPropertyChanged(nameof(HasError));
    }
  }

  public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);

  private void ShowSearchError(Exception ex)
  {
    if (ex is VouchaApiException
        {
          StatusCode: System.Net.HttpStatusCode.UnprocessableEntity,
          ErrorCode: "NAME_SEARCH_TOO_LONG",
          ErrorLimit: > 0,
        } failure)
    {
      searchWordLimit = failure.ErrorLimit;
      OnPropertyChanged(nameof(ErrorMessage));
      OnPropertyChanged(nameof(HasError));
    }
    else
    {
      ErrorMessage = ex.Message;
    }
  }
}
