using ApplicationController.FlaUI.Helper;
using FlaUI.Core.AutomationElements;
using System.Text;
using System.Text.RegularExpressions;
using ApplicationController.FlaUI.Model;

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

        if (!context.IncludeOffscreen && !isRoot && SnapshotHelper.IsOffscreen(element)) return;

        var name = SnapshotHelper.GetElementName(element);
        var role = SnapshotHelper.GetElementRole(element);
        if (SnapshotHelper.ShouldSkipSubtree(element, name, role)) return;

        List<AutomationElement> children;
        try { children = element.FindAllChildren().ToList(); }
        catch { children = []; }

        var collapseWrapper = SnapshotHelper.ShouldCollapseWrapper(element, children, role);

        if (!collapseWrapper && !SnapshotHelper.ShouldSkipElement(name, role)
            && (!context.InteractiveOnly || SnapshotHelper.IsInteractiveOrNamedText(element, name, role)))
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

        if (CompactRows && role == "row" && !isRoot) return;

        // Process children
        try
        {
            var rows = children.Where(SnapshotHelper.IsRowElement).ToList();
            var omittedRows = 0;
            if (rows.Count > 0 && (context.RowOffset > 0 || context.RowLimit.HasValue))
            {
                var displayedRows = rows.Skip(context.RowOffset).ToList();
                if (context.RowLimit.HasValue)
                {
                    omittedRows = Math.Max(0, displayedRows.Count - context.RowLimit.Value);
                    displayedRows = displayedRows.Take(context.RowLimit.Value).ToList();
                }

                var displayedRowsByReference = new HashSet<AutomationElement>(displayedRows, ReferenceEqualityComparer.Instance);
                children = children.Where(child => !SnapshotHelper.IsRowElement(child) ||
                    displayedRowsByReference.Contains(child)).ToList();
            }

            foreach (var child in children)
            {
                if (context.ItemLimitReached) break;
                if (role == "button" && SnapshotHelper.IsUnnamedImage(child)) continue;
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

    protected virtual void AppendSnapshotHeader(StringBuilder sb)
    {
    }

    protected virtual string BuildSystemMenuItemLine(string name, string refId, bool isEnabled)
    {
        var disabled = isEnabled ? string.Empty : " [disabled]";
        return $"  - menuitem \"{SnapshotHelper.EscapeName(name)}\" [ref={refId}]{disabled}";
    }

    protected virtual string BuildElementLine(AutomationElement element, string refId, string? name, string role)
    {
        var parts = new List<string> { role };

        var text = SnapshotHelper.GetText(element);
        if (!string.IsNullOrWhiteSpace(text))
        {
            parts.Add($"[text={SnapshotHelper.EscapeName(text)}]");
        }

        // Name in quotes if present
        if (!string.IsNullOrEmpty(name))
        {
            parts.Add($"\"{SnapshotHelper.EscapeName(name)}\"");
        }

        var automationId = SnapshotHelper.GetAutomationId(element);
        if (SnapshotHelper.ShouldSurfaceAutomationId(element) && !string.IsNullOrWhiteSpace(automationId))
        {
            parts.Add($"[automationId={SnapshotHelper.EscapeName(automationId)}]");
        }

        // Ref
        parts.Add($"[ref={refId}]");

        // State indicators
        var states = SnapshotHelper.GetStateIndicators(element);
        if (states.Count > 0)
        {
            parts.AddRange(states.Select(s => $"[{s}]"));
        }

        return string.Join(" ", parts);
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

        var regex = SnapshotHelper.TryCreateSearchRegex(query);
        var roleFilter = SnapshotHelper.NormalizeRoleFilter(role);
        var matches = new List<(AutomationElement Element, List<AutomationElement> Path)>();
        FindMatches(root, [], matches, regex, query, roleFilter, includeOffscreen, Math.Max(0, maxResults));

        if (matches.Count == 0) return "No matching elements found.";

        var sb = new StringBuilder();
        var refs = new Dictionary<AutomationElement, string>(ReferenceEqualityComparer.Instance);
        var rootNodes = new List<FindElementTreeNode>();
        var rootNodesByElement = new Dictionary<AutomationElement, FindElementTreeNode>(ReferenceEqualityComparer.Instance);
        foreach (var (element, path) in matches)
        {
            FindElementTreeNode? parent = null;
            foreach (var pathElement in path)
            {
                var siblingsByElement = parent == null ? rootNodesByElement : parent.ChildrenByElement;
                if (!siblingsByElement.TryGetValue(pathElement, out var node))
                {
                    if (!refs.TryGetValue(pathElement, out var refId))
                    {
                        refId = _elementRegistry.RegisterOrGet(windowHandle, pathElement);
                        refs[pathElement] = refId;
                    }

                    node = new FindElementTreeNode(pathElement, refId);
                    siblingsByElement.Add(pathElement, node);
                    if (parent == null)
                        rootNodes.Add(node);
                    else
                        parent.Children.Add(node);
                }

                parent = node;
            }
        }

        foreach (var node in rootNodes)
            AppendFindElementTree(sb, node, 0);

        return sb.ToString();
    }

    private void AppendFindElementTree(StringBuilder sb, FindElementTreeNode node, int depth)
    {
        var name = SnapshotHelper.GetElementName(node.Element);
        var role = SnapshotHelper.GetElementRole(node.Element);
        var line = role == "row" && CompactRows
            ? BuildCompactRowLine(node.Element, node.RefId, name, role)
            : BuildElementLine(node.Element, node.RefId, name, role);
        sb.AppendLine($"{new string(' ', depth * 2)}- {line}");

        foreach (var child in node.Children)
            AppendFindElementTree(sb, child, depth + 1);
    }

    private sealed class FindElementTreeNode(AutomationElement element, string refId)
    {
        public AutomationElement Element { get; } = element;
        public string RefId { get; } = refId;
        public List<FindElementTreeNode> Children { get; } = [];
        public Dictionary<AutomationElement, FindElementTreeNode> ChildrenByElement { get; } = new(ReferenceEqualityComparer.Instance);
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
        var elementRole = SnapshotHelper.GetElementRole(element);
        if ((includeOffscreen || !SnapshotHelper.IsOffscreen(element))
            && (string.IsNullOrWhiteSpace(role) || string.Equals(role, elementRole, StringComparison.OrdinalIgnoreCase))
            && SnapshotHelper.MatchesQuery(element, query, regex))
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

    protected virtual bool CompactRows => false;

    protected virtual string BuildCompactRowLine(AutomationElement element, string refId, string? name, string role)
    {
        return BuildElementLine(element, refId, name, role);
    }
}
