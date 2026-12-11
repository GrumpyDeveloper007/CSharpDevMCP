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
using System.ComponentModel;

namespace ApplicationController.MCP;

/// <summary>
/// Provides MCP tools for interacting with the application under test, such as getting snapshots, clicking elements, and setting text.
/// </summary>
[McpServerToolType]
public class ApplicationControllerMCP(SessionManager _sessionManager, AICompactSnapshotBuilder _snapshotBuilder, ElementRegistry _elementRegistry)
{
    [McpServerTool, Description("List all application windows")]
    public string GetApplicationsNames()
    {
        var prefixes = StaticSettings.SettingValues.ApplicationNamePrefixes;
        var applicationNames = _sessionManager.ListWindows()
            .Where(window => prefixes.Any(prefix => window.title.StartsWith(prefix, StringComparison.InvariantCultureIgnoreCase)))
            .Select(window => window.title);

        return string.Join(Environment.NewLine, applicationNames);
    }

    [McpServerTool, Description("Set the application to control/view")]
    public string SetApplicationName(string applicationName)
    {
        StaticSettings.SettingValues.ApplicationName = applicationName;
        return GetSnapshot();
    }

    [McpServerTool, Description("Get a UI snapshot. Optional rootRefId scopes the snapshot; activeWindowOnly defaults to true and can be set false to snapshot the parent window. maxDepth and maxItems bound output; includeOffscreen and interactiveOnly filter it; rowOffset and rowLimit page grid rows.")]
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
            var windows = _sessionManager.ListWindows();
            var (handle, title, processName) = windows.SingleOrDefault(o => o.title.StartsWith(StaticSettings.SettingValues.ApplicationName, StringComparison.InvariantCultureIgnoreCase));
            var window = _sessionManager.GetWindow(handle);
            if (window == null) return $"Could not find window.";

