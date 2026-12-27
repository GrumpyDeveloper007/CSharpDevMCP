using ApplicationController.FlaUI;
using ApplicationController.Helper;
using ApplicationController.Settings;
using FlaUI.Core.Capturing;
using FlaUI.Core.AutomationElements;
using FlaUI.Core.Definitions;
using FlaUI.Core.Input;
using FlaUI.Core.WindowsAPI;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using Serilog;
using System.ComponentModel;
using ApplicationController.Model;

namespace ApplicationController.MCP;

/// <summary>
/// Provides MCP tools for interacting with the application under test, such as getting snapshots, clicking elements, and setting text.
/// </summary>
[McpServerToolType]
public class ApplicationControllerMCP(SessionManager _sessionManager, AICompactSnapshotBuilder _snapshotBuilder, ElementRegistry _elementRegistry)
{
    private const string UnresponsiveWindowMessage = "Window is unresponsive (UI thread blocked)";

    [McpServerTool, Description("List application windows, marking unresponsive windows with [unresponsive].")]
    public string GetApplicationsNames()
    {
        Log.Information("Invoked MCP tool {Operation}", nameof(GetApplicationsNames));
        var prefixes = StaticSettings.SettingValues.ApplicationNamePrefixes;
        var applicationNames = _sessionManager.ListWindowDetails()
            .Where(window => prefixes.Any(prefix => window.title.StartsWith(prefix, StringComparison.InvariantCultureIgnoreCase)))
            .Select(window => window.isResponsive ? window.title : $"{window.title} [unresponsive]");

        return string.Join(Environment.NewLine, applicationNames);
    }

    [McpServerTool, Description("Set the application to control/view")]
    public string SetApplicationName(string applicationName)
    {
        Log.Information("Invoked MCP tool {Operation} with {ApplicationName}", nameof(SetApplicationName), LogHelper.SanitizeLogValue(applicationName));
        StaticSettings.SettingValues.ApplicationName = applicationName;
        if (FindApplicationWindow() is { } window)
        {
            if (!_sessionManager.IsWindowResponsive(window.handle)) return UnresponsiveWindowMessage;
            _sessionManager.FocusWindow(window.handle);
        }

        return GetSnapshot();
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
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {RootRefId}, {ActiveWindowOnly}, {MaxDepth}, {MaxItems}, {IncludeOffscreen}, {InteractiveOnly}, {RowOffset}, {RowLimit}",
                nameof(GetSnapshot), LogHelper.SanitizeLogValue(rootRefId), activeWindowOnly, maxDepth, maxItems, includeOffscreen, interactiveOnly, rowOffset, rowLimit);
            var applicationWindow = FindApplicationWindow();
            if (applicationWindow is not { } app) return "Could not find window.";
            if (!app.isResponsive || !_sessionManager.IsWindowResponsive(app.handle)) return UnresponsiveWindowMessage;

            var (handle, title, processName, _) = app;

            if (!string.IsNullOrWhiteSpace(rootRefId)
                && _elementRegistry.TryGetElementWindowHandle(rootRefId, out var rootWindowHandle))
            {
                handle = rootWindowHandle;
                if (!_sessionManager.IsWindowResponsive(handle)) return UnresponsiveWindowMessage;
            }

            var window = _sessionManager.GetWindow(handle);
            if (window == null) return $"Could not find window.";

            string note = string.Empty;
            if (string.IsNullOrWhiteSpace(rootRefId)
                && activeWindowOnly && _sessionManager.GetTopmostModalChildWindow(handle) is { } modalWindow)
            {
                note = $"Showing active modal window \"{modalWindow.title}\"; parent window is \"{title}\" (pass activeWindowOnly: false to snapshot the parent).{Environment.NewLine}";
                handle = modalWindow.handle;
                window = modalWindow.window;
            }
            else if (string.IsNullOrWhiteSpace(rootRefId)
                && activeWindowOnly && _sessionManager.GetTopmostPopupWindow(handle) is { } popupWindow)
            {
                note = $"Showing active popup window; parent window is \"{title}\" (pass activeWindowOnly: false to snapshot the parent).{Environment.NewLine}";
                handle = popupWindow.handle;
                window = popupWindow.window;
            }

