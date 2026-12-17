using FlaUI.Core.AutomationElements;
using ApplicationController.FlaUI.Helper;
using System.Text;

namespace ApplicationController.FlaUI;

public class AICompactSnapshotBuilder(ElementRegistry elementRegistry, int maxDepth = 100)
    : SnapshotBuilder(elementRegistry, maxDepth)
{
    protected override bool CompactRows => true;

    protected override void AppendSnapshotHeader(StringBuilder sb)
    {
        sb.AppendLine("UI snapshot; [ref=id] is an interaction reference; ! disabled, ~ offscreen, ro read-only; other states are in [brackets].");
    }

    protected override string BuildSystemMenuItemLine(string name, string refId, bool isEnabled)
    {
        var disabled = isEnabled ? string.Empty : " !";
        return $"  - menuitem \"{SnapshotHelper.EscapeName(name)}\" [ref={refId}]{disabled}";
    }

    protected override string BuildElementLine(AutomationElement element, string refId, string? name, string role)
    {
        var text = SnapshotHelper.GetText(element);
        var displayName = string.IsNullOrEmpty(name) ? text : name;
        if (role == "button")
        {
            string? buttonName;
            try { buttonName = element.Properties.Name.ValueOrDefault; }
            catch { buttonName = null; }

            var helpText = SnapshotHelper.GetHelpText(element);
            displayName = !string.IsNullOrWhiteSpace(buttonName)
                ? buttonName
                : !string.IsNullOrWhiteSpace(helpText) ? helpText : displayName;
        }

        var parts = new List<string> { role };

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            parts.Add($"\"{SnapshotHelper.EscapeName(displayName)}\"");
        }

        if (!string.IsNullOrWhiteSpace(name)
            && !string.IsNullOrWhiteSpace(text)
            && !string.Equals(name, text, StringComparison.Ordinal))
        {
            parts.Add($"value=\"{SnapshotHelper.EscapeName(text)}\"");
        }

        var automationId = SnapshotHelper.GetAutomationId(element);
        if (SnapshotHelper.ShouldSurfaceAutomationId(element) && !string.IsNullOrWhiteSpace(automationId))
        {
            parts.Add($"[automationId={SnapshotHelper.EscapeName(automationId)}]");
        }

        parts.Add($"[ref={refId}]");
        parts.AddRange(SnapshotHelper.GetStateIndicators(element).Select(state => state switch
        {
            "disabled" => "!",
            "offscreen" => "~",
            "readonly" => "ro",
            _ => $"[{state}]"
        }));

        return string.Join(" ", parts);
    }

    protected override string BuildCompactRowLine(AutomationElement element, string refId, string? name, string role)
    {
        var values = SnapshotHelper.GetCompactRowValues(element);
        var parts = new List<string> { role };
        if (values.Count == 0 && !string.IsNullOrWhiteSpace(name))
        {
            parts.Add($"\"{SnapshotHelper.EscapeName(name)}\"");
        }

        parts.Add($"[ref={refId}]");
        parts.AddRange(SnapshotHelper.GetStateIndicators(element).Select(state => state switch
        {
            "disabled" => "!",
            "offscreen" => "~",
            "readonly" => "ro",
            _ => $"[{state}]"
        }));

        var line = string.Join(" ", parts);
        return values.Count == 0
            ? line
            : $"{line} | {string.Join(" | ", values.Select(value => $"\"{SnapshotHelper.EscapeName(value)}\""))}";
    }
}