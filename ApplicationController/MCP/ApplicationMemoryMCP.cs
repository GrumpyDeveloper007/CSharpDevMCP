using ApplicationController.Model;
using ApplicationController.Services;
using ModelContextProtocol.Server;
using System;
using System.ComponentModel;
using System.Text.Json;

namespace ApplicationController.MCP;

[McpServerToolType]
public class ApplicationMemoryMCP(MemoryService _memoryService)
{
    [McpServerTool, Description("Use this to recall past lessons relating to a context")]
    public string GetMemory(string lessonKey)
    {
        var memories = _memoryService.Search(lessonKey);
        return memories.Count == 0
            ? "No matching memory found."
            : JsonSerializer.Serialize(memories, new JsonSerializerOptions { WriteIndented = true });
    }

    [McpServerTool, Description("Get all lessonKey")]
    public string GetMemoryKeys()
    {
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
        _memoryService.Add(new ApplicationMemory
        {
            SearchKey = lessonKey,
            SearchTags = lessonTags,
            Content = context
        }, replace);

        return replace ? "Memory replaced or created." : "Memory saved.";
    }
}
