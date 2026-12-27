using ApplicationController.Model;
using ApplicationController.Services;
using ModelContextProtocol.Server;
using Serilog;
using System;
using System.ComponentModel;
using System.Text.Json;

namespace ApplicationController.MCP;

[McpServerToolType]
public class ApplicationMemoryMCP(MemoryService _memoryService)
{
    [McpServerTool, Description("Use this to recall past lessons before running a UI test plan")]
    public string GetMemory(string lessonKey)
    {
        Log.Information("Invoked MCP tool {Operation} with {LessonKeyLength}", nameof(GetMemory), lessonKey?.Length);
        var memories = _memoryService.Search(lessonKey);
        return memories.Count == 0
            ? "No matching memory found."
            : JsonSerializer.Serialize(memories, new JsonSerializerOptions { WriteIndented = true });
    }

    [McpServerTool, Description("Provides previously gained UI knowledge lessonKey")]
    public string GetMemoryKeys()
    {
        Log.Information("Invoked MCP tool {Operation}", nameof(GetMemoryKeys));
        var memories = _memoryService.Search("");
        var result = "";
        foreach (var item in memories)
        {
            result += $"{item.SearchKey}/n";
        }
        return result;
    }

    [McpServerTool, Description("Use this function to save high level application information that would be useful on future re-runs. Keep it simple. Will append by default.")]
    public string AddMemory(string lessonKey, string lessonTags, string context, bool replace = false)
    {
        Log.Information(
            "Invoked MCP tool {Operation} with {LessonKeyLength}, {LessonTagsLength}, {ContextLength}, {Replace}",
            nameof(AddMemory), lessonKey?.Length, lessonTags?.Length, context?.Length, replace);
        _memoryService.Add(new ApplicationMemory
        {
            SearchKey = lessonKey,
            SearchTags = lessonTags,
            Content = context
        }, replace);

        return replace ? "Memory replaced or created." : "Memory saved.";
    }
}
