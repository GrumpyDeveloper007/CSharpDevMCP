using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace ApplicationController.FlaUI;

/// <summary>
/// Builds agent-friendly accessibility snapshots from UI Automation trees
/// From https://github.com/shanselman/FlaUI-MCP.git
/// </summary>
public partial class SnapshotBuilder(ElementRegistry _elementRegistry, int _maxDepth = 100)
{
    public string BuildSnapshot(string windowHandle, AutomationElement root)
    {
        return BuildSnapshot(windowHandle, root, null, _maxDepth, 500, false, false, 0, null);
    }

    public string BuildSnapshot(
        string windowHandle,
        AutomationElement root,
        string? rootRefId,
        int? maxDepth,
        int? maxItems,
        bool includeOffscreen,
        bool interactiveOnly,
        int rowOffset,
        int? rowLimit)
    {
        var isScoped = !string.IsNullOrWhiteSpace(rootRefId);
        if (isScoped)
        {
            var registeredRoot = _elementRegistry.GetElement(rootRefId!);
            if (registeredRoot == null) return $"Element with ref {rootRefId} not found. Try full snapshot";
            root = registeredRoot;
        }
        else
        {
            _elementRegistry.ClearWindow(windowHandle);
        }

        var context = new SnapshotContext(
            maxDepth is null ? int.MaxValue : Math.Max(0, maxDepth.Value),
            maxItems is null ? int.MaxValue : Math.Max(0, maxItems.Value),
            includeOffscreen,
            interactiveOnly,
            Math.Max(0, rowOffset),
            rowLimit is null ? null : Math.Max(0, rowLimit.Value));

        var sb = new StringBuilder();
        AppendSnapshotHeader(sb);
        if (!isScoped)
        {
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
        }

        BuildElementSnapshot(sb, windowHandle, root, 0, context, true);
        if (context.ItemLimitReached)
        {
            sb.AppendLine("... (maxItems limit reached)");
        }
        return sb.ToString();
    }


