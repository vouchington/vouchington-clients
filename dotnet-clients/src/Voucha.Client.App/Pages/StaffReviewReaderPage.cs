using System.Globalization;
using Voucha.Client.Core.Auth;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Moderation;
using Voucha.Client.Core.Support;

namespace Voucha.Client.App.Pages;

internal class StaffReviewReaderPage : ContentPage
{
  private readonly StaffReviewAccess access;
  private readonly StaffReviewReader model;
  private readonly VerticalStackLayout list = new() { Padding = 16, Spacing = 12 };
  private CancellationTokenSource? active;

  internal StaffReviewReaderPage(StaffReviewAccess access, string? userId)
  {
    this.access = access;
    model = new StaffReviewReader(access, userId);
    SetDynamicResource(TitleProperty, model.Title.Value);
    Content = new ScrollView { Content = list };
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    access.Sessions.SessionChanged += OnSessionChanged;
    _ = PageLoadGuard.RunAsync(LoadMoreAsync);
  }

  protected override void OnDisappearing()
  {
    access.Sessions.SessionChanged -= OnSessionChanged;
    Clear();
    base.OnDisappearing();
  }

  internal void OnSessionChanged(object? sender, SessionChangedEventArgs args)
  {
    if (!access.Allows(args.Snapshot)) Dispatcher.Dispatch(Clear);
  }

  private void Clear()
  {
    var request = active;
    active = null;
    model.Clear();
    list.Children.Clear();
    request?.Cancel();
  }

  internal async Task LoadMoreAsync()
  {
    if (!access.Authorized)
    {
      Clear();
      return;
    }
    if (active is not null) return;
    using var request = new CancellationTokenSource();
    active = request;
    try
    {
      var loading = model.LoadMoreAsync(request.Token);
      Render();
      await loading.ConfigureAwait(true);
      if (active == request) Render();
    }
    finally
    {
      if (active == request) active = null;
    }
  }

  private static Label LocalizedLabel(Func<string> text)
  {
    if (UiCopy.LocaleVersion is not { } version) return new Label { Text = text() };
    var label = new Label();
    label.SetBinding(Label.TextProperty, new Binding(nameof(UiLocaleVersion.Version),
        converter: new RowTextConverter(text), source: version));
    return label;
  }

  private sealed class RowTextConverter(Func<string> text) : IValueConverter
  {
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => text();

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
  }

  private void Render()
  {
    list.Children.Clear();
    if (!access.Authorized) return;
    if (model.Denied)
    {
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeDotnetModerationRebasedRestrictedTarget));
      return;
    }
    foreach (var row in model.Rows)
    {
      var card = new VerticalStackLayout { Spacing = 4 };
      var person = LocalizedLabel(() =>
          ModerationLabels.Person(row.DisplayName, row.Username, UiCopy.CurrentLocalization, row.Deleted));
      person.FontAttributes = FontAttributes.Bold;
      card.Add(person);
      card.Add(LocalizedLabel(() => UiCopy.FormatDateTime(row.At)));
      if (row.NoticeId is { } notice && row.ImageId is { } image)
      {
        card.Add(LocalizedLabel(() => UiCopy.Format(UiMessageKey.NativeCopyrightNoticesCase, ("id", UiText.Verbatim(notice)))));
        card.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftSettingsImageId));
        card.Add(new Label { Text = UiCopy.Resolve(UiText.Verbatim(image)) });
      }
      if (!string.IsNullOrWhiteSpace(row.Community))
        card.Add(new Label { Text = UiCopy.Resolve(UiText.UserContent(row.Community)) });
      if (row.Body is not null) card.Add(new Label { Text = UiCopy.Resolve(UiText.UserContent(row.Body)) });
      list.Add(card);
    }
    if (model.Clipped)
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeCopyrightNoticesMoreMatches));
    if (model.IsLoading)
    {
      list.Add(new ActivityIndicator { IsRunning = true });
      return;
    }
    if (model.Failed)
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeDotnetCsharpActionFailed));
    if (model.HasMore)
    {
      var more = UiCopy.Bind(new Button { AutomationId = "staff-read-more" }, Button.TextProperty,
          model.Failed ? UiMessageKey.NativeSwiftCommonTryAgain : UiMessageKey.NativeSwiftCommonLoadMore);
      more.Clicked += (_, _) => _ = PageLoadGuard.RunAsync(LoadMoreAsync);
      list.Add(more);
    }
    else if (model.Rows.Count == 0 && !model.Clipped)
      list.Add(UiCopy.Bind(new Label(), Label.TextProperty, model.Empty));
  }
}
