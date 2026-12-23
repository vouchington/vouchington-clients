using System.Collections;
using System.Net;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Dispatching;
using Microsoft.Extensions.DependencyInjection;
using Voucha.Client.App.Pages;
using Voucha.Client.Core.Api;
using Voucha.Client.Core.Engineering;
using Voucha.Client.Core.FeatureFlags;
using Voucha.Client.Core.Localization;
using Xunit;

namespace Voucha.Client.App.Tests;

[Collection(MauiPageTestCollection.Name)]
public sealed class DynamicConfigPageTests
{
  [Fact]
  public async Task RendersSearchSelectionTypedControlsAndReadOnlyState()
  {
    var service = new PageService { Selected = TypedNamespace(canUpdate: false) };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    viewModel.SearchText = "typed";
    var page = CreatePage(viewModel);

    var search = Find<SearchBar>(page, "dynamic-config-namespace-search");
    var namespaces = Find<CollectionView>(page, "dynamic-config-namespaces");
    Assert.Equal("typed", search.Text);
    Assert.Equal(
        "typed-config",
        Assert.Single(
            Assert.IsAssignableFrom<IEnumerable>(namespaces.ItemsSource)
                .Cast<DynamicConfigNamespaceOption>()).ProtocolNamespace);
    Assert.Contains(
        VisualTreeElements.Descendants<Label>(page),
        label => label.Text == UiLocalization.English.Localize(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsReadOnly));
    Assert.False(Find<Switch>(page, "dynamic-config-enabled-global").IsEnabled);
    Assert.Equal(Keyboard.Numeric, Find<Entry>(page, "dynamic-config-threshold-value").Keyboard);
    Assert.False(Find<Button>(page, "dynamic-config-threshold-save").IsEnabled);
    Assert.Equal(
        UiLocalization.English.Format(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsNumberRange,
            ("kind", UiLocalization.English.Localize(
                UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsNumber)),
            ("minimum", 0),
            ("maximum", 1)),
        Find<Label>(page, "dynamic-config-threshold-constraint").Text);
    Assert.Equal(
        UiLocalization.English.Format(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsNumberRange,
            ("kind", UiLocalization.English.Localize(
                UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsWholeNumber)),
            ("minimum", 1),
            ("maximum", 100)),
        Find<Label>(page, "dynamic-config-limit-constraint").Text);
    Assert.DoesNotContain(VisualTreeElements.Descendants<Picker>(page), picker => picker.AutomationId?.EndsWith("-override", StringComparison.Ordinal) == true);
  }

  [Fact]
  public async Task RendersValidationForStringIntegerAndNumberEditors()
  {
    var service = new PageService { Selected = TypedNamespace(canUpdate: true) };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    var text = Find<Entry>(page, "dynamic-config-mode-value");
    text.Text = "observe";
    Assert.Equal("observe", viewModel.Fields.Single(field => field.Name == "mode").Draft);

    var integer = Find<Entry>(page, "dynamic-config-limit-value");
    integer.Text = "5.5";
    Find<Button>(page, "dynamic-config-limit-save").SendClicked();
    await PageTestWait.WaitUntilAsync(() => viewModel.Fields.Single(field => field.Name == "limit").HasValidationError);
    Assert.Equal(
        UiLocalization.English.Localize(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsWholeNumber),
        Find<Label>(page, "dynamic-config-limit-validation").Text);

    var number = Find<Entry>(page, "dynamic-config-threshold-value");
    number.Text = "1.5";
    Find<Button>(page, "dynamic-config-threshold-save").SendClicked();
    await PageTestWait.WaitUntilAsync(() => viewModel.Fields.Single(field => field.Name == "threshold").HasValidationError);
    Assert.Equal(
        UiLocalization.English.Format(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsMaximumInput,
            ("value", 1)),
        Find<Label>(page, "dynamic-config-threshold-validation").Text);
  }

