using FlaUI.Core.AutomationElements;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using FlaUI.Core.Definitions;

namespace ApplicationController.Helper;

internal static class ApplicationControllerHelper
{
    public static AutomationElement? FindListItem(AutomationElement root, string itemText)
    {
        return root.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
            .FirstOrDefault(candidate => string.Equals(
                candidate.Properties.Name.ValueOrDefault?.Trim(),
                itemText.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }


    public static void FocusSafely(AutomationElement element)
    {
        try
        {
            element.Focus();
        }
        catch
        {
            Mouse.Click(element.GetClickablePoint());
        }
    }

    public static string GetCurrentValue(AutomationElement element)
    {
        if (element.Patterns.Value.IsSupported)
        {
            var value = element.Patterns.Value.Pattern.Value.ValueOrDefault;
            if (value != null) return value;
        }

        return (element.Patterns.Text.IsSupported ? element.Patterns.Text.Pattern.DocumentRange.GetText(-1) : null)
            ?? element.Properties.Name.ValueOrDefault
            ?? string.Empty;
    }

    public static bool TryParseKeys(string keys, out VirtualKeyShort[] virtualKeys)
    {
        var parsedKeys = new List<VirtualKeyShort>();
        foreach (var key in keys.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            var normalizedKey = key.ToUpperInvariant() switch
            {
                "CTRL" => "CONTROL",
                "ENTER" => "RETURN",
                "ESCAPE" => "ESC",
                "BACKSPACE" => "BACK",
                "DEL" => "DELETE",
                "ARROWUP" => "UP",
                "ARROWDOWN" => "DOWN",
                "ARROWLEFT" => "LEFT",
                "ARROWRIGHT" => "RIGHT",
                _ => key
            };
            if (normalizedKey.Length == 1 && char.IsLetterOrDigit(normalizedKey[0]))
                normalizedKey = $"KEY_{normalizedKey}";

            if (!Enum.TryParse<VirtualKeyShort>(normalizedKey, true, out var virtualKey))
            {
                virtualKeys = [];
                return false;
            }

            parsedKeys.Add(virtualKey);
        }

        virtualKeys = parsedKeys.ToArray();
        return virtualKeys.Length > 0;
    }


    public static List<string> GetElementStates(AutomationElement element)
    {
        var states = new List<string>();
        if (!element.Properties.IsEnabled.ValueOrDefault) states.Add("disabled");
        if (element.Properties.IsOffscreen.ValueOrDefault) states.Add("offscreen");

        if (element.Patterns.Value.IsSupported && element.Patterns.Value.Pattern.IsReadOnly.ValueOrDefault)
            states.Add("readonly");
        if (element.Patterns.Toggle.IsSupported)
        {
            var toggleState = element.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault;
            if (toggleState == ToggleState.On) states.Add("checked");
            else if (toggleState == ToggleState.Indeterminate) states.Add("indeterminate");
        }
        if (element.Patterns.SelectionItem.IsSupported && element.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault)
            states.Add("selected");
        if (element.Patterns.ExpandCollapse.IsSupported)
        {
            var expandState = element.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault;
            if (expandState == ExpandCollapseState.Expanded) states.Add("expanded");
            else if (expandState == ExpandCollapseState.Collapsed) states.Add("collapsed");
        }

        return states;
    }

    public static void ValidateSnapshotScope(string snapshotScope)
    {
        if (!snapshotScope.Equals("none", StringComparison.OrdinalIgnoreCase)
            && !snapshotScope.Equals("activeWindow", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("snapshotScope must be 'none' or 'activeWindow'.", nameof(snapshotScope));
    }

    public static string? GetElementText(AutomationElement element)
    {
        string? text = null;
        if (element.Patterns.Value.IsSupported) text = element.Patterns.Value.Pattern.Value.ValueOrDefault;
        if (string.IsNullOrWhiteSpace(text) && element.Patterns.Text.IsSupported)
            text = element.Patterns.Text.Pattern.DocumentRange.GetText(-1);
        if (string.IsNullOrWhiteSpace(text)) text = element.Properties.Name.ValueOrDefault;
        if (string.IsNullOrWhiteSpace(text)) text = element.Properties.HelpText.ValueOrDefault;
        return text;
    }

    public static List<string> GetSupportedPatternNames(AutomationElement element)
    {
        var patterns = new List<string>();
        if (element.Patterns.Annotation.IsSupported) patterns.Add(nameof(element.Patterns.Annotation));
        if (element.Patterns.Dock.IsSupported) patterns.Add(nameof(element.Patterns.Dock));
        if (element.Patterns.Drag.IsSupported) patterns.Add(nameof(element.Patterns.Drag));
        if (element.Patterns.DropTarget.IsSupported) patterns.Add(nameof(element.Patterns.DropTarget));
        if (element.Patterns.ExpandCollapse.IsSupported) patterns.Add(nameof(element.Patterns.ExpandCollapse));
        if (element.Patterns.Grid.IsSupported) patterns.Add(nameof(element.Patterns.Grid));
        if (element.Patterns.GridItem.IsSupported) patterns.Add(nameof(element.Patterns.GridItem));
        if (element.Patterns.Invoke.IsSupported) patterns.Add(nameof(element.Patterns.Invoke));
        if (element.Patterns.ItemContainer.IsSupported) patterns.Add(nameof(element.Patterns.ItemContainer));
        if (element.Patterns.LegacyIAccessible.IsSupported) patterns.Add(nameof(element.Patterns.LegacyIAccessible));
        if (element.Patterns.MultipleView.IsSupported) patterns.Add(nameof(element.Patterns.MultipleView));
        if (element.Patterns.ObjectModel.IsSupported) patterns.Add(nameof(element.Patterns.ObjectModel));
        if (element.Patterns.RangeValue.IsSupported) patterns.Add(nameof(element.Patterns.RangeValue));
        if (element.Patterns.Scroll.IsSupported) patterns.Add(nameof(element.Patterns.Scroll));
        if (element.Patterns.ScrollItem.IsSupported) patterns.Add(nameof(element.Patterns.ScrollItem));
        if (element.Patterns.Selection.IsSupported) patterns.Add(nameof(element.Patterns.Selection));
        if (element.Patterns.Selection2.IsSupported) patterns.Add(nameof(element.Patterns.Selection2));
        if (element.Patterns.SelectionItem.IsSupported) patterns.Add(nameof(element.Patterns.SelectionItem));
        if (element.Patterns.Spreadsheet.IsSupported) patterns.Add(nameof(element.Patterns.Spreadsheet));
        if (element.Patterns.SpreadsheetItem.IsSupported) patterns.Add(nameof(element.Patterns.SpreadsheetItem));
        if (element.Patterns.Styles.IsSupported) patterns.Add(nameof(element.Patterns.Styles));
        if (element.Patterns.SynchronizedInput.IsSupported) patterns.Add(nameof(element.Patterns.SynchronizedInput));
        if (element.Patterns.Table.IsSupported) patterns.Add(nameof(element.Patterns.Table));
        if (element.Patterns.TableItem.IsSupported) patterns.Add(nameof(element.Patterns.TableItem));
        if (element.Patterns.Text.IsSupported) patterns.Add(nameof(element.Patterns.Text));
        if (element.Patterns.Text2.IsSupported) patterns.Add(nameof(element.Patterns.Text2));
        if (element.Patterns.TextChild.IsSupported) patterns.Add(nameof(element.Patterns.TextChild));
        if (element.Patterns.TextEdit.IsSupported) patterns.Add(nameof(element.Patterns.TextEdit));
        if (element.Patterns.Toggle.IsSupported) patterns.Add(nameof(element.Patterns.Toggle));
        if (element.Patterns.Transform.IsSupported) patterns.Add(nameof(element.Patterns.Transform));
        if (element.Patterns.Transform2.IsSupported) patterns.Add(nameof(element.Patterns.Transform2));
        if (element.Patterns.Value.IsSupported) patterns.Add(nameof(element.Patterns.Value));
        if (element.Patterns.VirtualizedItem.IsSupported) patterns.Add(nameof(element.Patterns.VirtualizedItem));
        if (element.Patterns.Window.IsSupported) patterns.Add(nameof(element.Patterns.Window));

        return patterns.OrderBy(name => name, StringComparer.Ordinal).ToList();
    }

}
