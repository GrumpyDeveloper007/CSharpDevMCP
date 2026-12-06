using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using System.Text;
using System.Xml.Linq;

namespace ApplicationController.FlaUI;

/// <summary>
/// Builds agent-friendly accessibility snapshots from UI Automation trees
/// From https://github.com/shanselman/FlaUI-MCP.git
/// </summary>
public class SnapshotBuilder(ElementRegistry _elementRegistry, int _maxDepth = 100)
{
    public string BuildSnapshot(string windowHandle, AutomationElement root)
    {
        // Clear previous elements for this window
        _elementRegistry.ClearWindow(windowHandle);

        var sb = new StringBuilder();
        AppendSnapshotHeader(sb);
        var systemMenuRefId = _elementRegistry.RegisterSystemMenuIcon(windowHandle);
        sb.AppendLine($"- button \"Window system menu icon\" [ref={systemMenuRefId}] [right-click]");
        var systemMenuItems = _elementRegistry.GetCachedSystemMenuItems(windowHandle);
        if (systemMenuItems.Count > 0)
        {
            sb.AppendLine("- menu \"Window system menu\"");
            for (var position = 0; position < systemMenuItems.Count; position++)
            {
                var item = systemMenuItems[position];
                var refId = _elementRegistry.RegisterSystemMenuCommand(windowHandle, position, item.Command, item.IsEnabled);
                sb.AppendLine(BuildSystemMenuItemLine(item.Name, refId, item.IsEnabled));
            }
        }
        BuildElementSnapshot(sb, windowHandle, root, 0);
        return sb.ToString();
    }

    private void BuildElementSnapshot(StringBuilder sb, string windowHandle, AutomationElement element, int depth)
    {
        if (depth > _maxDepth) return;

        // Skip elements with no meaningful content
        var name = GetElementName(element);
        var role = GetElementRole(element);

        // Skip some noise elements, but keep elements with names or important roles
        if (ShouldSkipElement(name, role)) return;

        // Register element and get ref
        var refId = _elementRegistry.Register(windowHandle, element);

        // Build the line
        var indent = new string(' ', depth * 2);
        var line = BuildElementLine(element, refId, name, role);
        sb.AppendLine($"{indent}- {line}");

        // Process children
        try
        {
            var children = element.FindAllChildren();
            foreach (var child in children)
            {
                BuildElementSnapshot(sb, windowHandle, child, depth + 1);
            }
        }
        catch
        {
            // Some elements throw when accessing children
        }
    }

    protected static string GetText(AutomationElement element)
    {
        string? text = null;
        // Try Value pattern first (for text inputs)
        if (element.Patterns.Value.IsSupported)
        {
            text = element.Patterns.Value.Pattern.Value.ValueOrDefault;
        }

        // Fall back to Name property
        if (string.IsNullOrEmpty(text))
        {
            text = element.Properties.Name.ValueOrDefault;
        }

        // Try Text pattern
        if (string.IsNullOrEmpty(text) && element.Patterns.Text.IsSupported)
        {
            text = element.Patterns.Text.Pattern.DocumentRange.GetText(-1);
        }

        return text ?? "";
    }

    protected virtual void AppendSnapshotHeader(StringBuilder sb)
    {
    }

    protected virtual string BuildSystemMenuItemLine(string name, string refId, bool isEnabled)
    {
        var disabled = isEnabled ? string.Empty : " [disabled]";
        return $"  - menuitem \"{EscapeName(name)}\" [ref={refId}]{disabled}";
    }

    protected virtual string BuildElementLine(AutomationElement element, string refId, string? name, string role)
    {
        var parts = new List<string>
    {
// Role first
role
    };

        var text = GetText(element);
        if (!string.IsNullOrWhiteSpace(text))
        {
            parts.Add($"[text={EscapeName(text)}]");
        }

        // Name in quotes if present
        if (!string.IsNullOrEmpty(name))
        {
            parts.Add($"\"{EscapeName(name)}\"");
        }

        // Ref
        parts.Add($"[ref={refId}]");

        // State indicators
        var states = GetStateIndicators(element);
        if (states.Count > 0)
        {
            parts.AddRange(states.Select(s => $"[{s}]"));
        }

        return string.Join(" ", parts);
    }

    private static string GetElementRole(AutomationElement element)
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

    private static string? GetElementName(AutomationElement element)
    {
        try
        {
            if (element == null) return null;
            var name = element.Properties.Name.ValueOrDefault;
            if (!string.IsNullOrWhiteSpace(name)) return name;

            // Try automation ID as fallback for identification
            var automationId = element.Properties.AutomationId.ValueOrDefault;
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

    protected static List<string> GetStateIndicators(AutomationElement element)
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

    private static bool ShouldSkipElement(string? name, string role)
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

    protected static string EscapeName(string name)
    {
        return name
            .Replace("\\", "\\\\")
            .Replace("\"", "\\\"")
            .Replace("\n", "\\n")
            .Replace("\r", "");
    }
}
