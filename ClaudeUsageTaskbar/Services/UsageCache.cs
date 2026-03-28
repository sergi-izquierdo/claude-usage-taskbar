using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Services;

public class UsageCache
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };
    private readonly string _filePath;

    public UsageCache(string? dataDir = null)
    {
        var dir = dataDir ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "claude-usage-taskbar");
        Directory.CreateDirectory(dir);
        _filePath = Path.Combine(dir, "usage-history.json");
    }

    public UsageSnapshot? GetLatest()
    {
        var history = LoadAll();
        return history.Count > 0 ? history[^1] : null;
    }

    public List<UsageSnapshot> GetHistory()
    {
        return LoadAll();
    }

    public void Save(UsageSnapshot snapshot)
    {
        var history = LoadAll();
        history.Add(snapshot);
        var cutoff = DateTimeOffset.UtcNow.AddDays(-7);
        history.RemoveAll(s => s.Timestamp < cutoff);
        WriteAll(history);
    }

    private List<UsageSnapshot> LoadAll()
    {
        try
        {
            if (!File.Exists(_filePath))
                return new List<UsageSnapshot>();
            var json = File.ReadAllText(_filePath);
            return JsonSerializer.Deserialize<List<UsageSnapshot>>(json, JsonOptions)
                   ?? new List<UsageSnapshot>();
        }
        catch
        {
            return new List<UsageSnapshot>();
        }
    }

    private void WriteAll(List<UsageSnapshot> history)
    {
        var json = JsonSerializer.Serialize(history, JsonOptions);
        var tmp = _filePath + ".tmp";
        File.WriteAllText(tmp, json);
        File.Move(tmp, _filePath, overwrite: true);
    }
}
