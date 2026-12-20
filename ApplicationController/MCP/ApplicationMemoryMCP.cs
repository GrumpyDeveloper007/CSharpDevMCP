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
    [McpServerTool, Description("Search saved memory by matching its key or search tags.")]
    public string GetMemory(string searchKey)
    {
        var memories = _memoryService.Search(searchKey);
        return memories.Count == 0
            ? "No matching memory found."
            : JsonSerializer.Serialize(memories, new JsonSerializerOptions { WriteIndented = true });
    }

    [McpServerTool, Description("Add memory, appending its search tags and context to an existing key or creating a new record.")]
    public string AddMemory(string searchKey, string searchTags, string context)
    {
        _memoryService.Add(new ApplicationMemory
        {
            SearchKey = searchKey,
            SearchTags = searchTags,
            Content = context
        });

        return "Memory saved.";
    }
}