  [Fact]
  public async Task FailedBooleanMutationRestoresRenderedSwitchAndShowsError()
  {
    var service = new PageService
    {
      Selected = FeatureFlagsNamespace(),
      UpdateFailure = new HttpRequestException("test failure"),
    };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    var toggle = Find<Switch>(page, "dynamic-config-fediverse-global");
    toggle.IsToggled = true;

    await PageTestWait.WaitUntilAsync(() => viewModel.HasError && !viewModel.IsSaving && !toggle.IsToggled);
    Assert.False(toggle.IsToggled);
    Assert.False(Find<Switch>(page, "dynamic-config-fediverse-global").IsToggled);
    var expectedError = UiLocalization.English.Format(
        UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdateFailedReason,
        ("error", UiText.ExternalContent("test failure")));
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text == expectedError);
  }

  [Fact]
  public async Task HistoryNeverShowsTheAccountIdOfAnEditorWithoutUsername()
  {
    var service = new PageService { Selected = FeatureFlagsNamespace(), HistoryUsername = null };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    var history = Assert.Single(VisualTreeElements.Descendants<Label>(page),
        label => label.Text?.Contains("fediverse: false → true", StringComparison.Ordinal) == true);
    Assert.Contains("Deleted user", history.Text, StringComparison.Ordinal);
    Assert.DoesNotContain("editor-account-id", history.Text, StringComparison.Ordinal);
  }

  [Fact]
  public async Task ChangedGlobalWriteLocksControlsAndRefreshesRenderedHistory()
  {
    var service = new PageService { Selected = FeatureFlagsNamespace(), HoldUpdate = true, Changed = true };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    Find<Switch>(page, "dynamic-config-fediverse-global").IsToggled = true;
    await service.UpdateStarted.Task.WaitAsync(TestContext.Current.CancellationToken);
    Assert.False(Find<Switch>(page, "dynamic-config-fediverse-global").IsEnabled);
    service.ReleaseUpdate();
    await PageTestWait.WaitUntilAsync(() =>
        !viewModel.IsSaving &&
        viewModel.FeedbackMessage == UiLocalization.English.Localize(
            UiMessageKey.NativeSwiftDynamicConfigFeatureFlagsUpdated));

    Assert.Equal(2, service.HistoryCalls);
    Assert.True(Find<Switch>(page, "dynamic-config-fediverse-global").IsToggled);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text?.Contains("fediverse: false → true", StringComparison.Ordinal) == true);
  }

  [Fact]
  public async Task FailedTextAndNumericWritesRetainRenderedDrafts()
  {
    var service = new PageService
    {
      Selected = TypedNamespace(canUpdate: true),
      UpdateFailure = new HttpRequestException("write rejected"),
    };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    var text = Find<Entry>(page, "dynamic-config-mode-value");
    text.Text = "observe";
    Find<Button>(page, "dynamic-config-mode-save").SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.UpdateCalls == 1 && !viewModel.IsSaving);
    Assert.Equal("observe", text.Text);
    Assert.Equal("observe", viewModel.Fields.Single(field => field.Name == "mode").Draft);

    var number = Find<Entry>(page, "dynamic-config-threshold-value");
    number.Text = "0.7";
    Find<Button>(page, "dynamic-config-threshold-save").SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.UpdateCalls == 2 && !viewModel.IsSaving);
    Assert.Equal("0.7", number.Text);
    Assert.Equal("0.7", viewModel.Fields.Single(field => field.Name == "threshold").Draft);
  }

  [Fact]
  public async Task SelectionInFlightKeepsPriorControlsRenderedDisabledAndUnableToMutate()
  {
    var token = TestContext.Current.CancellationToken;
    var service = new PageService
    {
      Selected = TypedNamespace(canUpdate: true),
      SlowNamespace = "other-config",
    };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(token);
    var page = CreatePage(viewModel);

    var selection = viewModel.SelectAsync("other-config", token);
    await service.SelectionStarted.Task.WaitAsync(token);

    Assert.True(viewModel.IsSelecting);
    Assert.NotEmpty(VisualTreeElements.Descendants<Entry>(page));
    Assert.NotEmpty(VisualTreeElements.Descendants<Switch>(page));
    Assert.All(VisualTreeElements.Descendants<Entry>(page), entry => Assert.False(entry.IsEnabled));
    Assert.All(VisualTreeElements.Descendants<Switch>(page), toggle => Assert.False(toggle.IsEnabled));
    Assert.All(
        VisualTreeElements.Descendants<Button>(page).Where(button =>
            button.AutomationId?.EndsWith("-save", StringComparison.Ordinal) == true),
        button => Assert.False(button.IsEnabled));

    Find<Switch>(page, "dynamic-config-enabled-global").IsToggled = true;
    Find<Button>(page, "dynamic-config-mode-save").SendClicked();
    await Task.Yield();
    Assert.Equal(0, service.UpdateCalls);
    Assert.False(Find<Switch>(page, "dynamic-config-enabled-global").IsToggled);

    service.ReleaseSelection();
    await selection;
    Assert.False(viewModel.IsSelecting);
    Assert.True(Find<Switch>(page, "dynamic-config-enabled-global").IsEnabled);
    Assert.True(Find<Button>(page, "dynamic-config-mode-save").IsEnabled);
  }

  [Fact]
  public async Task ConflictShowsTheCurrentValueAndRetriesFromItsButton()
  {
    var service = new PageService
    {
      Selected = TypedNamespace(canUpdate: true),
      UpdateFailure = new VouchaApiException(
          HttpStatusCode.Conflict,
          """{"code":"DYNAMIC_CONFIG_CONFLICT","message":"Changed","current":{"mode":"enforce"}}"""),
    };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    Find<Entry>(page, "dynamic-config-mode-value").Text = "observe";
    Find<Button>(page, "dynamic-config-mode-save").SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.UpdateCalls == 1 && !viewModel.IsSaving);

    Assert.Equal("observe", Find<Entry>(page, "dynamic-config-mode-value").Text);
    Assert.Equal("Stored value: enforce", Find<Label>(page, "dynamic-config-mode-current").Text);
    Assert.Contains(VisualTreeElements.Descendants<Label>(page), label => label.Text ==
        "Another admin changed this setting or a related setting. The current value is enforce. Review it before saving again.");

    Find<Button>(page, "dynamic-config-mode-retry").SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.UpdateCalls == 2 && !viewModel.IsSaving);
    Assert.Equal(DynamicConfigValues.From("enforce"), service.LastExpected);
  }

  [Fact]
  public async Task ConflictWithManyRelatedSettingsWrapsInFullAndKeepsTheRetryButton()
  {
    var related = Enumerable.Range(1, 24).Select(index => $"related_setting_{index}").ToArray();
    var service = new PageService
    {
      Selected = TypedNamespace(canUpdate: true),
      UpdateFailure = new VouchaApiException(
          HttpStatusCode.Conflict,
          """{"code":"DYNAMIC_CONFIG_CONFLICT","message":"Changed","current":{"mode":"off","""
          + string.Join(",", related.Select(name => $"\"{name}\":1"))
          + "}}"),
    };
    using var state = new FeatureFlagState(new MemoryStore());
    var viewModel = new DynamicConfigViewModel(service, state);
    await viewModel.LoadAsync(TestContext.Current.CancellationToken);
    var page = CreatePage(viewModel);

    Find<Entry>(page, "dynamic-config-mode-value").Text = "observe";
    Find<Button>(page, "dynamic-config-mode-save").SendClicked();
    await PageTestWait.WaitUntilAsync(() => service.UpdateCalls == 1 && !viewModel.IsSaving);

    var error = Assert.Single(
        VisualTreeElements.Descendants<Label>(page), label => label.Text == viewModel.ErrorMessage);
    Assert.Contains(
        "off, " + string.Join(", ", related.Select(name => name + ": 1")), error.Text, StringComparison.Ordinal);
    Assert.Equal(LineBreakMode.WordWrap, error.LineBreakMode);
    Assert.Equal(-1, error.MaxLines);
    Assert.True(Find<Button>(page, "dynamic-config-mode-retry").IsEnabled);
  }

  [Fact]
  public void EngineeringDynamicConfigRouteResolvesTheRealNativePage()
  {
    using var state = new FeatureFlagState(new MemoryStore());
    var page = CreatePage(new DynamicConfigViewModel(new PageService { Selected = FeatureFlagsNamespace() }, state));
    var services = new ServiceCollection().AddSingleton(page).BuildServiceProvider();

    Assert.True(DynamicConfigRoutePageFactory.TryCreate(services, "/admin/dynamic-config", out var resolved));
    Assert.Same(page, resolved);
    Assert.False(DynamicConfigRoutePageFactory.TryCreate(services, "/admin/queues", out _));
    Assert.False(DynamicConfigRoutePageFactory.TryCreate(services, "/admin/dynamic-config-legacy", out _));
  }

  private static DynamicConfigPage CreatePage(DynamicConfigViewModel viewModel)
  {
    DispatcherProvider.SetCurrent(new ImmediateTimerDispatcherProvider(ImmediateTimerStart.RemainRunningWhenRepeating));
    var application = new Application
    {
      Resources =
      {
        ["Headline"] = new Style(typeof(Label)),
        ["Body"] = new Style(typeof(Label)),
        ["Metadata"] = new Style(typeof(Label)),
      },
    };
    foreach (var key in UiMessageKey.All)
      application.Resources[key.Value] = UiLocalization.English.Localize(key);
    return new DynamicConfigPage(viewModel);
  }

  private static T Find<T>(Element root, string automationId) where T : Element =>
      Assert.Single(VisualTreeElements.Descendants<T>(root), element => element.AutomationId == automationId);

  private static DynamicConfigNamespace TypedNamespace(bool canUpdate) => new(
      "typed-config", "Typed Config", "Typed controls", 4, true, canUpdate,
      new Dictionary<string, DynamicConfigValue>(),
      [
        Field("enabled", "boolean", DynamicConfigValues.From(false)),
        Field("mode", "string", DynamicConfigValues.From("off")),
        Field("threshold", "number", DynamicConfigValues.From(0.5), min: 0, max: 1),
        Field("limit", "number", DynamicConfigValues.From(5), integer: true, min: 1, max: 100),
      ]);

  private static DynamicConfigNamespace FeatureFlagsNamespace() => new(
      "feature-flags", "Feature Flags", "Runtime flags", 1, true, true,
      new Dictionary<string, DynamicConfigValue> { ["fediverse"] = DynamicConfigValues.From(false) },
      [Field("fediverse", "boolean", DynamicConfigValues.From(false))]);

  private static DynamicConfigField Field(
      string name,
      string type,
      DynamicConfigValue value,
      bool integer = false,
      double? min = null,
      double? max = null) => new(name, type, name + " description", value, value, min, max, integer);

  private sealed class PageService : IDynamicConfigService
  {
    private readonly TaskCompletionSource releaseSelection = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly TaskCompletionSource releaseUpdate = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public required DynamicConfigNamespace Selected { get; init; }
    public string? SlowNamespace { get; init; }
    public bool HoldUpdate { get; init; }
    public bool Changed { get; init; }
    public string? HistoryUsername { get; init; } = "qa-developer";
    public Exception? UpdateFailure { get; init; }
    public int HistoryCalls { get; private set; }
    public int UpdateCalls { get; private set; }
    public DynamicConfigValue? LastExpected { get; private set; }
    public TaskCompletionSource SelectionStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    public TaskCompletionSource UpdateStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<DynamicConfigNamespacesResponse> FetchNamespacesAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(new DynamicConfigNamespacesResponse([
          new(Selected.Namespace, Selected.Label, Selected.Description, Selected.FieldCount, true, Selected.CanUpdate),
          new("other-config", "Other", "Unrelated", 0, true, false),
        ]));

    public async Task<DynamicConfigNamespaceResponse> FetchNamespaceAsync(
        string namespaceName,
        CancellationToken cancellationToken = default)
    {
      if (namespaceName == SlowNamespace)
      {
        SelectionStarted.TrySetResult();
        await releaseSelection.Task.WaitAsync(cancellationToken);
      }
      return new DynamicConfigNamespaceResponse(Selected);
    }

    public async Task<DynamicConfigUpdateResponse> UpdateFieldAsync(
        string namespaceName,
        string field,
        DynamicConfigValue value,
        DynamicConfigValue expected,
        CancellationToken cancellationToken = default)
    {
      UpdateCalls++;
      LastExpected = expected;
      UpdateStarted.TrySetResult();
      if (HoldUpdate) await releaseUpdate.Task.WaitAsync(cancellationToken);
      if (UpdateFailure is not null) throw UpdateFailure;
      var updatedFields = Selected.Fields.Select(item => item.Name == field ? item with { Value = value } : item).ToArray();
      var updatedConfig = new Dictionary<string, DynamicConfigValue>(Selected.Config, StringComparer.Ordinal) { [field] = value };
      return new DynamicConfigUpdateResponse(Changed, Selected with { Config = updatedConfig, Fields = updatedFields });
    }

    public Task<DynamicConfigHistoryResponse> FetchHistoryAsync(string namespaceName, CancellationToken cancellationToken = default)
    {
      HistoryCalls++;
      return Task.FromResult(new DynamicConfigHistoryResponse([
        new("history", namespaceName, DateTimeOffset.UnixEpoch, new("editor-account-id", HistoryUsername),
            new Dictionary<string, DynamicConfigValue>(), new Dictionary<string, DynamicConfigValue>(),
            new Dictionary<string, DynamicConfigFieldChange> { ["fediverse"] = new(DynamicConfigValues.From(false), DynamicConfigValues.From(true)) }),
      ]));
    }

    public void ReleaseSelection() => releaseSelection.TrySetResult();
    public void ReleaseUpdate() => releaseUpdate.TrySetResult();
  }

  private sealed class MemoryStore : IFeatureFlagOverrideStore
  {
    private IReadOnlyDictionary<string, bool> values = new Dictionary<string, bool>();
    public Exception? Failure { get; init; }
    public Task<IReadOnlyDictionary<string, bool>> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(values);
    public Task SaveAsync(IReadOnlyDictionary<string, bool> newValues, CancellationToken cancellationToken = default)
    {
      if (Failure is not null) return Task.FromException(Failure);
      values = new Dictionary<string, bool>(newValues);
      return Task.CompletedTask;
    }
  }
}
