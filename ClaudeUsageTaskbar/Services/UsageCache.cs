using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using ClaudeUsageTaskbar.Models;

namespace ClaudeUsageTaskbar.Services;

/// <summary>
/// 7-day usage history persisted to usage-history.json. Kept in memory after
/// the first load so polls don't re-read the whole file.
/// </summary>
public class UsageCache
{
    /// <summary>Polls further apart than this start a new point instead of extending a flat run.</summary>
    public static readonly TimeSpan MaxMergeGap = TimeSpan.FromMinutes(15);

    private static readonly JsonSerializerOptions JsonOptions = new();
    private static readonly TimeSpan Retention = TimeSpan.FromDays(7);

    private readonly object _gate = new();
    private readonly string _filePath;
    private List<UsageSnapshot>? _history;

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
        lock (_gate)
        {
            var history = Loaded();
            return history.Count > 0 ? history[^1] : null;
        }
    }

    /// <summary>Returns a copy, safe to keep while new snapshots are saved.</summary>
    public List<UsageSnapshot> GetHistory()
    {
        lock (_gate)
            return new List<UsageSnapshot>(Loaded());
    }

    public void Save(UsageSnapshot snapshot)
    {
        lock (_gate)
        {
            var history = Loaded();
            Append(history, snapshot);

            var cutoff = DateTimeOffset.UtcNow - Retention;
            history.RemoveAll(s => s.Timestamp < cutoff);
            WriteAll(history);
        }
    }

    private List<UsageSnapshot> Loaded() => _history ??= LoadFromDisk();

    /// <summary>
    /// Run-length compression: when the last two points and the new one all have
    /// the same values, the middle point adds nothing to the chart, so the run's
    /// end moves forward instead of a point being appended. A week of flat usage
    /// at 60s polling shrinks from ~10k points to a handful.
    /// </summary>
    private static void Append(List<UsageSnapshot> history, UsageSnapshot snapshot)
    {
        if (history.Count >= 2
            && history[^1].HasSameValuesAs(snapshot)
            && history[^2].HasSameValuesAs(snapshot)
            && snapshot.Timestamp >= history[^1].Timestamp
            && snapshot.Timestamp - history[^1].Timestamp <= MaxMergeGap)
        {
            history[^1] = snapshot;
        }
        else
        {
            history.Add(snapshot);
        }
    }

    private List<UsageSnapshot> LoadFromDisk()
    {
        try
        {
            if (!File.Exists(_filePath))
                return new List<UsageSnapshot>();
            var json = File.ReadAllText(_filePath);
            var raw = JsonSerializer.Deserialize<List<UsageSnapshot>>(json, JsonOptions);
            if (raw == null) return new List<UsageSnapshot>();

            // Files written before 1.2 were never compressed.
            var compacted = new List<UsageSnapshot>(raw.Count);
            foreach (var snapshot in raw)
                Append(compacted, snapshot);
            return compacted;
        }
        catch
        {
            return new List<UsageSnapshot>();
        }
    }

    private void WriteAll(List<UsageSnapshot> history)
    {
        try
        {
            var json = JsonSerializer.Serialize(history, JsonOptions);
            var tmp = _filePath + ".tmp";
            File.WriteAllText(tmp, json);
            File.Move(tmp, _filePath, overwrite: true);
        }
        catch
        {
            // A failed write (disk full, AV lock) shouldn't kill polling;
            // the in-memory history is still correct and the next save retries.
        }
    }
}
