// Ignore Spelling: Normalize Clr Subtree

using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using ModelContextProtocol.Protocol;
using System.Text.RegularExpressions;

namespace ApplicationController.FlaUI.Helper;

public static class SnapshotHelper
{
    public static string? NormalizeRoleFilter(string? role)
    {
        if (role == "Tab") return "tablist";

        return role?.ToLowerInvariant() switch
        {
            "edit" => "textbox",
            "radiobutton" => "radio",
            "tabitem" => "tab",
            "dataitem" => "row",
            "headeritem" => "columnheader",
            "spinner" => "spinbutton",
            "hyperlink" => "link",
            "pane" => "group",
            "statusbar" => "status",
            "datagrid" => "grid",
            _ => role
        };
    }


    public static string GetText(AutomationElement element)
    {
        string? text = null;
        // Try Value pattern first (for text inputs)
        if (element.Patterns.Value.IsSupported)
        {
            text = element.Patterns.Value.Pattern.Value.ValueOrDefault;
        }

        // Fall back to Name property, avoiding CLR implementation type names.
        if (string.IsNullOrEmpty(text))
        {
            text = element.Properties.Name.ValueOrDefault;
            if (LooksLikeClrTypeName(text))
            {
                text = GetHelpText(element);
            }
        }

        // Try Text pattern
        if (string.IsNullOrEmpty(text) && element.Patterns.Text.IsSupported)
        {
            text = element.Patterns.Text.Pattern.DocumentRange.GetText(-1);
        }

        return text ?? "";
    }

    public static string? GetHelpText(AutomationElement element)
    {
        try { return element.Properties.HelpText.ValueOrDefault; }
        catch { return null; }
    }

    public static string? GetAutomationId(AutomationElement element)
    {
        try { return element.Properties.AutomationId.ValueOrDefault; }
        catch { return null; }
    }

    public static bool LooksLikeClrTypeName(string? name)
    {
        return !string.IsNullOrWhiteSpace(name)
            && name.Contains('.', StringComparison.Ordinal)
            && (name.Contains("Command", StringComparison.OrdinalIgnoreCase)
                || name.Contains("ViewModel", StringComparison.OrdinalIgnoreCase));
    }

    public static bool ShouldSurfaceAutomationId(AutomationElement element)
    {
        try
        {
            var name = element.Properties.Name.ValueOrDefault;
            return string.IsNullOrWhiteSpace(name) || LooksLikeClrTypeName(name);
        }
        catch
        {
            return false;
        }
    }

    public static bool ShouldSkipSubtree(AutomationElement element, string? name, string role)
    {
        if (role is "scrollbar" or "thumb") return true;

        var automationId = GetAutomationId(element);
        return IsScrollBarPart(name) || IsScrollBarPart(automationId);
    }

    public static bool IsScrollBarPart(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && (value.Contains("PART_LineUpButton", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_LineDownButton", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_PageUp", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_PageDown", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_Thumb", StringComparison.OrdinalIgnoreCase));
    }

    public static bool IsUnnamedImage(AutomationElement element)
    {
        try
        {
            return element.Properties.ControlType.ValueOrDefault == ControlType.Image
                && string.IsNullOrWhiteSpace(element.Properties.Name.ValueOrDefault)
                && string.IsNullOrWhiteSpace(GetHelpText(element));
        }
        catch
        {
            return false;
        }
    }

    public static bool ShouldCollapseWrapper(AutomationElement element, IReadOnlyList<AutomationElement> children, string role)
    {
        if (children.Count != 1) return false;

        try
        {
            var className = element.Properties.ClassName.ValueOrDefault;
            var childClassName = children[0].Properties.ClassName.ValueOrDefault;
            if (role == "textbox"
                && string.Equals(className, "TextEditExtended", StringComparison.Ordinal)
                && string.Equals(childClassName, className, StringComparison.Ordinal))
            {
                return true;
            }

            if (element.Properties.ControlType.ValueOrDefault == ControlType.Custom)
            {
                var parentValue = GetText(element).Trim();
                var childValue = GetText(children[0]).Trim();
                return !string.IsNullOrWhiteSpace(parentValue)
                    && string.Equals(parentValue, childValue, StringComparison.Ordinal);
            }
        }
        catch
        {
        }

        return false;
    }

