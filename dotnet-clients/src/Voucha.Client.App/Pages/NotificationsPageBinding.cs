using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Notifications;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

public sealed class NotificationsPageBinding : LoadablePageBinding<NotificationRow>
{
  private readonly NotificationsViewModel viewModel;

  public NotificationsPageBinding(NotificationsViewModel viewModel, Func<Task> refresh) : base(refresh)
  {
    this.viewModel = viewModel;
    // Only surface the view-model changes this page binds to.
    viewModel.PropertyChanged += (_, e) =>
    {
      if (e.PropertyName == nameof(NotificationsViewModel.UnreadBadge)) OnPropertyChanged(nameof(UnreadBadge));
      if (string.IsNullOrEmpty(e.PropertyName) ||
          e.PropertyName == nameof(NotificationsViewModel.Items) ||
          e.PropertyName == nameof(NotificationsViewModel.HasError) ||
          e.PropertyName == nameof(NotificationsViewModel.ErrorMessage) ||
          e.PropertyName == nameof(NotificationsViewModel.IsLoading) ||
          e.PropertyName == nameof(NotificationsViewModel.HasMore))
      {
        NotifyLoadStateChanged();
        OnPropertyChanged(nameof(HasMore));
        OnPropertyChanged(nameof(PaginationIsLoading));
      }

      if (string.IsNullOrEmpty(e.PropertyName) ||
          e.PropertyName == nameof(NotificationsViewModel.CanMarkAllRead))
      {
        OnPropertyChanged(nameof(CanMarkAllRead));
      }
    };
  }

  public override IReadOnlyList<NotificationRow> Items => viewModel.Items;

  public override bool HasError => viewModel.HasError;

  public override string? ErrorMessage => viewModel.ErrorMessage;

  public UiCappedCount? UnreadBadge => viewModel.UnreadBadge;

  public bool CanMarkAllRead => viewModel.CanMarkAllRead;

  public bool HasMore => viewModel.HasMore;

  public bool PaginationIsLoading => viewModel.IsLoading;

  protected override bool IsLoading => viewModel.IsLoading;
}
