using ApplicationController.Helper;
using ApplicationController.Settings;
using ModelContextProtocol.Server;
using ScreenRecorderLib;
using Serilog;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;

namespace ApplicationController.MCP;

[McpServerToolType]
public class VideoCaptureStopStartMCP
{
    private static readonly TimeSpan MaximumCaptureDuration = TimeSpan.FromMinutes(30);
    private static readonly Lock CaptureLock = new();
    private static Recorder? _recorder;
    private static Timer? _captureDurationTimer;
    private static string? _capturedApplicationNames;
    private static string? _capturePath;
    private static bool _isStopping;

    [McpServerTool, Description("Starts recording the monitor(s) displaying configured running applications")]
    public string StartApplicationsCapture()
    {
        Log.Information("Invoked MCP tool {Operation}", nameof(StartApplicationsCapture));

        var videoCapturePath = StaticSettings.SettingValues.VideoCapturePath;
        if (string.IsNullOrWhiteSpace(videoCapturePath)) return "Values.VideoCapturePath is not configured.";

        var (applicationNames, monitorNames, hasRunningApplications) = FindConfiguredRunningApplications();
        if (!hasRunningApplications) return "No configured applications are currently running.";
        if (monitorNames.Length == 0) return "Configured applications are running, but none has a window on a monitor to capture.";

        var fullCapturePath = GetCapturePathWithApplicationNames(videoCapturePath, applicationNames);
        var captureDirectory = Path.GetDirectoryName(fullCapturePath);
        if (!string.IsNullOrEmpty(captureDirectory)) Directory.CreateDirectory(captureDirectory);

        var recordingSources = monitorNames
            .Select(monitorName => (RecordingSourceBase)new DisplayRecordingSource(monitorName))
            .ToList();
        var recorder = Recorder.CreateRecorder(new RecorderOptions
        {
            VideoEncoderOptions = new VideoEncoderOptions
            {
                Framerate = 15,
                IsFixedFramerate = false,
                Encoder = new H265VideoEncoder
                {
                    BitrateMode = H265BitrateControlMode.Quality,
                },
                Quality = 50
            },
            SourceOptions = new SourceOptions { RecordingSources = recordingSources }
        });

        recorder.OnRecordingComplete += (_, eventArgs) =>
        {
            Log.Information("Screen capture completed for {ApplicationNames} at {VideoCapturePath}", string.Join(", ", applicationNames), eventArgs.FilePath);
            ReleaseRecorder(recorder);
        };
        recorder.OnRecordingFailed += (_, eventArgs) =>
        {
            Log.Error("Screen capture failed for {ApplicationNames} at {VideoCapturePath}: {Error}", string.Join(", ", applicationNames), fullCapturePath, eventArgs.Error);
            ReleaseRecorder(recorder);
        };

        var durationTimer = new Timer(_ => StopCaptureAtDurationLimit(recorder), null, Timeout.InfiniteTimeSpan, Timeout.InfiniteTimeSpan);
        string? activeCaptureMessage = null;
        lock (CaptureLock)
        {
            if (_recorder is not null)
            {
                activeCaptureMessage = _isStopping
                    ? $"The screen capture for '{_capturedApplicationNames}' is already stopping."
                    : $"A screen capture for '{_capturedApplicationNames}' is already running.";
            }
            else
            {
                _recorder = recorder;
                _captureDurationTimer = durationTimer;
                _capturedApplicationNames = string.Join(", ", applicationNames);
                _capturePath = fullCapturePath;
                _isStopping = false;
            }
        }

        if (activeCaptureMessage is not null)
        {
            durationTimer.Dispose();
            recorder.Dispose();
            return activeCaptureMessage;
        }

        var recordingStarted = false;
        try
        {
            recorder.Record($"{fullCapturePath}.mp4");
            lock (CaptureLock)
            {
                if (ReferenceEquals(_recorder, recorder) && !_isStopping)
                {
                    durationTimer.Change(MaximumCaptureDuration, Timeout.InfiniteTimeSpan);
                }
            }
            recordingStarted = true;
        }
        finally
        {
            if (!recordingStarted) ReleaseRecorder(recorder);
        }

        return $"Started screen capture for configured application(s) '{string.Join(", ", applicationNames)}' on monitor(s) {string.Join(", ", monitorNames)} at '{fullCapturePath}'. Maximum duration: 30 minutes.";
    }


    [McpServerTool, Description("Stops the active screen recording for configured running applications")]
    public string StopApplicationsCapture()
    {
        Log.Information("Invoked MCP tool {Operation}", nameof(StopApplicationsCapture));

        Recorder? recorder;
        string? capturePath;
        string? applicationNames;
        Timer? durationTimer;
        lock (CaptureLock)
        {
            recorder = _recorder;
            if (recorder is null) return "No screen capture is currently running.";
            if (_isStopping) return $"The screen capture for '{_capturedApplicationNames}' is already stopping.";

            _isStopping = true;
            capturePath = _capturePath;
            applicationNames = _capturedApplicationNames;
            durationTimer = _captureDurationTimer;
            _captureDurationTimer = null;
        }

        durationTimer?.Dispose();
        try
        {
            recorder.Stop();
        }
        finally
        {
            ResetStoppingState(recorder);
        }

        return $"Stopped screen capture for configured application(s) '{applicationNames}' at '{capturePath}'.";
    }