    public static IReadOnlyList<string> GetCompactRowValues(AutomationElement row)
    {
        try
        {
            return row.FindAllChildren()
                .Select(GetCellValue)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .ToList();
        }
        catch
        {
            return [];
        }
    }

    public static string GetCellValue(AutomationElement cell)
    {
        var value = GetText(cell).Trim();
        if (!string.IsNullOrWhiteSpace(value)) return value;

        try
        {
            return string.Join(" ", cell.FindAllChildren()
                .Select(GetCellValue)
                .Where(childValue => !string.IsNullOrWhiteSpace(childValue)));
        }
        catch
        {
            return string.Empty;
        }
    }


    public static bool IsOffscreen(AutomationElement element)
    {
        try { return element.Properties.IsOffscreen.ValueOrDefault; }
        catch { return false; }
    }

    public static bool IsRowElement(AutomationElement element)
    {
        try { return element.Properties.ControlType.ValueOrDefault == ControlType.DataItem; }
        catch { return false; }
    }

    public static bool IsInteractiveOrNamedText(AutomationElement element, string? name, string role)
    {
        if (!string.IsNullOrWhiteSpace(name)) return true;
        if (role is "button" or "textbox" or "checkbox" or "radio" or "combobox" or "tab"
            or "tablist" or "row" or "dialog" or "window" or "menuitem" or "listitem"
            or "treeitem" or "link" or "slider" or "spinbutton")
        {
            return true;
        }

        return role == "text" && !string.IsNullOrWhiteSpace(GetText(element));
    }


    public static bool ShouldSkipElement(string? name, string role)
    {
        // Always include named elements
        if (!string.IsNullOrEmpty(name)) return false;

        // Always include actionable element types
        if (role is "button" or "textbox" or "checkbox" or "radio" or "combobox"
            or "listitem" or "menuitem" or "tab" or "treeitem" or "link" or "slider")
        {
            return false;
        }

        // Include structural elements that might contain others
        if (role is "window" or "group" or "list" or "tree" or "tablist"
            or "menu" or "menubar" or "toolbar" or "grid" or "table")
        {
            return false;
        }

        // Skip decorative/structural elements without names
        if (role is "element" or "thumb" or "scrollbar" or "separator" or "titlebar")
        {
            return true;
        }

        return false;
    }

