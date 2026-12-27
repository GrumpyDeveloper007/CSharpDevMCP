using ApplicationController.Helper;
using ApplicationController.Services;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;
using System.ComponentModel;

namespace ApplicationController.MCP;

/// <summary>
/// Provides MCP tools for interacting with the application under test, such as getting snapshots, clicking elements, and setting text.
/// </summary>
[McpServerToolType]
public class ApplicationControllerMCP(ApplicationControllerService applicationController)
{
    [McpServerTool, Description("List application windows, marking unresponsive windows with [unresponsive].")]
    public string GetApplicationsNames()
    {
        Log.Information("Invoked MCP tool {Operation}", nameof(GetApplicationsNames));
        return TryRunLog(nameof(GetApplicationsNames), applicationController.GetApplicationsNames, ExceptionMessage);
    }

    [McpServerTool, Description("Set the application to control/view")]
    public string SetApplicationName(string applicationName)
    {
        Log.Information("Invoked MCP tool {Operation} with {ApplicationName}", nameof(SetApplicationName), LogHelper.SanitiseLogValue(applicationName));
        return TryRunLog(nameof(SetApplicationName), () => applicationController.SetApplicationName(applicationName), ExceptionMessage);
    }

    [McpServerTool, Description("Get a UI snapshot. Reports an unresponsive window before making UI Automation calls. Optional rootRefId scopes the snapshot; activeWindowOnly defaults to true and can be set false to snapshot the parent window. maxDepth and maxItems bound output; includeOffscreen and interactiveOnly filter it; rowOffset and rowLimit page grid rows.")]
    public string GetSnapshot(
        string? rootRefId = null,
        bool activeWindowOnly = true,
        int? maxDepth = 12,
        int? maxItems = 500,
        bool includeOffscreen = false,
        bool interactiveOnly = false,
        int rowOffset = 0,
        int? rowLimit = null)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {RootRefId}, {ActiveWindowOnly}, {MaxDepth}, {MaxItems}, {IncludeOffscreen}, {InteractiveOnly}, {RowOffset}, {RowLimit}",
            nameof(GetSnapshot), LogHelper.SanitiseLogValue(rootRefId), activeWindowOnly, maxDepth, maxItems, includeOffscreen, interactiveOnly, rowOffset, rowLimit);
        return TryRunLog(nameof(GetSnapshot),
            () => applicationController.GetSnapshot(rootRefId, activeWindowOnly, maxDepth, maxItems, includeOffscreen, interactiveOnly, rowOffset, rowLimit),
            ExceptionMessage);
    }

    [McpServerTool, Description("Get the text content of an element. Checks its value, text, name, and help text; optionally includes descendant text and document nodes.")]
    public string GetText(string elementRefId, bool includeDescendants = false)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}, {IncludeDescendants}", nameof(GetText), LogHelper.SanitiseLogValue(elementRefId), includeDescendants);
        return TryRunLog(nameof(GetText), () => applicationController.GetText(elementRefId, includeDescendants), ex =>
            string.IsNullOrWhiteSpace(ex.Message) ? "Unable to get element text." : $"Exception: {ex.Message}");
    }

    [McpServerTool, Description("Set the text content of an element, preferring the Value pattern unless useKeyboard is true. Returns the current value after the operation.")]
    public string SetText(string elementRefId, string text, bool clear = true, bool pressEnter = false, bool useKeyboard = false)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {ElementRefId}, {Text}, {Clear}, {PressEnter}, {UseKeyboard}",
            nameof(SetText), LogHelper.SanitiseLogValue(elementRefId), text, clear, pressEnter, useKeyboard);
        return TryRunLog(nameof(SetText), () => applicationController.SetText(elementRefId, text, clear, pressEnter, useKeyboard), ExceptionMessage);
    }

    [McpServerTool, Description("Take a screenshot of the application window or a specific element. Pass elementRefId to capture just that element. ")]
    public CallToolResult GetScreenshot(string? elementRefId = null)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(GetScreenshot), LogHelper.SanitiseLogValue(elementRefId));
        return TryRunLog(nameof(GetScreenshot), () =>
        {
            return applicationController.GetScreenshot(elementRefId);
        }, ex => ErrorResult($"Exception: {ex.Message}"));
    }

    [McpServerTool, Description("Left-click an element or a window system menu item. Set useMouse to true to force a real mouse click.")]
    public string Click(string elementRefId, bool useMouse = false)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}, {UseMouse}", nameof(Click), LogHelper.SanitiseLogValue(elementRefId), useMouse);
        return TryRunLog(nameof(Click), () => applicationController.Click(elementRefId, useMouse), ExceptionMessage);
    }

    [McpServerTool, Description("Right-click an element or the window system menu icon")]
    public string RightClick(string elementRefId)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(RightClick), LogHelper.SanitiseLogValue(elementRefId));
        return TryRunLog(nameof(RightClick), () => applicationController.RightClick(elementRefId), ExceptionMessage);
    }

    [McpServerTool, Description("Double click on a element")]
    public string DoubleClick(string elementRefId)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(DoubleClick), LogHelper.SanitiseLogValue(elementRefId));
        return TryRunLog(nameof(DoubleClick), () => applicationController.DoubleClick(elementRefId), ExceptionMessage);
    }

    [McpServerTool, Description("Get an element's UI Automation properties, supported patterns, and states.")]
    public string GetElementDetails(string elementRefId)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(GetElementDetails), LogHelper.SanitiseLogValue(elementRefId));
        return TryRunLog(nameof(GetElementDetails), () => applicationController.GetElementDetails(elementRefId), ex =>
            string.IsNullOrWhiteSpace(ex.Message) ? "Unable to get element details." : $"Exception: {ex.Message}");
    }

    [McpServerTool, Description("Drag an element onto another element.")]
    public string DragAndDrop(string sourceRefId, string targetRefId)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {SourceRefId}, {TargetRefId}",
            nameof(DragAndDrop), LogHelper.SanitiseLogValue(sourceRefId), LogHelper.SanitiseLogValue(targetRefId));
        return TryRunLog(nameof(DragAndDrop), () => applicationController.DragAndDrop(sourceRefId, targetRefId), ExceptionMessage);
    }

    [McpServerTool, Description("Scroll over an element in the up, down, left, or right direction by the specified number of wheel steps.")]
    public string Scroll(string elementRefId, string direction, int amount = 3)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {ElementRefId}, {Direction}, {Amount}",
            nameof(Scroll), LogHelper.SanitiseLogValue(elementRefId), LogHelper.SanitiseLogValue(direction), amount);
        return TryRunLog(nameof(Scroll), () => applicationController.Scroll(elementRefId, direction, amount), ExceptionMessage);
    }

    [McpServerTool, Description("Press a named keyboard key or key combination, optionally focusing an element first.")]
    public string PressKey(string keys, string? elementRefId = null, string snapshotScope = "none")
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {Keys}, {ElementRefId}, {SnapshotScope}",
            nameof(PressKey), LogHelper.SanitiseLogValue(keys), LogHelper.SanitiseLogValue(elementRefId), LogHelper.SanitiseLogValue(snapshotScope));
        return TryRunLog(nameof(PressKey), () => applicationController.PressKey(keys, elementRefId, snapshotScope), ExceptionMessage);
    }

    [McpServerTool, Description("Type text into the focused element or an optionally specified element without clearing its current contents.")]
    public string SendKeys(string text, string? elementRefId = null)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {Text}, {ElementRefId}",
            nameof(SendKeys), text, LogHelper.SanitiseLogValue(elementRefId));
        return TryRunLog(nameof(SendKeys), () => applicationController.SendKeys(text, elementRefId), ExceptionMessage);
    }

    [McpServerTool, Description("Find UI elements by case-insensitive substring or regex in Name, AutomationId, HelpText, or Value. Returns matching elements in a merged parent tree with refs.")]
    public string FindElements(
        string? query,
        string? role,
        string? rootRefId,
        bool includeOffscreen = false,
        int maxResults = 25)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {Query}, {Role}, {RootRefId}, {IncludeOffscreen}, {MaxResults}",
            nameof(FindElements), query, LogHelper.SanitiseLogValue(role), LogHelper.SanitiseLogValue(rootRefId), includeOffscreen, maxResults);
        return TryRunLog(nameof(FindElements), () => applicationController.FindElements(query, role, rootRefId, includeOffscreen, maxResults), ExceptionMessage);
    }

    [McpServerTool, Description("Select a combo box item by its displayed text and return the selected value.")]
    public string SelectComboBoxItem(string comboBoxRefId, string itemText)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {ComboBoxRefId}, {ItemText}",
            nameof(SelectComboBoxItem), LogHelper.SanitiseLogValue(comboBoxRefId), itemText);
        return TryRunLog(nameof(SelectComboBoxItem), () => applicationController.SelectComboBoxItem(comboBoxRefId, itemText), ExceptionMessage);
    }

    private static T TryRunLog<T>(string operation, Func<T> action, Func<Exception, T> onError)
    {
        try
        {
            return action();
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", operation);
            return onError(ex);
        }
    }

    private static string ExceptionMessage(Exception ex) => $"Exception: {ex.Message}";

    private static CallToolResult ErrorResult(string message)
    {
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = message }],
            IsError = true
        };
    }
}