    private void BuildElementSnapshot(StringBuilder sb, string windowHandle, AutomationElement element, int depth, SnapshotContext context, bool isRoot = false)
    {
        if (depth > context.MaxDepth || context.ItemLimitReached) return;

        if (!context.IncludeOffscreen && !isRoot && IsOffscreen(element)) return;

        var name = GetElementName(element);
        var role = GetElementRole(element);
        if (ShouldSkipSubtree(element, name, role)) return;

        List<AutomationElement> children;
        try { children = element.FindAllChildren().ToList(); }
        catch { children = []; }

        var collapseWrapper = ShouldCollapseWrapper(element, children, role);

        if (!collapseWrapper && !ShouldSkipElement(name, role)
            && (!context.InteractiveOnly || IsInteractiveOrNamedText(element, name, role)))
        {
            if (context.ItemCount >= context.MaxItems)
            {
                context.ItemLimitReached = true;
                return;
            }

            var refId = _elementRegistry.Register(windowHandle, element);
            var indent = new string(' ', depth * 2);
            var line = CompactRows && role == "row"
                ? BuildCompactRowLine(element, refId, name, role)
                : BuildElementLine(element, refId, name, role);
            sb.AppendLine($"{indent}- {line}");
            context.ItemCount++;
        }

        if (CompactRows && role == "row") return;

        // Process children
        try
        {
            var rows = children.Where(IsRowElement).ToList();
            var omittedRows = 0;
            if (rows.Count > 0 && (context.RowOffset > 0 || context.RowLimit.HasValue))
            {
                var displayedRows = rows.Skip(context.RowOffset).ToList();
                if (context.RowLimit.HasValue)
                {
                    omittedRows = Math.Max(0, displayedRows.Count - context.RowLimit.Value);
                    displayedRows = displayedRows.Take(context.RowLimit.Value).ToList();
                }

                var rowIndex = 0;
                children = children.Where(child => !IsRowElement(child) ||
                    (rowIndex < displayedRows.Count && ReferenceEquals(child, displayedRows[rowIndex++]))).ToList();
            }

            foreach (var child in children)
            {
                if (context.ItemLimitReached) break;
                if (role == "button" && IsUnnamedImage(child)) continue;
                BuildElementSnapshot(sb, windowHandle, child, depth + 1, context);
            }

            if (omittedRows > 0)
            {
                sb.AppendLine($"{new string(' ', (depth + 1) * 2)}- ... ({omittedRows} more rows)");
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

        var automationId = GetAutomationId(element);
        if (ShouldSurfaceAutomationId(element) && !string.IsNullOrWhiteSpace(automationId))
        {
            parts.Add($"[automationId={EscapeName(automationId)}]");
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

    public string FindElements(
        string windowHandle,
        AutomationElement root,
        string? query,
        string? role,
        string? rootRefId,
        bool includeOffscreen = false,
        int maxResults = 25)
    {
        if (!string.IsNullOrWhiteSpace(rootRefId))
        {
            var registeredRoot = _elementRegistry.GetElement(rootRefId);
            if (registeredRoot == null) return $"Element with ref {rootRefId} not found.";
            root = registeredRoot;
        }

        var regex = TryCreateSearchRegex(query);
        var matches = new List<(AutomationElement Element, List<AutomationElement> Path)>();
        FindMatches(root, [], matches, regex, query, role, includeOffscreen, Math.Max(0, maxResults));

        if (matches.Count == 0) return "No matching elements found.";

        var sb = new StringBuilder();
        var refs = new Dictionary<AutomationElement, string>(ReferenceEqualityComparer.Instance);
        foreach (var (element, path) in matches)
        {
            for (var depth = 0; depth < path.Count; depth++)
            {
                var pathElement = path[depth];
                if (!refs.TryGetValue(pathElement, out var refId))
                {
                    refId = _elementRegistry.RegisterOrGet(windowHandle, pathElement);
                    refs[pathElement] = refId;
                }

                var name = GetElementName(pathElement);
                var elementRole = GetElementRole(pathElement);
                var line = elementRole == "row" && CompactRows
                    ? BuildCompactRowLine(pathElement, refId, name, elementRole)
                    : BuildElementLine(pathElement, refId, name, elementRole);
                sb.AppendLine($"{new string(' ', depth * 2)}- {line}");
            }
        }

        return sb.ToString();
    }

    private void FindMatches(
        AutomationElement element,
        List<AutomationElement> parentPath,
        List<(AutomationElement Element, List<AutomationElement> Path)> matches,
        Regex? regex,
        string? query,
        string? role,
        bool includeOffscreen,
        int maxResults)
    {
        if (matches.Count >= maxResults) return;

        var path = new List<AutomationElement>(parentPath) { element };
        var elementRole = GetElementRole(element);
        if ((includeOffscreen || !IsOffscreen(element))
            && (string.IsNullOrWhiteSpace(role) || string.Equals(role, elementRole, StringComparison.OrdinalIgnoreCase))
            && MatchesQuery(element, query, regex))
        {
            matches.Add((element, path));
            if (matches.Count >= maxResults) return;
        }

        try
        {
            foreach (var child in element.FindAllChildren())
            {
                FindMatches(child, path, matches, regex, query, role, includeOffscreen, maxResults);
                if (matches.Count >= maxResults) return;
            }
        }
        catch
        {
        }
    }

    private static Regex? TryCreateSearchRegex(string? query)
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

    private static bool MatchesQuery(AutomationElement element, string? query, Regex? regex)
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

    private static bool IsOffscreen(AutomationElement element)
    {
        try { return element.Properties.IsOffscreen.ValueOrDefault; }
        catch { return false; }
    }

    private static bool IsRowElement(AutomationElement element)
    {
        try { return element.Properties.ControlType.ValueOrDefault == ControlType.DataItem; }
        catch { return false; }
    }

    private static bool IsInteractiveOrNamedText(AutomationElement element, string? name, string role)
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

    protected virtual bool CompactRows => false;

    protected virtual string BuildCompactRowLine(AutomationElement element, string refId, string? name, string role)
    {
        return BuildElementLine(element, refId, name, role);
    }

    protected static IReadOnlyList<string> GetCompactRowValues(AutomationElement row)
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

    private static string GetCellValue(AutomationElement cell)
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

    private static string? GetHelpText(AutomationElement element)
    {
        try { return element.Properties.HelpText.ValueOrDefault; }
        catch { return null; }
    }

    protected static string? GetAutomationId(AutomationElement element)
    {
        try { return element.Properties.AutomationId.ValueOrDefault; }
        catch { return null; }
    }

    private static bool LooksLikeClrTypeName(string? name)
    {
        return !string.IsNullOrWhiteSpace(name)
            && name.Contains('.', StringComparison.Ordinal)
            && (name.Contains("Command", StringComparison.OrdinalIgnoreCase)
                || name.Contains("ViewModel", StringComparison.OrdinalIgnoreCase));
    }

    protected static bool ShouldSurfaceAutomationId(AutomationElement element)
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

    private static bool ShouldSkipSubtree(AutomationElement element, string? name, string role)
    {
        if (role is "scrollbar" or "thumb") return true;

        var automationId = GetAutomationId(element);
        return IsScrollbarPart(name) || IsScrollbarPart(automationId);
    }

    private static bool IsScrollbarPart(string? value)
    {
        return !string.IsNullOrWhiteSpace(value)
            && (value.Contains("PART_LineUpButton", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_LineDownButton", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_PageUp", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_PageDown", StringComparison.OrdinalIgnoreCase)
                || value.Contains("PART_Thumb", StringComparison.OrdinalIgnoreCase));
    }

    private static bool IsUnnamedImage(AutomationElement element)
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

    private static bool ShouldCollapseWrapper(AutomationElement element, IReadOnlyList<AutomationElement> children, string role)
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

}