    public static string EscapeName(string name)
    {
        return name
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "");
    }

    public static Regex? TryCreateSearchRegex(string? query)
    {
        if (string.IsNullOrWhiteSpace(query)) return null;

        try
        {
            return new Regex(query, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public static bool MatchesQuery(AutomationElement element, string? query, Regex? regex)
    {
        if (string.IsNullOrWhiteSpace(query)) return true;

        string? name = null;
        try { name = element.Properties.Name.ValueOrDefault; }
        catch { }

        var values = new List<string?> { name, GetAutomationId(element), GetHelpText(element) };
        try
        {
            if (element.Patterns.Value.IsSupported)
                values.Add(element.Patterns.Value.Pattern.Value.ValueOrDefault);
        }
        catch
        {
        }

        foreach (var value in values)
        {
            if (string.IsNullOrEmpty(value)) continue;
            try
            {
                if (regex?.IsMatch(value) ?? value.Contains(query, StringComparison.OrdinalIgnoreCase)) return true;
            }
            catch (RegexMatchTimeoutException)
            {
            }
        }

        return false;
    }

    public static string GetElementRole(AutomationElement element)
    {
        try
        {
            if (element == null) return "element";
            var controlType = element.Properties.ControlType.ValueOrDefault;
            return controlType switch
            {
                ControlType.Button => "button",
                ControlType.Edit => "textbox",
                ControlType.Text => "text",
                ControlType.CheckBox => "checkbox",
                ControlType.RadioButton => "radio",
                ControlType.ComboBox => "combobox",
                ControlType.List => "list",
                ControlType.ListItem => "listitem",
                ControlType.Menu => "menu",
                ControlType.MenuItem => "menuitem",
                ControlType.MenuBar => "menubar",
                ControlType.Tree => "tree",
                ControlType.TreeItem => "treeitem",
                ControlType.Tab => "tablist",
                ControlType.TabItem => "tab",
                ControlType.Table => "table",
                ControlType.DataItem => "row",
                ControlType.Header => "header",
                ControlType.HeaderItem => "columnheader",
                ControlType.Slider => "slider",
                ControlType.Spinner => "spinbutton",
                ControlType.ProgressBar => "progressbar",
                ControlType.Hyperlink => "link",
                ControlType.Image => "image",
                ControlType.Pane => "group",
                ControlType.Group => "group",
                ControlType.Window => "window",
                ControlType.Document => "document",
                ControlType.ToolBar => "toolbar",
                ControlType.ToolTip => "tooltip",
                ControlType.ScrollBar => "scrollbar",
                ControlType.StatusBar => "status",
                ControlType.Separator => "separator",
                ControlType.Thumb => "thumb",
                ControlType.TitleBar => "titlebar",
                ControlType.DataGrid => "grid",
                ControlType.Custom => "custom",
                _ => "element"
            };
        }
        catch
        {
            return "element";
        }
    }


    public static string? GetElementName(AutomationElement element)
    {
        try
        {
            if (element == null) return null;
            var name = element.Properties.Name.ValueOrDefault;
            if (!string.IsNullOrWhiteSpace(name) && !LooksLikeClrTypeName(name)) return name;

            var helpText = GetHelpText(element);
            if (!string.IsNullOrWhiteSpace(helpText)) return helpText;

            // Try automation ID as fallback for identification
            var automationId = GetAutomationId(element);
            if (!string.IsNullOrWhiteSpace(automationId) && automationId.Length < 50)
            {
                return $"[{automationId}]";
            }

            return null;
        }
        catch
        {
            return null;
        }
    }

    public static List<string> GetStateIndicators(AutomationElement element)
    {
        var states = new List<string>();

        try
        {
            if (!element.Properties.IsEnabled.ValueOrDefault)
                states.Add("disabled");

            if (element.Properties.IsOffscreen.ValueOrDefault)
                states.Add("offscreen");

            // Check for readonly (ValuePattern)
            if (element.Patterns.Value.IsSupported)
            {
                var valuePattern = element.Patterns.Value.Pattern;
                if (valuePattern.IsReadOnly.ValueOrDefault)
                    states.Add("readonly");
            }

            // Check toggle state
            if (element.Patterns.Toggle.IsSupported)
            {
                var toggleState = element.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault;
                if (toggleState == ToggleState.On)
                    states.Add("checked");
                else if (toggleState == ToggleState.Indeterminate)
                    states.Add("indeterminate");
            }

            // Check selection state
            if (element.Patterns.SelectionItem.IsSupported)
            {
                if (element.Patterns.SelectionItem.Pattern.IsSelected.ValueOrDefault)
                    states.Add("selected");
            }

            // Check expanded state
            if (element.Patterns.ExpandCollapse.IsSupported)
            {
                var expandState = element.Patterns.ExpandCollapse.Pattern.ExpandCollapseState.ValueOrDefault;
                if (expandState == ExpandCollapseState.Expanded)
                    states.Add("expanded");
                else if (expandState == ExpandCollapseState.Collapsed)
                    states.Add("collapsed");
            }
        }
        catch
        {
            // Ignore state query errors
        }

        return states;
    }
}
