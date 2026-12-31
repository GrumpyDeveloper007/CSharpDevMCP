# Developer MCP toolkit

CSharpDevMCP provides MCP tools for reviewing Git changes and applying lessons from previous code reviews. 

ApplicationController provides MCP tools for inspecting and interacting with Windows desktop applications.

## Configure the servers

Each server loads `local.settings.json` from its working directory. Create the settings file in the project before building so it is copied to the output directory, and make sure your MCP client starts the executable with that output directory as its working directory. Keep these local settings files out of source control, especially if they contain credentials.

### CSharpDevMCP

Create `CSharpDevMCP\local.settings.json`. `PathToSolution` should be the root directory of the Git repository to inspect. The AI settings are used by the past-lessons tools; the Git change tools do not require them.

```json
{
  "Values": {
    "PathToSolution": "C:\\path\\to\\your\\repository",
    "LessonsMdFilePath": "C:\\path\\to\\your\\repository\\Lessons.md",
    "ApiKey": "<your-api-key>",
    "EndPoint": "<your-model-endpoint>",
    "ClientName": "<your-model-name>",
    "MaxTokens": 10000
  }
}
```

### ApplicationController

Create `ApplicationController\local.settings.json`. `ApplicationName` is the window title of the application to control. `Applications` maps application names to executable paths for the application start/stop and video capture tools. `VideoCapturePath` is the base MP4 output path; a date/time prefix and the names of running configured applications are added to each capture filename. Captures automatically stop after 30 minutes.

```json
{
  "Values": {
    "ApplicationName": "Calculator",
    "ApplicationNamePrefixes": [],
    "ServerInstructions": "",
    "VideoCapturePath": "C:\\captures\\capture.mp4",
    "Applications": [
      {
        "Name": "Calculator",
        "Path": "C:\\Windows\\System32\\calc.exe"
      }
    ]
  }
}
```

## Connect from an MCP client

Add a `.mcp.json` file to your solution or workspace root. Update the executable paths to match your checkout and build configuration.

```json
{
  "inputs": [],
  "servers": {
    "CSharpDevMCP": {
      "type": "stdio",
      "command": "<Path to exe>\\CSharpDevMCP.exe",
      "args": [],
      "env": {}
    },
    "ApplicationController": {
      "type": "stdio",
      "command": "<Path to exe>\\ApplicationController.exe",
      "args": [
      ],
      "env": {}
    }
  }
}
```

Restart the MCP servers in your client after changing the configuration or rebuilding the executables.

## Available tools

### Git and code-review helpers

- `GetPendingChanges` — list uncommitted changes.
- `GetBranchChanges` — list changes on the current branch.
- `GetPastLessons` and `GetPastLessonsBranch` — check changed code against lessons in the configured Markdown file. These tools require valid AI endpoint settings.

The change and lesson tools accept a comma-separated `subPath`, relative to `PathToSolution` (for example, `\CSharpDevMCP`).

### Windows UI automation

ApplicationController can list and select windows, retrieve UI snapshots and element details, find elements, read or set text, click, type, press keys, scroll, drag and drop, select combo-box items, and capture screenshots. It also includes application start/stop and persistent UI memory tools.

## Try it out

1. Start the MCP servers from your client.
2. Call `GetPendingChanges` with a repository subpath, such as `\CSharpDevMCP`.
3. For UI automation, call `GetApplicationsNames`, select a window with `SetApplicationName` if needed, then call `GetSnapshot` and interact with elements using their returned references.

For a code review, ask your assistant to review the output of `GetPendingChanges` or `GetBranchChanges` and use `GetPastLessons` or `GetPastLessonsBranch` for relevant review guidance.
