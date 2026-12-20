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
    [McpServerTool, Description("search for any knowledge previously gained about the application")]
    public string GetMemory(string searchKey)
    {
        var memories = _memoryService.Search(searchKey);
        return memories.Count == 0
            ? "No matching memory found."
            : JsonSerializer.Serialize(memories, new JsonSerializerOptions { WriteIndented = true });
    }

    [McpServerTool, Description("Use this function to save high level application information that would be useful on future re-runs. Keep it simple. Will append by default.")]
    public string AddMemory(string searchKey, string searchTags, string context, bool replace = false)
    {
        _memoryService.Add(new ApplicationMemory
        {
            SearchKey = searchKey,
            SearchTags = searchTags,
            Content = context
        }, replace);

        return replace ? "Memory replaced or created." : "Memory saved.";
    }
}
