using FlaUI.Core.AutomationElements;
using System.Text;

namespace ApplicationController.FlaUI;

public class AICompactSnapshotBuilder(ElementRegistry elementRegistry, int maxDepth = 100)
    : SnapshotBuilder(elementRegistry, maxDepth)
{
    protected override void AppendSnapshotHeader(StringBuilder sb)
    {
        sb.AppendLine("UI snapshot; [ref=id] is an interaction reference; ! disabled, ~ offscreen, ro read-only; other states are in [brackets].");
    }

    protected override string BuildSystemMenuItemLine(string name, string refId, bool isEnabled)
    {
        var disabled = isEnabled ? string.Empty : " !";
        return $"  - menuitem \"{EscapeName(name)}\" [ref={refId}]{disabled}";
    }

    protected override string BuildElementLine(AutomationElement element, string refId, string? name, string role)
    {
        var text = GetText(element);
        var displayName = string.IsNullOrEmpty(name) ? text : name;
        var parts = new List<string> { role };

        if (!string.IsNullOrWhiteSpace(displayName))
        {
            parts.Add($"\"{EscapeName(displayName)}\"");
        }

        if (!string.IsNullOrWhiteSpace(name)
            && !string.IsNullOrWhiteSpace(text)
            && !string.Equals(name, text, StringComparison.Ordinal))
        {
            parts.Add($"value=\"{EscapeName(text)}\"");
        }

        parts.Add($"[ref={refId}]");
        parts.AddRange(GetStateIndicators(element).Select(state => state switch
        {
            "disabled" => "!",
            "offscreen" => "~",
            "readonly" => "ro",
            _ => $"[{state}]"
        }));

        return string.Join(" ", parts);
    }
}