using System.Diagnostics.CodeAnalysis;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Navigation;
using Voucha.Client.Core.Localization;
using Voucha.Client.Core.Settings;

namespace Voucha.Client.App.Pages;

internal sealed class MembershipPlansPage : ContentPage
{
  private readonly List<(Label Label, MembershipBenefitBullet Benefit)> benefits = [];
  private UiLocaleVersion? localeVersion;

  private MembershipPlanLoader? loader;
  private long revision;

  private MembershipPlansPage() => UiCopy.Bind(this, TitleProperty, UiMessageKey.NativeSwiftMembershipMembership);

  public MembershipPlansPage(IReadOnlyList<MembershipPlanCard> cards) : this() => Render(cards);

  internal static Task? TryOpenAsync(NativeDeepLinkResolution resolution, INavigation navigation, Func<VouchaApiClient> resolveClient)
  {
    if (!resolution.CanNavigate || resolution.DestinationId != NativeRouteDestinationId.Plans) return null;
    var client = resolveClient();
    return navigation.PushAsync(new MembershipPlansPage { loader = new MembershipPlanLoader(client.FetchMembershipPlansAsync) });
  }

  [SuppressMessage("Design", "CA1031:Do not catch general exception types",
      Justification = "A malformed catalog or failed request must leave a retryable page without displaying server details.")]
  private async Task LoadAsync()
  {
    if (loader is not { IsLoading: false } request) return;
    var attempt = ++revision;
    Content = new ActivityIndicator { IsRunning = true };
    try
    {
      var catalog = await request.LoadAsync().ConfigureAwait(true);
      if (attempt != revision) return;
      if (catalog is not null)
      {
        Render(new MembershipPlanComparison(UiCopy.CurrentLocalization).Cards(catalog));
        loader = null;
        return;
      }
    }
    catch (Exception)
    {
      if (attempt != revision) return;
      benefits.Clear();
    }
    var retry = UiCopy.Bind(new Button(), Button.TextProperty, UiMessageKey.NativeCommonRetry);
    retry.Clicked += async (_, _) => await LoadAsync().ConfigureAwait(true);
    Content = new VerticalStackLayout
    {
      Padding = 20,
      Spacing = 16,
      Children = { UiCopy.Bind(new Label(), Label.TextProperty, UiMessageKey.NativeSwiftMembershipPlansLoadFailure), retry },
    };
  }

  private void Render(IReadOnlyList<MembershipPlanCard> cards)
  {
    var plans = new VerticalStackLayout { Padding = 20, Spacing = 16 };
    foreach (var card in cards)
    {
      var content = new VerticalStackLayout { Spacing = 6 };
      content.Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold, FontSize = 20 }, Label.TextProperty, card.Name));
      foreach (var benefit in card.Benefits)
      {
        var label = new Label { Text = benefit.Text, LineBreakMode = LineBreakMode.WordWrap };
        benefits.Add((label, benefit));
        content.Add(label);
      }
      plans.Add(content);
    }
    Content = new ScrollView { Content = plans };
  }

  protected override void OnAppearing()
  {
    base.OnAppearing();
    localeVersion = UiCopy.LocaleVersion;
    if (localeVersion is not null) localeVersion.PropertyChanged += OnLocaleChanged;
    RefreshBenefits();
    if (loader is not null) _ = LoadAsync();
  }

  protected override void OnDisappearing()
  {
    ++revision;
    loader?.Cancel();
    if (localeVersion is not null) localeVersion.PropertyChanged -= OnLocaleChanged;
    base.OnDisappearing();
  }

  private void OnLocaleChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs args) => RefreshBenefits();

  private void RefreshBenefits()
  {
    foreach (var (label, benefit) in benefits) label.Text = benefit.Text;
  }
}
