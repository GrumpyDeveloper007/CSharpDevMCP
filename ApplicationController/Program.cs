using ApplicationController.FlaUI;
using ApplicationController.MCP;
using ApplicationController.Settings;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using ModelContextProtocol.Protocol;
using System.Diagnostics;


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

var builder = Host.CreateApplicationBuilder(args);
builder.Logging.AddConsole(consoleLogOptions =>
{
    // Configure all logs to go to stderr
    consoleLogOptions.LogToStandardErrorThreshold = LogLevel.Error;
});
builder.Services
    .AddMcpServer(options =>
    {
        options.ServerInfo = new Implementation { Name = "TimeServer", Version = "1.0.0" };
        //options.ListenAnyIP(5001, listenOptions => // Listen on port 5001 for HTTPS
    })
    .WithStdioServerTransport()
    .WithToolsFromAssembly();

builder.Services.AddSingleton<ElementRegistry, ElementRegistry>();
builder.Services.AddSingleton<SessionManager, SessionManager>();
builder.Services.AddSingleton<SnapshotBuilder, SnapshotBuilder>();
builder.Services.AddSingleton<AICompactSnapshotBuilder, AICompactSnapshotBuilder>();

var server = builder.Build();

if (Debugger.IsAttached)
{
    var session = new SessionManager();
    var registry = new ElementRegistry();
    var snapshot = new SnapshotBuilder(registry);

    var test = new ApplicationControllerMCP(session, new AICompactSnapshotBuilder(registry), registry);
    //"CSharpDevMCP (Debugging) - ApplicationControllerMCP.cs* - Microsoft Visual Studio"
    var appNames = test.GetApplicationsNames();
    var windows = session.ListWindows();
    var (handle, title, processName) = windows.SingleOrDefault(o => o.title == StaticSettings.SettingValues.ApplicationName);
    var window = session.GetWindow(handle);
    if (window == null)
    {
        Console.WriteLine($"Could not find window with title {StaticSettings.SettingValues.ApplicationName}");
        return;
    }
    var snapshotText = snapshot.BuildSnapshot(handle, window);
}
else
{
    await server.RunAsync();
}


