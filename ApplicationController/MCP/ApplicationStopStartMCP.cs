using ApplicationController.Helper;
using ApplicationController.Settings;
using ModelContextProtocol.Server;
using Serilog;
using System.ComponentModel;
using System.Diagnostics;

namespace ApplicationController.MCP;

[McpServerToolType]
public class ApplicationStopStartMCP
{
    [McpServerTool, Description("Lists applications under test")]
    public string ListApplications()
    {
        Log.Information("Invoked MCP tool {Operation}", nameof(ListApplications));
        var applications = StaticSettings.SettingValues.Applications;
        return applications.Count == 0
            ? "No applications are configured in Values.Applications."
            : string.Join(Environment.NewLine, applications.Select(application => application.Name));
    }

    [McpServerTool, Description("Starts an application under test")]
    public string StartApplication(string name)
    {
        Log.Information("Invoked MCP tool {Operation} with {ApplicationName}", nameof(StartApplication), LogHelper.SanitiseLogValue(name));
        var application = FindApplication(name);
        if (application is null) return $"Application '{name}' is not configured in Values.Applications.";
        if (string.IsNullOrWhiteSpace(application.Path)) return $"Application '{name}' has no executable path configured.";
        if (!File.Exists(application.Path)) return $"Application executable was not found: {application.Path}";

        var processName = Path.GetFileNameWithoutExtension(application.Path);
        var processes = Process.GetProcessesByName(processName);
        var isRunning = processes.Length > 0;
        foreach (var process in processes) process.Dispose();
        if (isRunning) return $"Application '{application.Name}' is already running.";

        Process.Start(new ProcessStartInfo(application.Path) { UseShellExecute = true });
        return $"Started application '{application.Name}'.";
    }


    [McpServerTool, Description("Stops an application under test")]
    public string StopApplication(string name)
    {
        Log.Information("Invoked MCP tool {Operation} with {ApplicationName}", nameof(StopApplication), LogHelper.SanitiseLogValue(name));
        var application = FindApplication(name);
        if (application is null) return $"Application '{name}' is not configured in Values.Applications.";
        if (string.IsNullOrWhiteSpace(application.Path)) return $"Application '{name}' has no executable path configured.";

        var processName = Path.GetFileNameWithoutExtension(application.Path);
        var processes = Process.GetProcessesByName(processName);
        if (processes.Length == 0) return $"Application '{application.Name}' is not running.";

        foreach (var process in processes)
        {
            using (process)
            {
                if (!process.CloseMainWindow() || !process.WaitForExit(TimeSpan.FromSeconds(5)))
                {
                    process.Kill();
                    process.WaitForExit();
                }
            }
        }

        return $"Stopped application '{application.Name}'.";
    }

    private static Application? FindApplication(string name) =>
        StaticSettings.SettingValues.Applications.FirstOrDefault(application =>
            string.Equals(application.Name, name, StringComparison.OrdinalIgnoreCase));

}