    private static (string[] ApplicationNames, string[] MonitorNames, bool HasRunningApplications) FindConfiguredRunningApplications()
    {
        var applicationNames = new List<string>();
        var monitorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var hasRunningApplications = false;

        foreach (var application in StaticSettings.SettingValues.Applications)
        {
            if (string.IsNullOrWhiteSpace(application.Path))
            {
                Log.Warning("Skipping configured application {ApplicationName} because its executable path is empty.", LogHelper.SanitiseLogValue(application.Name));
                continue;
            }

            var applicationMonitorNames = FindRunningMonitorDeviceNames(application, out var isRunning);
            if (!isRunning) continue;

            hasRunningApplications = true;
            if (applicationMonitorNames.Length == 0) continue;

            applicationNames.Add(application.Name);
            monitorNames.UnionWith(applicationMonitorNames);
        }

        return ([.. applicationNames], [.. monitorNames], hasRunningApplications);
    }

    private static string GetCapturePathWithApplicationNames(string configuredPath, IEnumerable<string> applicationNames)
    {
        var fullPath = Path.GetFullPath(configuredPath);
        var directory = Path.GetDirectoryName(fullPath);
        if (string.IsNullOrEmpty(directory)) throw new InvalidOperationException("Values.VideoCapturePath must include a file name.");

        var applicationNameSuffix = string.Join("_", applicationNames
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Select(SanitizeFileNameComponent));
        var timestampPrefix = DateTime.Now.ToString("yyyyMMdd_HHmmss_fff", CultureInfo.InvariantCulture);
        var fileName = $"{timestampPrefix}_{Path.GetFileNameWithoutExtension(fullPath)}_{applicationNameSuffix}{Path.GetExtension(fullPath)}";
        return Path.Combine(directory, fileName);
    }

    private static string SanitizeFileNameComponent(string value)
    {
        var invalidCharacters = Path.GetInvalidFileNameChars();
        var sanitizedValue = new string(value
            .Select(character => invalidCharacters.Contains(character) ? '_' : character)
            .ToArray())
            .TrimEnd(' ', '.');

        if (string.IsNullOrWhiteSpace(sanitizedValue))
        {
            throw new InvalidOperationException("A configured application name has no characters that can be used in a capture filename.");
        }

        return sanitizedValue;
    }

    private static string[] FindRunningMonitorDeviceNames(Application application, out bool isRunning)
    {
        var processName = Path.GetFileNameWithoutExtension(application.Path);
        var processes = Process.GetProcessesByName(processName);
        isRunning = processes.Length > 0;

        try
        {
            var monitorNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var process in processes)
            {
                IntPtr windowHandle;
                try
                {
                    windowHandle = process.MainWindowHandle;
                }
                catch (InvalidOperationException)
                {
                    continue;
                }

                if (windowHandle == IntPtr.Zero) continue;

                var monitorName = MonitorHelper.GetDeviceNameForWindow(windowHandle);
                if (monitorName is not null) monitorNames.Add(monitorName);
            }

            return [.. monitorNames];
        }
        finally
        {
            foreach (var process in processes) process.Dispose();
        }
    }

    private static void ReleaseRecorder(Recorder recorder)
    {
        var shouldDispose = false;
        Timer? durationTimer = null;
        lock (CaptureLock)
        {
            if (ReferenceEquals(_recorder, recorder))
            {
                _recorder = null;
                durationTimer = _captureDurationTimer;
                _captureDurationTimer = null;
                _capturedApplicationNames = null;
                _capturePath = null;
                _isStopping = false;
                shouldDispose = true;
            }
        }

        durationTimer?.Dispose();
        if (shouldDispose) recorder.Dispose();
    }

    private static void StopCaptureAtDurationLimit(Recorder recorder)
    {
        string? applicationNames;
        string? capturePath;
        Timer? durationTimer;
        lock (CaptureLock)
        {
            if (!ReferenceEquals(_recorder, recorder) || _isStopping || recorder.Status != RecorderStatus.Recording) return;

            _isStopping = true;
            durationTimer = _captureDurationTimer;
            _captureDurationTimer = null;
            applicationNames = _capturedApplicationNames;
            capturePath = _capturePath;
        }

        durationTimer?.Dispose();
        Log.Information("Maximum screen capture duration of {MaximumCaptureDuration} reached for {ApplicationNames} at {VideoCapturePath}; stopping capture.", MaximumCaptureDuration, applicationNames, capturePath);
        _ = Task.Run(() =>
        {
            try
            {
                recorder.Stop();
            }
            finally
            {
                ResetStoppingState(recorder);
            }
        }).ContinueWith(
            failedTask => Log.Error(failedTask.Exception, "Failed to stop screen capture after reaching the maximum duration for {ApplicationNames} at {VideoCapturePath}.", applicationNames, capturePath),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
            TaskScheduler.Default);
    }

    private static void ResetStoppingState(Recorder recorder)
    {
        lock (CaptureLock)
        {
            if (ReferenceEquals(_recorder, recorder) && recorder.Status != RecorderStatus.Finishing)
            {
                _isStopping = false;
            }
        }
    }

}
