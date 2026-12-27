using Voucha.Client.Core.Api;

namespace Voucha.Client.App.Pages;

public partial class PostDetailPage
{
  private bool editActive;

  internal async Task RunEditAsync(Func<Task> edit)
  {
    if (editActive) return;
    editActive = true;
    try
    {
      await edit().ConfigureAwait(true);
    }
    finally
    {
      editActive = false;
    }
  }

  internal static async Task RunMutationAsync(Func<Task> mutation, Func<string, Task> showFailure)
  {
    try
    {
      await mutation().ConfigureAwait(true);
    }
    catch (Exception ex) when (ex is VouchaApiException or HttpRequestException or InvalidOperationException or UnauthorizedAccessException)
    {
      System.Diagnostics.Debug.WriteLine(ex);
      await showFailure(ex.Message).ConfigureAwait(true);
    }
  }
}