            var snapshotText = _snapshotBuilder.BuildSnapshot(
                handle,
                window,
                rootRefId,
                maxDepth,
                maxItems,
                includeOffscreen,
                interactiveOnly,
                rowOffset,
                rowLimit);
            return note + snapshotText;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(GetSnapshot));
            return $"Exception: {ex.Message}";
        }
    }


    [McpServerTool, Description("Get the text content of an element. Checks its value, text, name, and help text; optionally includes descendant text and document nodes.")]
    public string GetText(string elementRefId, bool includeDescendants = false)
    {
        try
        {
            Log.Information("Invoked MCP tool {Operation} with {ElementRefId}, {IncludeDescendants}", nameof(GetText), LogHelper.SanitizeLogValue(elementRefId), includeDescendants);
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found.";
            if (GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            var text = ApplicationControllerHelper.GetElementText(element);
            if (includeDescendants || string.IsNullOrWhiteSpace(text))
            {
                var descendantText = element.FindAllDescendants()
                    .Where(descendant =>
                    {
                        var controlType = descendant.Properties.ControlType.ValueOrDefault;
                        return controlType == ControlType.Text || controlType == ControlType.Document;
                    })
                    .Select(ApplicationControllerHelper.GetElementText)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                if (includeDescendants && !string.IsNullOrWhiteSpace(text))
                    descendantText.Insert(0, text);

                if (descendantText.Count > 0) text = string.Join(Environment.NewLine, descendantText);
            }

            return string.IsNullOrWhiteSpace(text) ? $"No text available for element {elementRefId}." : text;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(GetText));
            return string.IsNullOrWhiteSpace(ex.Message) ? "Unable to get element text." : $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Set the text content of an element, preferring the Value pattern unless useKeyboard is true. Returns the current value after the operation.")]
    public string SetText(string elementRefId, string text, bool clear = true, bool pressEnter = false, bool useKeyboard = false)
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {ElementRefId}, {TextLength}, {Clear}, {PressEnter}, {UseKeyboard}",
                nameof(SetText), LogHelper.SanitizeLogValue(elementRefId), text?.Length, clear, pressEnter, useKeyboard);
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found. ";
            if (GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            var valuePattern = element.Patterns.Value;
            if (!useKeyboard && valuePattern.IsSupported && !valuePattern.Pattern.IsReadOnly.ValueOrDefault)
            {
                valuePattern.Pattern.SetValue(text ?? "");
                if (pressEnter) Keyboard.Press(VirtualKeyShort.RETURN);
            }
            else
            {
                ApplicationControllerHelper.FocusSafely(element);
                if (clear)
                {
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
                    Keyboard.Press(VirtualKeyShort.BACK);
                }

                Keyboard.Type(text ?? "");
                if (pressEnter) Keyboard.Press(VirtualKeyShort.RETURN);
                Wait.UntilInputIsProcessed();
            }

            var currentValue = ApplicationControllerHelper.GetCurrentValue(element);
            return $"Current value: {currentValue}";

        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(SetText));
            return $"Exception: {ex.Message}";
        }
    }

    // Element ref to capture. If omitted, captures the whole window.
    [McpServerTool, Description("Take a screenshot of the application window or a specific element. Pass elementRefId to capture just that element. ")]
    public CallToolResult GetScreenshot(string? elementRefId = null)
    {
        try
        {
            Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(GetScreenshot), LogHelper.SanitizeLogValue(elementRefId));
            AutomationElement? element = null;
            Window? window = null;
            if (!string.IsNullOrWhiteSpace(elementRefId))
            {
                if (_elementRegistry.GetElementCount() == 0)
                {
                    if (GetUnresponsiveApplicationMessage() is not null) return UnresponsiveScreenshotResult();
                    if (GetSnapshot() == UnresponsiveWindowMessage) return UnresponsiveScreenshotResult();
                }

                element = _elementRegistry.GetElement(elementRefId);
                if (element == null)
                {
                    return new CallToolResult
                    {
                        Content = [new TextContentBlock { Text = $"Element with ref {elementRefId} not found." }],
                        IsError = true
                    };
                }
                if (GetUnresponsiveElementMessage(elementRefId) is not null) return UnresponsiveScreenshotResult();
            }
            else
            {
                var applicationWindow = FindApplicationWindow();
                if (applicationWindow is not { } app)
                {
                    return new CallToolResult
                    {
                        Content = [new TextContentBlock { Text = "Could not find window." }],
                        IsError = true
                    };
                }
                if (!app.isResponsive || !_sessionManager.IsWindowResponsive(app.handle)) return UnresponsiveScreenshotResult();

                window = _sessionManager.GetWindow(app.handle);
                if (window == null)
                {
                    return new CallToolResult
                    {
                        Content = [new TextContentBlock { Text = "Could not find window." }],
                        IsError = true
                    };
                }
            }

            using var capture = element == null ? Capture.Element(window!) : Capture.Element(element);

            using var stream = new MemoryStream();
            capture.Bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return new CallToolResult
            {
                Content = [ImageContentBlock.FromBytes(stream.ToArray(), "image/png")]
            };
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(GetScreenshot));
            return new CallToolResult
            {
                Content = [new TextContentBlock { Text = $"Exception: {ex.Message}" }],
                IsError = true
            };
        }
    }


    [McpServerTool, Description("Left-click an element or a window system menu item. Set useMouse to true to force a real mouse click.")]
    public string Click(string elementRefId, bool useMouse = false)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}, {UseMouse}", nameof(Click), LogHelper.SanitizeLogValue(elementRefId), useMouse);
        var doubleClick = false;
        var leftClick = true;
        return Click(leftClick, doubleClick, elementRefId, useMouse);
    }

    [McpServerTool, Description("Right-click an element or the window system menu icon")]
    public string RightClick(string elementRefId)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(RightClick), LogHelper.SanitizeLogValue(elementRefId));
        var doubleClick = false;
        var leftClick = false;
        return Click(leftClick, doubleClick, elementRefId, false);
    }

    [McpServerTool, Description("Double click on a element")]
    public string DoubleClick(string elementRefId)
    {
        Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(DoubleClick), LogHelper.SanitizeLogValue(elementRefId));
        var doubleClick = true;
        var leftClick = true;
        return Click(leftClick, doubleClick, elementRefId, false);
    }


    [McpServerTool, Description("Get an element's UI Automation properties, supported patterns, and states.")]
    public string GetElementDetails(string elementRefId)
    {
        try
        {
            Log.Information("Invoked MCP tool {Operation} with {ElementRefId}", nameof(GetElementDetails), LogHelper.SanitizeLogValue(elementRefId));
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found.";
            if (GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            var name = element.Properties.Name.ValueOrDefault ?? string.Empty;
            var automationId = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            var helpText = element.Properties.HelpText.ValueOrDefault ?? string.Empty;
            var className = element.Properties.ClassName.ValueOrDefault ?? string.Empty;
            var controlType = element.Properties.ControlType.ValueOrDefault.ToString();
            var boundingRectangle = element.Properties.BoundingRectangle.ValueOrDefault.ToString();
            var patterns = ApplicationControllerHelper.GetSupportedPatternNames(element);
            var states = ApplicationControllerHelper.GetElementStates(element);

            return $"Name: {name}{Environment.NewLine}" +
                $"AutomationId: {automationId}{Environment.NewLine}" +
                $"HelpText: {helpText}{Environment.NewLine}" +
                $"ClassName: {className}{Environment.NewLine}" +
                $"ControlType: {controlType}{Environment.NewLine}" +
                $"BoundingRectangle: {boundingRectangle}{Environment.NewLine}" +
                $"SupportedPatterns: {(patterns.Count == 0 ? "none" : string.Join(", ", patterns))}{Environment.NewLine}" +
                $"States: {(states.Count == 0 ? "none" : string.Join(", ", states))}";
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(GetElementDetails));
            return string.IsNullOrWhiteSpace(ex.Message) ? "Unable to get element details." : $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Drag an element onto another element.")]
    public string DragAndDrop(string sourceRefId, string targetRefId)
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {SourceRefId}, {TargetRefId}",
                nameof(DragAndDrop), LogHelper.SanitizeLogValue(sourceRefId), LogHelper.SanitizeLogValue(targetRefId));
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            var source = _elementRegistry.GetElement(sourceRefId);
            if (source == null) return $"Element with ref {sourceRefId} not found.";
            var target = _elementRegistry.GetElement(targetRefId);
            if (target == null) return $"Element with ref {targetRefId} not found.";
            if (GetUnresponsiveElementMessage(sourceRefId) is { } unresponsiveSourceMessage) return unresponsiveSourceMessage;
            if (GetUnresponsiveElementMessage(targetRefId) is { } unresponsiveTargetMessage) return unresponsiveTargetMessage;

            if (source.Properties.IsOffscreen.ValueOrDefault && source.Patterns.ScrollItem.IsSupported)
                source.Patterns.ScrollItem.Pattern.ScrollIntoView();
            if (target.Properties.IsOffscreen.ValueOrDefault && target.Patterns.ScrollItem.IsSupported)
                target.Patterns.ScrollItem.Pattern.ScrollIntoView();

            var startPoint = source.GetClickablePoint();
            var endPoint = target.GetClickablePoint();
            Mouse.MoveTo(startPoint);
            Thread.Sleep(100);
            Mouse.Drag(startPoint, endPoint);
            Thread.Sleep(100);

            return $"Dragged {sourceRefId} to {targetRefId}.";
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(DragAndDrop));
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Scroll over an element in the up, down, left, or right direction by the specified number of wheel steps.")]
    public string Scroll(string elementRefId, string direction, int amount = 3)
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {ElementRefId}, {Direction}, {Amount}",
                nameof(Scroll), LogHelper.SanitizeLogValue(elementRefId), LogHelper.SanitizeLogValue(direction), amount);
            if (!Enum.TryParse<ScrollDirection>(direction, true, out var scrollDirection))
                return $"Unknown scroll direction: {direction}. Use up, down, left, or right.";
            if (amount <= 0) return "Scroll amount must be greater than zero.";
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found.";
            if (GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            Mouse.MoveTo(element.GetClickablePoint());
            switch (scrollDirection)
            {
                case ScrollDirection.Up:
                    Mouse.Scroll(amount);
                    break;
                case ScrollDirection.Down:
                    Mouse.Scroll(-amount);
                    break;
                case ScrollDirection.Left:
                    Mouse.HorizontalScroll(-amount);
                    break;
                case ScrollDirection.Right:
                    Mouse.HorizontalScroll(amount);
                    break;
            }

            return $"Scrolled {direction.ToLowerInvariant()} over {elementRefId} by {amount}.";
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(Scroll));
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Press a named keyboard key or key combination, optionally focusing an element first.")]
    public string PressKey(string keys, string? elementRefId = null, string snapshotScope = "none")
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {Keys}, {ElementRefId}, {SnapshotScope}",
                nameof(PressKey), LogHelper.SanitizeLogValue(keys), LogHelper.SanitizeLogValue(elementRefId), LogHelper.SanitizeLogValue(snapshotScope));
            if (!ApplicationControllerHelper.TryParseKeys(keys, out var virtualKeys))
                return $"Unknown key or key combination: {keys}";

            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }
            var element = string.IsNullOrWhiteSpace(elementRefId) ? null : _elementRegistry.GetElement(elementRefId);
            if (!string.IsNullOrWhiteSpace(elementRefId) && element == null)
                return $"Element with ref {elementRefId} not found.";
            if (!string.IsNullOrWhiteSpace(elementRefId)
                && GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            ApplicationControllerHelper.ValidateSnapshotScope(snapshotScope);
            if (element != null) ApplicationControllerHelper.FocusSafely(element);
            if (virtualKeys.Length == 1)
                Keyboard.Press(virtualKeys[0]);
            else
                Keyboard.TypeSimultaneously(virtualKeys);

            var target = element == null ? "focused element" : elementRefId;
            return IncludeActionSnapshot($"Pressed {keys} on {target}", snapshotScope);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(PressKey));
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Type text into the focused element or an optionally specified element without clearing its current contents.")]
    public string SendKeys(string text, string? elementRefId = null)
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {TextLength}, {ElementRefId}",
                nameof(SendKeys), text?.Length, LogHelper.SanitizeLogValue(elementRefId));
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }
            var element = string.IsNullOrWhiteSpace(elementRefId) ? null : _elementRegistry.GetElement(elementRefId);
            if (!string.IsNullOrWhiteSpace(elementRefId) && element == null)
                return $"Element with ref {elementRefId} not found.";
            if (!string.IsNullOrWhiteSpace(elementRefId)
                && GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            if (element != null) ApplicationControllerHelper.FocusSafely(element);
            Keyboard.Type(text ?? "");
            return $"Typed text into {(element == null ? "focused element" : elementRefId)}.";
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(SendKeys));
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Find UI elements by case-insensitive substring or regex in Name, AutomationId, HelpText, or Value. Returns matching elements in a merged parent tree with refs.")]
    public string FindElements(
    string? query,
    string? role,
    string? rootRefId,
    bool includeOffscreen = false,
    int maxResults = 25)
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {QueryLength}, {Role}, {RootRefId}, {IncludeOffscreen}, {MaxResults}",
                nameof(FindElements), query?.Length, LogHelper.SanitizeLogValue(role), LogHelper.SanitizeLogValue(rootRefId), includeOffscreen, maxResults);
            string handle;
            Window? window;
            if (!string.IsNullOrWhiteSpace(rootRefId))
            {
                if (!_elementRegistry.TryGetElementWindowHandle(rootRefId, out handle))
                    return $"Element with ref {rootRefId} not found.";
                if (!_sessionManager.IsWindowResponsive(handle)) return UnresponsiveWindowMessage;
                window = _sessionManager.GetWindow(handle);
                if (window == null) return $"Could not find window for element ref {rootRefId}.";
            }
            else
            {
                var applicationWindow = FindApplicationWindow();
                if (applicationWindow is not { } app) return "Could not find window.";
                if (!app.isResponsive || !_sessionManager.IsWindowResponsive(app.handle)) return UnresponsiveWindowMessage;

                handle = app.handle;
                window = _sessionManager.GetWindow(handle);
                if (window == null) return "Could not find window.";

                if (_sessionManager.GetTopmostModalChildWindow(handle) is { } modalWindow)
                {
                    handle = modalWindow.handle;
                    window = modalWindow.window;
                }
                else if (_sessionManager.GetTopmostPopupWindow(handle) is { } popupWindow)
                {
                    handle = popupWindow.handle;
                    window = popupWindow.window;
                }
            }

            return _snapshotBuilder.FindElements(handle, window, query, role, rootRefId, includeOffscreen, maxResults);
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(FindElements));
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Select a combo box item by its displayed text and return the selected value.")]
    public string SelectComboBoxItem(string comboBoxRefId, string itemText)
    {
        try
        {
            Log.Information(
                "Invoked MCP tool {Operation} with {ComboBoxRefId}, {ItemTextLength}",
                nameof(SelectComboBoxItem), LogHelper.SanitizeLogValue(comboBoxRefId), itemText?.Length);
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            var comboBox = _elementRegistry.GetElement(comboBoxRefId);
            if (comboBox == null) return $"Element with ref {comboBoxRefId} not found.";
            if (GetUnresponsiveElementMessage(comboBoxRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;

            if (comboBox.Patterns.ExpandCollapse.IsSupported)
                comboBox.Patterns.ExpandCollapse.Pattern.Expand();
            else
                Mouse.Click(comboBox.GetClickablePoint());

            if (GetUnresponsiveElementMessage(comboBoxRefId) is { } unresponsiveAfterExpandMessage) return unresponsiveAfterExpandMessage;

            AutomationElement? item = null;
            var windows = _elementRegistry.TryGetElementWindowHandle(comboBoxRefId, out var windowHandle)
                ? _sessionManager.GetWindowsForProcess(windowHandle)
                : [];
            var popupWindow = _sessionManager.GetTopmostPopupWindow(windowHandle);
            if (popupWindow is { } popup)
            {
                item = ApplicationControllerHelper.FindListItem(popup.window, itemText);
            }

            if (item == null && _sessionManager.GetWindow(windowHandle) is { } window)
            {
                item = ApplicationControllerHelper.FindListItem(window, itemText);
            }

            item ??= ApplicationControllerHelper.FindListItem(comboBox, itemText);
            if (item == null)
            {
                foreach (var (_, _, candidateWindow) in windows)
                {
                    item = ApplicationControllerHelper.FindListItem(candidateWindow, itemText);
                    if (item != null) break;
                }
            }

            if (item == null) return $"Combo box item '{itemText}' not found.";
            if (GetUnresponsiveElementMessage(comboBoxRefId) is { } unresponsiveBeforeSelectMessage) return unresponsiveBeforeSelectMessage;

            if (item.Properties.IsOffscreen.ValueOrDefault && item.Patterns.ScrollItem.IsSupported)
                item.Patterns.ScrollItem.Pattern.ScrollIntoView();

            if (item.Patterns.SelectionItem.IsSupported)
                item.Patterns.SelectionItem.Pattern.Select();
            else
                Mouse.Click(item.GetClickablePoint());

            var selectedValue = ApplicationControllerHelper.GetCurrentValue(comboBox);
            return string.IsNullOrWhiteSpace(selectedValue)
                ? item.Properties.Name.ValueOrDefault ?? itemText
                : selectedValue;
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", nameof(SelectComboBoxItem));
            return $"Exception: {ex.Message}";
        }
    }


    /*
[McpServerTool, Description("Focus a window by its handle from GetWindows.")]
public string FocusWindow(string handle)
{
    try
    {
        _sessionManager.FocusWindow(handle);
        return $"Focused window {handle}.";
    }
    catch (Exception ex)
    {
        return $"Exception: {ex.Message}";
    }
}*/

    private string IncludeActionSnapshot(string actionResult, string snapshotScope)
    {
        ApplicationControllerHelper.ValidateSnapshotScope(snapshotScope);
        if (snapshotScope.Equals("none", StringComparison.OrdinalIgnoreCase)) return actionResult;

        return $"{actionResult}{Environment.NewLine}{GetSnapshot()}";
    }

    private string Click(bool leftClick, bool doubleClick, string elementRefId, bool useMouse)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0)
            {
                if (GetUnresponsiveApplicationMessage() is { } unresponsiveMessage) return unresponsiveMessage;
                GetSnapshot();
            }

            if (_elementRegistry.TryGetSystemMenuWindowHandle(elementRefId, out var windowHandle))
            {
                if (!_sessionManager.IsWindowResponsive(windowHandle)) return UnresponsiveWindowMessage;
                var window = _sessionManager.GetWindow(windowHandle) ?? throw new Exception($"Window not found: {windowHandle}");
                var result = SystemMenuHelper.RightClickWindowIcon(window, windowHandle);
                _elementRegistry.CacheSystemMenuItems(windowHandle, SystemMenuHelper.GetSystemMenuItems(window));
                return result;
            }

            if (_elementRegistry.TryGetSystemMenuCommand(elementRefId, out windowHandle, out var command, out var isEnabled))
            {
                if (!_sessionManager.IsWindowResponsive(windowHandle)) return UnresponsiveWindowMessage;
                var window = _sessionManager.GetWindow(windowHandle) ?? throw new Exception($"Window not found: {windowHandle}");
                return SystemMenuHelper.ExecuteSystemMenuCommand(window, windowHandle, command);
            }

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found. element count:{_elementRegistry.GetElementCount()}";
            if (GetUnresponsiveElementMessage(elementRefId) is { } unresponsiveElementMessage) return unresponsiveElementMessage;
            var elementName = element.Properties.Name.ValueOrDefault ?? elementRefId;

            // Toggle first so checkbox state changes are not mistaken for selection or invocation.
            if (!useMouse && leftClick && !doubleClick
                && element.Patterns.Toggle.IsSupported)
            {
                element.Patterns.Toggle.Pattern.Toggle();
                var newState = element.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault;
                var stateLabel = newState switch
                {
                    ToggleState.On => "checked",
                    ToggleState.Off => "unchecked",
                    ToggleState.Indeterminate => "indeterminate",
                    _ => newState.ToString().ToLowerInvariant()
                };
                return $"Toggled {elementName} [{stateLabel}]";
            }

            // Try Invoke pattern for controls without a Toggle pattern.
            if (!useMouse && leftClick && !doubleClick && element.Patterns.Invoke.IsSupported)
            {
                element.Patterns.Invoke.Pattern.Invoke();
                return $"Invoked {elementName}";
            }

            // Try SelectionItem pattern for list items
            if (!useMouse && leftClick && !doubleClick && element.Patterns.SelectionItem.IsSupported)
            {
                element.Patterns.SelectionItem.Pattern.Select();
                return $"Selected {elementName}";
            }

            // Fall back to mouse click
            if (_elementRegistry.TryGetElementWindowHandle(elementRefId, out var targetWindowHandle))
                _sessionManager.FocusWindow(targetWindowHandle);

            if (element.Properties.IsOffscreen.ValueOrDefault && element.Patterns.ScrollItem.IsSupported)
                element.Patterns.ScrollItem.Pattern.ScrollIntoView();

            var clickPoint = element.GetClickablePoint();

            var mouseButton = leftClick switch
            {
                false => MouseButton.Right,
                //"middle" => MouseButton.Middle,
                _ => MouseButton.Left
            };

            if (doubleClick)
            {
                Mouse.DoubleClick(clickPoint, mouseButton);
                return $"Double-clicked {elementName}";
            }
            else
            {
                Mouse.Click(clickPoint, mouseButton);
                return $"Clicked {elementName}";
            }
        }
        catch (Exception ex)
        {
            Log.Error(ex, "Unhandled exception in {Operation}", "Click");
            return $"Exception: {ex.Message}";
        }

    }

    private (string handle, string title, string? processName, bool isResponsive)? FindApplicationWindow()
    {
        var applicationName = StaticSettings.SettingValues.ApplicationName;
        var windows = _sessionManager.ListWindowDetails();
        var exactMatch = windows.FirstOrDefault(window => string.Equals(
            window.title, applicationName, StringComparison.InvariantCultureIgnoreCase));
        if (!string.IsNullOrEmpty(exactMatch.handle)) return exactMatch;

        var prefixMatch = windows.FirstOrDefault(window => window.title.StartsWith(
            applicationName, StringComparison.InvariantCultureIgnoreCase));
        return string.IsNullOrEmpty(prefixMatch.handle) ? null : prefixMatch;
    }

    private string? GetUnresponsiveApplicationMessage()
    {
        return FindApplicationWindow() is { } window && !_sessionManager.IsWindowResponsive(window.handle)
            ? UnresponsiveWindowMessage
            : null;
    }

    private string? GetUnresponsiveElementMessage(string elementRefId)
    {
        return _elementRegistry.TryGetElementWindowHandle(elementRefId, out var windowHandle)
            && !_sessionManager.IsWindowResponsive(windowHandle)
                ? UnresponsiveWindowMessage
                : null;
    }

    private static CallToolResult UnresponsiveScreenshotResult()
    {
        return new CallToolResult
        {
            Content = [new TextContentBlock { Text = UnresponsiveWindowMessage }],
            IsError = true
        };
    }


}