using ApplicationController.FlaUI;
using ApplicationController.MCP;
using ApplicationController.Services;
using ApplicationController.Settings;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Serilog;
using System.Diagnostics;

var logPath = Path.Combine(AppContext.BaseDirectory, "logs", "app-.txt");

Log.Logger = new LoggerConfiguration()
    .MinimumLevel.Debug()
    .WriteTo.File(logPath, rollingInterval: RollingInterval.Day, outputTemplate: "{Timestamp:yyyy-MM-dd HH:mm:ss.fff} [{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();
Log.Information("Application started.");


IConfigurationRoot config = new ConfigurationBuilder()
    .AddJsonFile("local.settings.json")
    .AddEnvironmentVariables()
    .Build();

var settings = config.GetRequiredSection("Values").Get<SettingValues>();

if (settings == null)
{
    Console.WriteLine("Unable to load local.settings.json!");
    return;
}
StaticSettings.SettingValues = settings;


var useHttpTransport = args.Any(arg => string.Equals(arg, "http", StringComparison.OrdinalIgnoreCase));

var builder = WebApplication.CreateBuilder(args);
builder.Logging.AddConsole(consoleLogOptions =>
{
    // Configure all logs to go to stderr
    consoleLogOptions.LogToStandardErrorThreshold = LogLevel.Error;
});
var mcpServerBuilder = builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInstructions = settings.ServerInstructions;
    });

if (useHttpTransport)
{
    Console.Write($"Listening on port 5001");
    builder.WebHost.ConfigureKestrel(options => options.ListenAnyIP(5001));
    mcpServerBuilder.WithHttpTransport();
}
else
{
    mcpServerBuilder.WithStdioServerTransport();
}

mcpServerBuilder.WithToolsFromAssembly();

builder.Services.AddSingleton<ElementRegistry, ElementRegistry>();
builder.Services.AddSingleton<SessionManager, SessionManager>();
builder.Services.AddSingleton<SnapshotBuilder, SnapshotBuilder>();
builder.Services.AddSingleton<AICompactSnapshotBuilder, AICompactSnapshotBuilder>();
builder.Services.AddSingleton<ApplicationControllerService>();
builder.Services.AddSingleton<MemoryService>();

var server = builder.Build();

if (Debugger.IsAttached)
{
    var testVideo = new VideoCaptureStopStartMCP();
    testVideo.StartApplicationsCapture();

    Console.WriteLine("Waiting keypress");
    Console.ReadKey();
    testVideo.StopApplicationsCapture();

    var session = new SessionManager();
    var registry = new ElementRegistry();
    var snapshot = new SnapshotBuilder(registry);

    var test = new ApplicationControllerMCP(new ApplicationControllerService(session, new AICompactSnapshotBuilder(registry), registry));
    //"CSharpDevMCP (Debugging) - ApplicationControllerMCP.cs* - Microsoft Visual Studio"
    var appNames = test.GetApplicationsNames();
    var windows = session.ListWindows();
    var (handle, title, processName) = windows.SingleOrDefault(o => o.title == StaticSettings.SettingValues.ApplicationName);
    if (handle == null)
    {
        Console.WriteLine($"Could not find application window with title {StaticSettings.SettingValues.ApplicationName}");
        return;
    }
    var window = session.GetWindow(handle);
    if (window == null)
    {
        Console.WriteLine($"Could not find window with title {StaticSettings.SettingValues.ApplicationName}");
        return;
    }
    var snapshotText = snapshot.BuildSnapshot(handle, window);
}

if (useHttpTransport)
{
    server.MapMcp();
}

try
{
    await server.RunAsync();
}
finally
{
    Log.CloseAndFlush();
}



