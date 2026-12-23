using Voucha.Client.Core.Communities;
using Voucha.Client.Core.Localization;

namespace Voucha.Client.App.Pages;

/// <summary>The loaded rule's own text, hidden when this viewer cannot edit it.</summary>
public sealed class CommunityRuleTextView : VerticalStackLayout
{
  private readonly Editor editor = new() { AutoSize = EditorAutoSizeOption.TextChanges };
  private readonly CommunityRuleTextEdit edit = new();
  private readonly Label required = new() { TextColor = Colors.Red, IsVisible = false };
  private bool filling;

  public CommunityRuleTextView(string automationId)
  {
    AutomationId = automationId;
    editor.AutomationId = automationId + "-editor";
    required.AutomationId = automationId + "-required";
    Spacing = 3;
    IsVisible = false;
    Children.Add(UiCopy.Bind(new Label { FontAttributes = FontAttributes.Bold }, Label.TextProperty, UiMessageKey.NativeDotnetCsharpCommunitiesPrompt));
    Children.Add(editor);
    Children.Add(UiCopy.Bind(required, Label.TextProperty, UiMessageKey.ExtractedCommunitiesCommunityAgentPromptFormPromptIsRequiredF7f8a443));
    editor.TextChanged += (_, args) =>
    {
      if (!filling) edit.Type(args.NewTextValue);
    };
    edit.Finished += (_, _) => Fill();
    edit.RequiredChanged += (_, _) => required.IsVisible = edit.IsRequired;
  }

  /// <summary>What the person typed over the rule's text, for an update to send.</summary>
  public CommunityRuleTextEdit Edit => edit;

  /// <summary>Follows the loaded rule, keeping an unsaved edit made to the same rule. Null text hides the view.</summary>
  public void ShowRule(string? ruleId, string? text)
  {
    edit.Load(ruleId, text);
    IsVisible = edit.Shown is not null;
    Fill();
  }

  private void Fill()
  {
    if (CommunityRuleTextEdit.Lines(editor.Text) == (edit.Shown ?? string.Empty)) return;
    filling = true;
    editor.Text = edit.Shown ?? string.Empty;
    filling = false;
  }
}