            string note = string.Empty;
            if (!string.IsNullOrWhiteSpace(rootRefId)
                && _elementRegistry.TryGetElementWindowHandle(rootRefId, out var rootWindowHandle))
            {
                handle = rootWindowHandle;
                window = _sessionManager.GetWindow(handle);
                if (window == null) return $"Could not find window for element ref {rootRefId}.";
            }
            else if (activeWindowOnly && _sessionManager.GetTopmostModalChildWindow(handle) is { } modalWindow)
            {
                note = $"Showing active modal window \"{modalWindow.title}\"; parent window is \"{title}\" (pass activeWindowOnly: false to snapshot the parent).{Environment.NewLine}";
                handle = modalWindow.handle;
                window = modalWindow.window;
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
            return $"Exception: {ex.Message}";
        }
    }


    [McpServerTool, Description("Get the text content of an element. Checks its value, text, name, and help text; optionally includes descendant text and document nodes.")]
    public string GetText(string elementRefId, bool includeDescendants = false)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found.";

            var text = GetElementText(element);
            if (includeDescendants || string.IsNullOrWhiteSpace(text))
            {
                var descendantText = element.FindAllDescendants()
                    .Where(descendant =>
                    {
                        var controlType = descendant.Properties.ControlType.ValueOrDefault;
                        return controlType == ControlType.Text || controlType == ControlType.Document;
                    })
                    .Select(GetElementText)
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
            return string.IsNullOrWhiteSpace(ex.Message) ? "Unable to get element text." : $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Set the text content of an element, preferring the Value pattern unless useKeyboard is true. Returns the current value after the operation.")]
    public string SetText(string elementRefId, string text, bool clear = true, bool pressEnter = false, bool useKeyboard = false)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found. ";

            var valuePattern = element.Patterns.Value;
            if (!useKeyboard && valuePattern.IsSupported && !valuePattern.Pattern.IsReadOnly.ValueOrDefault)
            {
                valuePattern.Pattern.SetValue(text);
                if (pressEnter) Keyboard.Press(VirtualKeyShort.RETURN);
            }
            else
            {
                FocusSafely(element);
                if (clear)
                {
                    Keyboard.TypeSimultaneously(VirtualKeyShort.CONTROL, VirtualKeyShort.KEY_A);
                    Keyboard.Press(VirtualKeyShort.BACK);
                }

                Keyboard.Type(text);
                if (pressEnter) Keyboard.Press(VirtualKeyShort.RETURN);
            }

            var currentValue = GetCurrentValue(element);
            return $"Current value: {currentValue}";

        }
        catch (Exception ex)
        {
            return $"Exception: {ex.Message}";
        }
    }

    //Element ref to capture. If omitted, captures the whole window.
    [McpServerTool, Description("Take a screenshot of a window or specific element. ")]
    public CallToolResult GetScreenshot()
    {
        try
        {
            var windows = _sessionManager.ListWindows();
            var app = windows.SingleOrDefault(o => o.title.StartsWith(StaticSettings.SettingValues.ApplicationName, StringComparison.InvariantCultureIgnoreCase));
            var window = _sessionManager.GetWindow(app.handle);
            if (window == null)
            {
                return new CallToolResult
                {
                    Content = [new TextContentBlock { Text = "Could not find window." }],
                    IsError = true
                };
            }

            using var capture = Capture.Element(window);

            using var stream = new MemoryStream();
            capture.Bitmap.Save(stream, System.Drawing.Imaging.ImageFormat.Png);
            return new CallToolResult
            {
                Content = [ImageContentBlock.FromBytes(stream.ToArray(), "image/png")]
            };
        }
        catch (Exception ex)
        {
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
        var doubleClick = false;
        var leftClick = true;
        return Click(leftClick, doubleClick, elementRefId, useMouse);
    }

    [McpServerTool, Description("Right-click an element or the window system menu icon")]
    public string RightClick(string elementRefId)
    {
        var doubleClick = false;
        var leftClick = false;
        return Click(leftClick, doubleClick, elementRefId, false);
    }

    [McpServerTool, Description("Double click on a element")]
    public string DoubleClick(string elementRefId)
    {
        var doubleClick = true;
        var leftClick = true;
        return Click(leftClick, doubleClick, elementRefId, false);
    }

    private string Click(bool leftClick, bool doubleClick, string elementRefId, bool useMouse)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            if (_elementRegistry.TryGetSystemMenuWindowHandle(elementRefId, out var windowHandle))
            {
                var window = _sessionManager.GetWindow(windowHandle) ?? throw new Exception($"Window not found: {windowHandle}");
                var result = SystemMenuHelper.RightClickWindowIcon(window, windowHandle);
                _elementRegistry.CacheSystemMenuItems(windowHandle, SystemMenuHelper.GetSystemMenuItems(window));
                return result;
            }

            if (_elementRegistry.TryGetSystemMenuCommand(elementRefId, out windowHandle, out var command, out var isEnabled))
            {
                var window = _sessionManager.GetWindow(windowHandle) ?? throw new Exception($"Window not found: {windowHandle}");
                return SystemMenuHelper.ExecuteSystemMenuCommand(window, windowHandle, command);
            }

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found. element count:{_elementRegistry.GetElementCount()}";
            var elementName = element.Properties.Name.ValueOrDefault ?? elementRefId;

            // Try Invoke pattern first (most reliable for buttons)
            if (!useMouse && leftClick && !doubleClick && element.Patterns.Invoke.IsSupported)
            {
                element.Patterns.Invoke.Pattern.Invoke();
                return $"Invoked {elementName}";
            }

            // Try Toggle pattern for checkboxes
            if (!useMouse && leftClick && !doubleClick && element.Patterns.Toggle.IsSupported)
            {
                element.Patterns.Toggle.Pattern.Toggle();
                var newState = element.Patterns.Toggle.Pattern.ToggleState.ValueOrDefault;
                return $"Toggled {elementName} to {newState}";
            }

            // Try SelectionItem pattern for list items
            if (!useMouse && leftClick && !doubleClick && element.Patterns.SelectionItem.IsSupported)
            {
                element.Patterns.SelectionItem.Pattern.Select();
                return $"Selected {elementName}";
            }

            // Fall back to mouse click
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
            return $"Exception: {ex.Message}";
        }

    }

    [McpServerTool, Description("Get an element's UI Automation properties, supported patterns, and states.")]
    public string GetElementDetails(string elementRefId)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found.";

            var name = element.Properties.Name.ValueOrDefault ?? string.Empty;
            var automationId = element.Properties.AutomationId.ValueOrDefault ?? string.Empty;
            var helpText = element.Properties.HelpText.ValueOrDefault ?? string.Empty;
            var className = element.Properties.ClassName.ValueOrDefault ?? string.Empty;
            var controlType = element.Properties.ControlType.ValueOrDefault.ToString();
            var boundingRectangle = element.Properties.BoundingRectangle.ValueOrDefault.ToString();
            var patterns = GetSupportedPatternNames(element);
            var states = GetElementStates(element);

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
            return string.IsNullOrWhiteSpace(ex.Message) ? "Unable to get element details." : $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Drag an element onto another element.")]
    public string DragAndDrop(string sourceRefId, string targetRefId)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            var source = _elementRegistry.GetElement(sourceRefId);
            if (source == null) return $"Element with ref {sourceRefId} not found.";
            var target = _elementRegistry.GetElement(targetRefId);
            if (target == null) return $"Element with ref {targetRefId} not found.";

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
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Scroll over an element in the up, down, left, or right direction by the specified number of wheel steps.")]
    public string Scroll(string elementRefId, string direction, int amount = 3)
    {
        try
        {
            if (!Enum.TryParse<ScrollDirection>(direction, true, out var scrollDirection))
                return $"Unknown scroll direction: {direction}. Use up, down, left, or right.";
            if (amount <= 0) return "Scroll amount must be greater than zero.";
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            var element = _elementRegistry.GetElement(elementRefId);
            if (element == null) return $"Element with ref {elementRefId} not found.";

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
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Press a named keyboard key or key combination, optionally focusing an element first.")]
    public string PressKey(string keys, string? elementRefId = null, string snapshotScope = "none")
    {
        try
        {
            if (!TryParseKeys(keys, out var virtualKeys))
                return $"Unknown key or key combination: {keys}";

            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();
            var element = string.IsNullOrWhiteSpace(elementRefId) ? null : _elementRegistry.GetElement(elementRefId);
            if (!string.IsNullOrWhiteSpace(elementRefId) && element == null)
                return $"Element with ref {elementRefId} not found.";

            ValidateSnapshotScope(snapshotScope);
            if (element != null) FocusSafely(element);
            if (virtualKeys.Length == 1)
                Keyboard.Press(virtualKeys[0]);
            else
                Keyboard.TypeSimultaneously(virtualKeys);

            var target = element == null ? "focused element" : elementRefId;
            return IncludeActionSnapshot($"Pressed {keys} on {target}", snapshotScope);
        }
        catch (Exception ex)
        {
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Type text into the focused element or an optionally specified element without clearing its current contents.")]
    public string SendKeys(string text, string? elementRefId = null)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();
            var element = string.IsNullOrWhiteSpace(elementRefId) ? null : _elementRegistry.GetElement(elementRefId);
            if (!string.IsNullOrWhiteSpace(elementRefId) && element == null)
                return $"Element with ref {elementRefId} not found.";

            if (element != null) FocusSafely(element);
            Keyboard.Type(text);
            return $"Typed text into {(element == null ? "focused element" : elementRefId)}.";
        }
        catch (Exception ex)
        {
            return $"Exception: {ex.Message}";
        }
    }

    [McpServerTool, Description("Find UI elements by case-insensitive substring or regex in Name, AutomationId, HelpText, or Value. Returns matching elements and their parent path with refs.")]
    public string FindElements(
    string? query,
    string? role,
    string? rootRefId,
    bool includeOffscreen = false,
    int maxResults = 25)
    {
        try
        {
            string handle;
            Window? window;
            if (!string.IsNullOrWhiteSpace(rootRefId))
            {
                if (!_elementRegistry.TryGetElementWindowHandle(rootRefId, out handle))
                    return $"Element with ref {rootRefId} not found.";
                window = _sessionManager.GetWindow(handle);
                if (window == null) return $"Could not find window for element ref {rootRefId}.";
            }
            else
            {
                var app = _sessionManager.ListWindows()
                    .SingleOrDefault(item => item.title.StartsWith(StaticSettings.SettingValues.ApplicationName, StringComparison.InvariantCultureIgnoreCase));
                handle = app.handle;
                window = _sessionManager.GetWindow(handle);
                if (window == null) return "Could not find window.";

                if (_sessionManager.GetTopmostModalChildWindow(handle) is { } modalWindow)
                {
                    handle = modalWindow.handle;
                    window = modalWindow.window;
                }
            }

            return _snapshotBuilder.FindElements(handle, window, query, role, rootRefId, includeOffscreen, maxResults);
        }
        catch (Exception ex)
        {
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
        ValidateSnapshotScope(snapshotScope);
        if (snapshotScope.Equals("none", StringComparison.OrdinalIgnoreCase)) return actionResult;

        return $"{actionResult}{Environment.NewLine}{GetSnapshot()}";
    }

    private static void ValidateSnapshotScope(string snapshotScope)
    {
        if (!snapshotScope.Equals("none", StringComparison.OrdinalIgnoreCase)
            && !snapshotScope.Equals("activeWindow", StringComparison.OrdinalIgnoreCase))
            throw new ArgumentException("snapshotScope must be 'none' or 'activeWindow'.", nameof(snapshotScope));
    }

    private static string? GetElementText(AutomationElement element)
    {
        string? text = null;
        if (element.Patterns.Value.IsSupported) text = element.Patterns.Value.Pattern.Value.ValueOrDefault;
        if (string.IsNullOrWhiteSpace(text) && element.Patterns.Text.IsSupported)
            text = element.Patterns.Text.Pattern.DocumentRange.GetText(-1);
        if (string.IsNullOrWhiteSpace(text)) text = element.Properties.Name.ValueOrDefault;
        if (string.IsNullOrWhiteSpace(text)) text = element.Properties.HelpText.ValueOrDefault;
        return text;
    }

    private static List<string> GetSupportedPatternNames(AutomationElement element)
    {
        var patterns = new List<string>();
        foreach (var property in element.Patterns.GetType().GetProperties())
        {
            try
            {
                var pattern = property.GetValue(element.Patterns);
                if (pattern?.GetType().GetProperty("IsSupported")?.GetValue(pattern) is true)
                    patterns.Add(property.Name);
            }
            catch
            {
            }
        }

        return patterns.OrderBy(name => name, StringComparer.Ordinal).ToList();
    }

    private static List<string> GetElementStates(AutomationElement element)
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


    private enum ScrollDirection
    {
        Up,
        Down,
        Left,
        Right
    }

    [McpServerTool, Description("Select a combo box item by its displayed text and return the selected value.")]
    public string SelectComboBoxItem(string comboBoxRefId, string itemText)
    {
        try
        {
            if (_elementRegistry.GetElementCount() == 0) GetSnapshot();

            var comboBox = _elementRegistry.GetElement(comboBoxRefId);
            if (comboBox == null) return $"Element with ref {comboBoxRefId} not found.";

            if (comboBox.Patterns.ExpandCollapse.IsSupported)
                comboBox.Patterns.ExpandCollapse.Pattern.Expand();
            else
                Mouse.Click(comboBox.GetClickablePoint());

            AutomationElement? item = null;
            var windows = _sessionManager.ListWindows();
            if (_elementRegistry.TryGetElementWindowHandle(comboBoxRefId, out var windowHandle)
                && _sessionManager.GetWindow(windowHandle) is { } window)
            {
                item = FindListItem(window, itemText);
            }

            item ??= FindListItem(comboBox, itemText);
            if (item == null)
            {
                foreach (var (handle, _, _) in windows)
                {
                    var candidateWindow = _sessionManager.GetWindow(handle);
                    if (candidateWindow == null) continue;
                    item = FindListItem(candidateWindow, itemText);
                    if (item != null) break;
                }
            }

            if (item == null) return $"Combo box item '{itemText}' not found.";

            if (item.Properties.IsOffscreen.ValueOrDefault && item.Patterns.ScrollItem.IsSupported)
                item.Patterns.ScrollItem.Pattern.ScrollIntoView();

            if (item.Patterns.SelectionItem.IsSupported)
                item.Patterns.SelectionItem.Pattern.Select();
            else
                Mouse.Click(item.GetClickablePoint());

            var selectedValue = GetCurrentValue(comboBox);
            return string.IsNullOrWhiteSpace(selectedValue)
                ? item.Properties.Name.ValueOrDefault ?? itemText
                : selectedValue;
        }
        catch (Exception ex)
        {
            return $"Exception: {ex.Message}";
        }
    }

    private static AutomationElement? FindListItem(AutomationElement root, string itemText)
    {
        return root.FindAllDescendants(cf => cf.ByControlType(ControlType.ListItem))
            .FirstOrDefault(candidate => string.Equals(
                candidate.Properties.Name.ValueOrDefault?.Trim(),
                itemText.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }


    private static void FocusSafely(AutomationElement element)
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

    private static string GetCurrentValue(AutomationElement element)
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

    private static bool TryParseKeys(string keys, out VirtualKeyShort[] virtualKeys)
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

}