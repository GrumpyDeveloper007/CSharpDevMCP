using ApplicationController.Model;
using System.Text.Json;

namespace ApplicationController.Services;

public class MemoryService
{
    private readonly string _filePath = Path.Combine(AppContext.BaseDirectory, "application-memory.json");
    private readonly object _syncRoot = new();
    private static readonly JsonSerializerOptions SerializerOptions = new() { WriteIndented = true };
    private List<ApplicationMemory>? memory;

    public IReadOnlyList<ApplicationMemory> Search(string searchKey)
    {
        lock (_syncRoot)
        {
            return Load()
                .Where(memory => memory.SearchKey.Contains(searchKey, StringComparison.OrdinalIgnoreCase)
                    || memory.SearchTags.Contains(searchKey, StringComparison.OrdinalIgnoreCase))
                .ToList();
        }
    }

    public void Add(ApplicationMemory memory, bool replace = false)
    {
        lock (_syncRoot)
        {
            var memories = Load();
            var existing = memories.FirstOrDefault(item =>
                string.Equals(item.SearchKey, memory.SearchKey.Trim(), StringComparison.OrdinalIgnoreCase));

            if (existing is null)
            {
                memories.Add(new ApplicationMemory
                {
                    SearchKey = memory.SearchKey.Trim(),
                    SearchTags = memory.SearchTags,
                    Content = memory.Content
                });
            }
            else if (replace)
            {
                existing.SearchKey = memory.SearchKey.Trim();
                existing.SearchTags = memory.SearchTags;
                existing.Content = memory.Content;
            }
            else
            {
                existing.SearchTags = Append(existing.SearchTags, memory.SearchTags, ", ");
                existing.Content = Append(existing.Content, memory.Content, Environment.NewLine + Environment.NewLine);
            }

            Save(memories);
        }
    }

    private List<ApplicationMemory> Load()
    {
        if (memory != null) return memory;
        if (!File.Exists(_filePath))
        {
            return [];
        }
        memory = JsonSerializer.Deserialize<List<ApplicationMemory>>(File.ReadAllText(_filePath)) ?? [];
        return memory;
    }

    private void Save(List<ApplicationMemory> memories)
    {
        var temporaryPath = _filePath + ".tmp";
        File.WriteAllText(temporaryPath, JsonSerializer.Serialize(memories, SerializerOptions));
        File.Move(temporaryPath, _filePath, overwrite: true);
    }

    private static string Append(string existing, string added, string separator)
    {
        if (string.IsNullOrWhiteSpace(added))
        {
            return existing;
        }

        return string.IsNullOrWhiteSpace(existing) ? added : existing + separator + added;
    }
}
