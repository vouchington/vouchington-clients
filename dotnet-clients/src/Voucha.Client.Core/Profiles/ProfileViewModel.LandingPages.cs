using Voucha.Client.Core.Api;
using Voucha.Client.Core.LandingPages;

namespace Voucha.Client.Core.Profiles;

public sealed partial class ProfileViewModel
{
  private IReadOnlyList<LandingPageRow> adminLandingPages = [];
  private int adminPagesRevision;
  private bool canViewAdminLandingPages;
  private string? adminLandingPagesError;

  public IReadOnlyList<LandingPageRow> AdminLandingPages
  {
    get => adminLandingPages;
    private set => SetProperty(ref adminLandingPages, value);
  }

  public bool CanViewAdminLandingPages
  {
    get => canViewAdminLandingPages;
    private set => SetPropertyAndNotify(ref canViewAdminLandingPages, value, nameof(CanShowAdminLandingPages));
  }

  public bool CanShowAdminLandingPages => CanViewAdminLandingPages && IsOverviewScope;

  public string? AdminLandingPagesError
  {
    get => adminLandingPagesError;
    private set
    {
      if (SetProperty(ref adminLandingPagesError, value))
      {
        OnPropertyChanged(nameof(HasAdminLandingPagesError));
      }
    }
  }

  public bool HasAdminLandingPagesError => !string.IsNullOrWhiteSpace(AdminLandingPagesError);

  public void ClearAdminLandingPages()
  {
    adminPagesRevision++;
    CanViewAdminLandingPages = false;
    AdminLandingPages = [];
    AdminLandingPagesError = null;
  }

  public async Task LoadAdminLandingPagesAsync(
      string userId,
      bool canView,
      CancellationToken cancellationToken = default)
  {
    if (!canView || string.IsNullOrWhiteSpace(userId))
    {
      ClearAdminLandingPages();
      return;
    }
    var revision = ++adminPagesRevision;
    CanViewAdminLandingPages = true;
    AdminLandingPagesError = null;

    try
    {
      var response = await landingPagesService.FetchAdminUserLandingPagesAsync(userId, cancellationToken).ConfigureAwait(true);
      if (revision != adminPagesRevision) return;
      AdminLandingPages = response.Results.Select(LandingPageRow.FromPage).ToArray();
    }
    catch (OperationCanceledException)
    {
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException)
    {
      if (revision != adminPagesRevision) return;
      AdminLandingPages = [];
      AdminLandingPagesError = ex.Message;
    }
  }
}
